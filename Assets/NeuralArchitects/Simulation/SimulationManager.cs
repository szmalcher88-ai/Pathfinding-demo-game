// SimulationManager.cs - Phase 3: Simulation + Sprint 1: Game Layer + Sprint 2A: Metrics Wiring
// Top-level orchestrator. Creates and connects all systems.
// MonoBehaviour attached to a root GameObject.

using Unity.Collections;
using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Top-level simulation orchestrator. Creates and connects all subsystems.
    /// Attach to a root GameObject in the scene.
    /// </summary>
    public class SimulationManager : MonoBehaviour
    {
        // ===== CONFIGURATION =====

        [Header("Configuration")]
        [Tooltip("Master simulation config (references all sub-configs)")]
        public SimulationConfig Config;

        // ===== SCENE REFERENCES =====

        [Header("Scene References")]
        [Tooltip("Camera controller")]
        public CameraController CameraController;

        [Tooltip("Grid renderer")]
        public GridRenderer GridRenderer;

        [Tooltip("UI overlay")]
        public UIOverlay UIOverlay;

        [Tooltip("Block placement particle effects")]
        public BlockPlacementVFX BlockPlacementVFX;

        // ===== GAME SYSTEMS (Sprint 1) =====

        [Header("Game Systems (Optional)")]
        [Tooltip("Match manager — null means simulation runs unconditionally")]
        public MatchManager MatchManager;

        [Tooltip("Chaos manager — null means no player block destruction")]
        public ChaosManager ChaosManager;

        [Tooltip("Game HUD — null means no game UI")]
        public GameHUD GameHUD;

        [Header("Earthquake VFX (Sprint 2B-3)")]
        [Tooltip("Ghost block pool for earthquake falling block VFX")]
        public GhostBlockPool GhostBlockPool;

        [Tooltip("Camera shake for earthquake VFX")]
        public CameraShake CameraShake;

        [Tooltip("Earthquake dust ring and debris fragment particles")]
        public EarthquakeParticles EarthquakeParticles;

        [Header("AI Visualization (Sprint 4)")]
        [Tooltip("MetaArchitect decision visualizer — null means no AI brain display")]
        public MetaArchitectVisualizer MetaArchitectVisualizer;

        // ===== SYSTEMS =====

        private SharedGrid _grid;
        private PathfindingManager _pathManager;
        private MetricsCollector _metrics;

        // Phase 2
        private LinUCBController _linucbController;
        private ContextBuilder _contextBuilder;
        private ExperienceMap _experienceMap;
        private RewardPipeline _rewardPipeline;

        // Phase 3
        private TowerBuilder _towerBuilder;
        private ResourceManager _resourceManager;
        private AgentSpawner _agentSpawner;

        // Phase 4a
        private MetaArchitectController _metaArchitect;

        // Sprint 3: Adaptive AI
        private ColonyAdaptation _colonyAdaptation;

        // Obstacle system
        private ObstacleManager _obstacleManager;

        // System 2A: Maze pressure + outpost
        private MazePressureSystem _mazePressure;
        private DemolitionOutpost _outpost;

        // System 2B: Demolition units
        private DemolitionUnitManager _demolitionManager;
        private DemolitionDebris _demolitionDebris;

        // System 2C: Spawn VFX
        private ObstacleSpawnVFX _spawnVFX;

        // Visualization
        private TowerRenderer _towerRenderer;
        private AgentRenderer _agentRenderer;
        private WorldBlockRenderer _worldBlockRenderer;

        // ===== STATE =====

        private int _frameNumber;
        private bool _initialized;

        // FPS diagnostic (Sprint 4 — temporary)
        private float _fpsTimer;
        private int _fpsFrameCount;
        private const float FPS_LOG_INTERVAL = 5f;

        // ===== PUBLIC ACCESS =====

        /// <summary>
        /// The shared grid.
        /// </summary>
        public SharedGrid Grid { get { return _grid; } }

        /// <summary>
        /// The tower builder.
        /// </summary>
        public TowerBuilder TowerBuilder { get { return _towerBuilder; } }

        /// <summary>
        /// The agent spawner.
        /// </summary>
        public AgentSpawner AgentSpawner { get { return _agentSpawner; } }

        /// <summary>
        /// Current frame number.
        /// </summary>
        public int FrameNumber { get { return _frameNumber; } }

        // ===== LIFECYCLE =====

        private void Start()
        {
            if (Config == null)
            {
                Debug.LogError("SimulationManager: Config is null!");
                return;
            }

            Initialize();
        }

        private void Initialize()
        {
            if (Config.TargetFrameRate > 0)
            {
                Application.targetFrameRate = Config.TargetFrameRate;
            }

            Time.timeScale = Config.TimeScale;

            GridConfig gridConfig = Config.GridConfig;

            // ===== CORE SYSTEMS =====

            // Initialize RNG
            DeterministicRNG.Init(gridConfig.MasterSeed);

            // Create grid — pass tower info for obstacle exclusion zones
            BuildingConfig buildConfig = Config.BuildingConfig;
            _grid = new SharedGrid(gridConfig);
            _grid.Generate(gridConfig, buildConfig.TowerCenterX, buildConfig.TowerCenterY,
                buildConfig.TowerBaseWidth);

            // Initialize GridToWorld
            GridToWorld.Init(Config.VisualizationConfig.CellSize, Config.VisualizationConfig.LayerHeight);

            // Pathfinding
            _pathManager = new PathfindingManager(_grid, gridConfig);
            _metrics = new MetricsCollector(gridConfig);
            _pathManager.SetMetricsCollector(_metrics);

            // ===== PHASE 2 SYSTEMS =====

            if (Config.EnableExperienceMap && Config.ExperienceMapConfig != null)
            {
                _experienceMap = new ExperienceMap(_grid, Config.ExperienceMapConfig);
                _pathManager.SetExperienceMap(_experienceMap);
            }

            _contextBuilder = new ContextBuilder(_grid);
            if (_experienceMap != null)
                _contextBuilder.SetExperienceMap(_experienceMap);
            if (_metrics != null)
                _contextBuilder.SetMetrics(_metrics);
            _pathManager.SetContextBuilder(_contextBuilder);

            _rewardPipeline = new RewardPipeline();
            _pathManager.SetRewardPipeline(_rewardPipeline);

            if (Config.EnableMetaController && Config.LinUCBConfig != null)
            {
                _linucbController = new LinUCBController(Config.LinUCBConfig);
                _pathManager.SetMetaController(_linucbController);
                _rewardPipeline.SetController(_linucbController);
            }

            // ===== PHASE 3 SYSTEMS =====

            // Resources
            _resourceManager = new ResourceManager(_grid, buildConfig);
            _resourceManager.SpawnResourceNodes();

            // Tower builder
            _towerBuilder = new TowerBuilder(_grid, buildConfig, _rewardPipeline);
            _towerBuilder.GenerateBuildSites();

            // Sprint 2A: wire MetricsCollector to TowerBuilder for build RPM tracking
            _towerBuilder.SetMetricsCollector(_metrics);

            // Sprint 3: Colony adaptation (created before AgentSpawner since agents need it)
            _colonyAdaptation = new ColonyAdaptation();
            _resourceManager.SetColonyAdaptation(_colonyAdaptation);

            // Agent spawner
            _agentSpawner = new AgentSpawner(
                Config.AgentCount, Config.SpawnStaggerFrames,
                Config.AgentConfig, _grid, _pathManager,
                _towerBuilder, _resourceManager, _experienceMap,
                _colonyAdaptation
            );

            // Sprint 2A: wire AgentSpawner to MetricsCollector for Stability Index
            _metrics.SetAgentSpawner(_agentSpawner);

            // ===== PHASE 4a: META-ARCHITECT =====

            if (Config.MetaArchitectConfig != null && Config.MetaArchitectConfig.Enabled)
            {
                _metaArchitect = new MetaArchitectController(
                    Config.MetaArchitectConfig,
                    _towerBuilder, _resourceManager, _pathManager,
                    _metrics, _rewardPipeline, gridConfig.LayerCount);
            }

            // ===== AI VISUALIZATION (Sprint 4) =====

            if (MetaArchitectVisualizer != null)
            {
                MetaArchitectVisualizer.Initialize(
                    _metaArchitect, _metrics, _towerBuilder,
                    Config.BuildingConfig, Config.VisualizationConfig);
            }

            // ===== VISUALIZATION =====

            _towerRenderer = new TowerRenderer(_grid, Config.VisualizationConfig, Config.BuildingConfig);
            _agentRenderer = new AgentRenderer(_agentSpawner, Config.VisualizationConfig);
            _worldBlockRenderer = new WorldBlockRenderer(Config.VisualizationConfig, _resourceManager, _agentSpawner);

            // Subscribe to grid changes for tower renderer updates
            _grid.OnGridChanged += OnGridChanged;

            // Wire up scene references
            if (GridRenderer != null)
            {
                GridRenderer.SetGrid(_grid);
                GridRenderer.SetResourceManager(_resourceManager);
                GridRenderer.VizConfig = Config.VisualizationConfig;
            }

            if (CameraController != null)
            {
                CameraController.VizConfig = Config.VisualizationConfig;
                Vector3 center = GridToWorld.GetGridCenter(gridConfig.Width, gridConfig.Height);
                CameraController.SetTarget(center);
            }

            if (UIOverlay != null)
            {
                UIOverlay.Initialize(_agentSpawner, _towerBuilder, _resourceManager,
                    _metrics, _pathManager, _rewardPipeline);
            }

            // Phase 5: Particle effects
            if (BlockPlacementVFX != null && Config.VisualizationConfig.EnablePlacementVFX)
            {
                BlockPlacementVFX.Initialize(_grid, Config.VisualizationConfig);
            }

            // ===== GAME SYSTEMS (Sprint 1) =====

            if (MatchManager != null)
            {
                MatchManager.Initialize(_towerBuilder);
            }

            // Sprint 2B-3: Initialize ghost block pool before ChaosManager needs it
            if (GhostBlockPool != null)
            {
                GhostBlockPool.Initialize(Config.VisualizationConfig);
            }

            // Sprint 2B-4: Initialize earthquake particles
            if (EarthquakeParticles != null)
            {
                EarthquakeParticles.Initialize();
            }

            // Obstacle system
            if (Config.ObstacleConfig != null)
            {
                _obstacleManager = new ObstacleManager(Config.ObstacleConfig);
                _worldBlockRenderer.SetObstacleManager(_obstacleManager);
            }

            // System 2A: Maze pressure + demolition outpost
            _outpost = new DemolitionOutpost();
            _demolitionDebris = new DemolitionDebris();
            _spawnVFX = new ObstacleSpawnVFX();
            if (_obstacleManager != null)
            {
                _obstacleManager.SetOutpost(_outpost);
                _obstacleManager.SetSpawnVFX(_spawnVFX, Config.VisualizationConfig);
                _mazePressure = new MazePressureSystem(_obstacleManager, _towerBuilder, _metrics);
                _worldBlockRenderer.SetOutpost(_outpost);
                _worldBlockRenderer.SetSpawnVFX(_spawnVFX);

                // System 2B: Demolition units
                _demolitionManager = new DemolitionUnitManager(
                    _pathManager, _obstacleManager, _outpost, _grid,
                    _towerBuilder, _experienceMap, _mazePressure);
                _demolitionManager.SetDebris(_demolitionDebris);
                _worldBlockRenderer.SetDemolitionManager(_demolitionManager);
                _worldBlockRenderer.SetDemolitionDebris(_demolitionDebris);
            }

            if (ChaosManager != null)
            {
                ChaosManager.Initialize(_grid, Config.VisualizationConfig, MatchManager,
                    _towerBuilder, _metrics, _resourceManager, GhostBlockPool, CameraShake,
                    EarthquakeParticles, _towerRenderer, _colonyAdaptation,
                    _obstacleManager, Config.ObstacleConfig, _experienceMap,
                    _outpost);
            }

            if (GameHUD != null)
            {
                GameHUD.Initialize(MatchManager, ChaosManager, _metrics, _resourceManager,
                    _colonyAdaptation, _mazePressure, _outpost, _demolitionManager);
            }

            _initialized = true;
            Debug.Log(string.Concat("SimulationManager initialized: ",
                Config.AgentCount.ToString(), " agents, ",
                gridConfig.Width.ToString(), "x", gridConfig.Height.ToString(),
                "x", gridConfig.LayerCount.ToString(), " grid"));

            // Diagnostic: test connectivity between resources and tower center
            DiagnoseResourceConnectivity();

            // Start match if MatchManager is present
            if (MatchManager != null)
            {
                // Sprint 3: Reset adaptation on match start
                if (_colonyAdaptation != null)
                    _colonyAdaptation.Reset();

                MatchManager.BeginMatch();
                Debug.Log(string.Concat("[Match] Started — ",
                    MatchManager.GetTimeRemaining().ToString("F0"), "s, target: ",
                    MatchManager.GetTargetFloors().ToString(), " floors"));
            }
        }

        // ===== UPDATE =====

        private void Update()
        {
            if (!_initialized) return;

            float dt = Time.deltaTime;
            _frameNumber++;

            // FPS diagnostic
            _fpsFrameCount++;
            _fpsTimer += dt;
            if (_fpsTimer >= FPS_LOG_INTERVAL)
            {
                float avgFPS = _fpsFrameCount / _fpsTimer;
                Debug.Log(string.Concat("[FPS] ", avgFPS.ToString("F1"),
                    " (", _fpsFrameCount.ToString(), " frames / ",
                    _fpsTimer.ToString("F1"), "s)"));
                _fpsTimer = 0f;
                _fpsFrameCount = 0;
            }

            // ===== CHAOS ACTIONS (Sprint 1) =====

            if (ChaosManager != null)
            {
                ChaosManager.Tick(dt);
                ChaosManager.FlushPendingActions(_grid);
            }

            // ===== OBSTACLE TICK =====

            if (_obstacleManager != null)
            {
                _obstacleManager.Tick(Time.time, _grid, _experienceMap);
            }

            // ===== MAZE PRESSURE + OUTPOST (System 2A) =====

            if (_mazePressure != null)
            {
                _mazePressure.Tick(dt);

                // Trigger outpost construction on alert — once built, stays forever
                if (_mazePressure.IsAlert && _outpost.State == OutpostState.None)
                {
                    GridCoord outpostOrigin;
                    if (OutpostPlacementSolver.TryFindPlacement(
                        _grid, _towerBuilder, _obstacleManager, out outpostOrigin))
                    {
                        _outpost.StartConstruction(outpostOrigin, Time.time,
                            _towerBuilder.TowerCenterX, _towerBuilder.TowerCenterY);
                    }
                }
            }

            if (_outpost != null)
            {
                _outpost.Tick(Time.time, _grid);
            }

            // ===== DEMOLITION UNITS (System 2B) =====

            if (_demolitionManager != null)
            {
                _demolitionManager.Tick(dt, Time.time);
            }

            if (_demolitionDebris != null)
            {
                _demolitionDebris.Tick(dt, Time.time);
            }

            // ===== SPAWN VFX (System 2C) =====

            if (_spawnVFX != null)
            {
                _spawnVFX.Tick(dt);
            }

            // ===== MATCH GATE (Sprint 1) =====

            bool simulationActive = (MatchManager == null || MatchManager.IsMatchRunning());

            if (simulationActive)
            {
                // ===== PRE-UPDATE =====

                _metrics.BeginFrame(_frameNumber);

                // ===== SPRINT 3: ADAPTATION TICK =====

                if (_colonyAdaptation != null)
                    _colonyAdaptation.Tick(dt);

                // ===== AGENT UPDATE =====

                _agentSpawner.Tick(dt);

                // ===== BUILDING =====

                _towerBuilder.FlushGridChanges();

                // ===== RESOURCES =====

                _resourceManager.Tick(dt);

                // ===== PATHFINDING =====

                _pathManager.ProcessRequests(_frameNumber);

                // ===== GAME METRICS (Sprint 2A) =====

                _metrics.CalculateGameMetrics();

                // ===== METRICS =====

                _metrics.EndFrame(_pathManager.PendingRequests);

                // ===== PHASE 2 TICKING =====

                if (_experienceMap != null)
                    _experienceMap.Tick();

                if (_rewardPipeline != null)
                    _rewardPipeline.Tick();

                // ===== LinUCB DIAGNOSTICS =====

                if (_linucbController != null)
                    _linucbController.Tick(dt);

                // ===== PHASE 4a: META-ARCHITECT =====

                if (_metaArchitect != null)
                    _metaArchitect.Tick(dt);

                // ===== VISUALIZATION UPDATE =====

                _agentRenderer.UpdatePositions();
                _worldBlockRenderer.UpdatePositions();

                // Phase 2D: Wire earthquake targeting to tower highlight
                if (ChaosManager != null)
                {
                    _towerRenderer.SetHighlightActive(ChaosManager.IsEarthquakeTargeting);
                }
            }

            // ===== MATCH TICK (Sprint 1) =====

            if (MatchManager != null)
            {
                MatchManager.Tick(dt);
            }
        }

        private void LateUpdate()
        {
            if (!_initialized) return;

            // ===== RENDER =====

            _towerRenderer.Render();
            _agentRenderer.Render();
            _worldBlockRenderer.Render();

            // ===== CAMERA FOLLOW =====

            if (CameraController != null && CameraController.Mode == CameraMode.Follow)
            {
                // Update target center to followed agent's position
                // For now, orbit around grid center
            }
        }

        // ===== DIAGNOSTICS =====

        /// <summary>
        /// Test pathfinding connectivity from each resource node to the tower center.
        /// Logs results to console for debugging reachability issues.
        /// </summary>
        private void DiagnoseResourceConnectivity()
        {
            GridConfig gridConfig = Config.GridConfig;
            GridCoord towerCenter = new GridCoord(
                Config.BuildingConfig.TowerCenterX,
                Config.BuildingConfig.TowerCenterY, 0);

            // Find a walkable cell near the tower center for pathfinding
            GridCoord towerGoal = towerCenter;
            if (!_grid.IsWalkable(towerGoal))
            {
                // Search nearby for walkable cell
                for (int r = 1; r <= 5; r++)
                {
                    bool found = false;
                    for (int dy = -r; dy <= r && !found; dy++)
                    {
                        for (int dx = -r; dx <= r && !found; dx++)
                        {
                            if (dx > -r && dx < r && dy > -r && dy < r) continue;
                            int nx = towerCenter.X + dx;
                            int ny = towerCenter.Y + dy;
                            if (nx < 0 || nx >= _grid.Width || ny < 0 || ny >= _grid.Height) continue;
                            GridCoord c = new GridCoord(nx, ny, 0);
                            if (_grid.IsWalkable(c))
                            {
                                towerGoal = c;
                                found = true;
                            }
                        }
                    }
                    if (found) break;
                }
            }

            int totalNodes = _resourceManager.TotalNodeCount;
            int reachable = 0;
            int unreachable = 0;

            var pathBuffer = new Unity.Collections.NativeList<GridCoord>(256, Unity.Collections.Allocator.Temp);
            var pfConfig = PathfindingConfig.FromGridConfig(gridConfig);
            var astar = new AStarPathfinder(gridConfig.MaxNodesPerPath);

            for (int i = 0; i < totalNodes; i++)
            {
                ResourceNode node = _resourceManager.GetNode(i);
                if (!node.IsActive) continue;

                pathBuffer.Clear();
                bool found = astar.FindPath(node.Position, towerGoal, _grid, ref pathBuffer, pfConfig);

                if (found)
                {
                    reachable++;
                }
                else
                {
                    unreachable++;
                    Debug.LogWarning(string.Concat("[Connectivity] Resource node ", i.ToString(),
                        " at (", node.Position.X.ToString(), ",", node.Position.Y.ToString(),
                        ") UNREACHABLE from tower at (", towerGoal.X.ToString(), ",",
                        towerGoal.Y.ToString(), ")"));
                }
            }

            pathBuffer.Dispose();
            astar.Dispose();

            Debug.Log(string.Concat("[Connectivity] Resource→Tower: ", reachable.ToString(),
                "/", totalNodes.ToString(), " reachable, ", unreachable.ToString(), " unreachable"));

            if (unreachable > 0)
            {
                Debug.LogWarning("[Connectivity] Some resources are unreachable! " +
                    "Check obstacle density and corridor generation in SharedGrid.Generate().");
            }
        }

        // ===== GRID CHANGE HANDLER =====

        private void OnGridChanged(GridCoord coord, CellState oldState, CellState newState)
        {
            // Notify tower renderer to rebuild when Built flag changes (added OR removed).
            // XOR detects any change in the Built bit between old and new state.
            if (((oldState ^ newState) & CellState.Built) != 0)
            {
                _towerRenderer.MarkDirty();

                // Phase 2C: Record pop-in animation for newly placed blocks
                // Only trigger when Built flag is ADDED (not removed)
                if ((newState & CellState.Built) != 0 && (oldState & CellState.Built) == 0)
                {
                    _towerRenderer.RecordPlacement(coord);
                }
            }
        }

        // ===== CLEANUP =====

        private void OnDestroy()
        {
            if (!_initialized) return;

            _grid.OnGridChanged -= OnGridChanged;

            if (_demolitionManager != null)
                _demolitionManager.Dispose();

            if (_agentSpawner != null)
                _agentSpawner.Dispose();

            if (_metrics != null)
                _metrics.Dispose();

            if (_pathManager != null)
                _pathManager.Dispose();

            if (_grid != null)
                _grid.Dispose();
        }
    }
}
