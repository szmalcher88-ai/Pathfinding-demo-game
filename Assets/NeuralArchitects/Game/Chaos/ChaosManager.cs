// ChaosManager.cs - Sprint 1+2B+2B-3: Block Destruction + Earthquake Event System
// Handles player input (left-click single destroy, E+click earthquake AoE),
// math-based raycasting, entropy management, and queuing destructions.
// Sprint 2B-3: Earthquake triggers a visual event sequence (camera shake, ghost blocks, delayed debris).
// NO Physics.Raycast — uses mathematical Plane intersection per layer.

using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Player-facing destruction system. Converts mouse clicks into block destructions
    /// using mathematical raycasting (no colliders). Supports single-block destruction
    /// and area-of-effect earthquake ability with visual event sequence.
    /// </summary>
    public class ChaosManager : MonoBehaviour
    {
        // ===== CONFIGURATION =====

        [Header("Entropy")]
        [Tooltip("Maximum entropy energy the player can store")]
        [SerializeField] private float _maxEntropy = 100f;

        [Tooltip("Entropy cost to destroy one block")]
        [SerializeField] private float _destroyCost = 20f;

        [Header("Dynamic Economy (Sprint 2A)")]
        [Tooltip("Base entropy regen per second when colony is idle")]
        [SerializeField] private float _baseRegen = 2f;

        [Tooltip("Scaling factor for RPM-based entropy gain")]
        [SerializeField] private float _throughputFactor = 0.5f;

        [Header("Earthquake (Sprint 2B)")]
        [Tooltip("Entropy cost to trigger an earthquake")]
        [SerializeField] private float _earthquakeCost = 50f;

        [Tooltip("Cooldown in seconds between earthquakes")]
        [SerializeField] private float _earthquakeCooldown = 18f;

        [Tooltip("Max distance from tower center (in cells beyond footprint) for valid earthquake targeting")]
        [SerializeField] private int _earthquakeMaxRadiusFromCenter = 2;

        // ===== STATE =====

        private float _currentEntropy;
        private Camera _cachedCamera;
        private SharedGrid _grid;
        private VisualizationConfig _vizConfig;
        private MatchManager _matchManager;
        private TowerBuilder _towerBuilder;
        private MetricsCollector _metricsCollector;
        private ResourceManager _resourceManager;
        private int _totalBlocksDestroyed;
        private bool _metricsWarningLogged;

        // Pending destruction queue — single-click only (flushed each frame by SimulationManager)
        private NativeQueue<GridCoord> _pendingDestructions;
        private bool _initialized;

        // Earthquake state (Sprint 2B)
        private bool _earthquakeTargeting;
        private float _earthquakeCooldownTimer;
        private EarthquakeAbility _earthquakeAbility;
        private NativeList<GridCoord> _earthquakeBuffer;

        // Sprint 2B-3/2B-4: Earthquake visual event system
        private EarthquakeEvent _earthquakeEvent;
        private GhostBlockPool _ghostBlockPool;
        private CameraShake _cameraShake;
        private EarthquakeParticles _earthquakeParticles;
        private TowerRenderer _towerRenderer;

        // Sprint 3: Colony adaptation
        private ColonyAdaptation _colonyAdaptation;

        // Obstacle system
        private ObstacleManager _obstacleManager;
        private ObstacleConfig _obstacleConfig;
        private ExperienceMap _experienceMap;
        private int _selectedObstacleType = -1; // -1=none, 0=Cluster, 1=Barrier, 2=TerrainDistortion
        private float _obstacleCooldownTimer;

        // Outpost (System 2A) — indestructibility reference
        private DemolitionOutpost _outpost;

        // Debris spawning — column deduplication (Sprint 2B-2)
        private const float DEBRIS_SPAWN_CHANCE = 0.7f;
        private const float DEBRIS_LIFETIME = 10f;
        private int[] _debrisSpawnedX;
        private int[] _debrisSpawnedY;
        private int _debrisSpawnedCount;
        private bool _debrisPoolWarningLogged;

        // Pre-calculated debris positions for earthquake event (Sprint 2B-3)
        private GridCoord[] _preparedDebrisPositions;
        private int _preparedDebrisCount;

        // ===== PUBLIC ACCESSORS =====

        /// <summary>
        /// Current entropy level.
        /// </summary>
        public float CurrentEntropy { get { return _currentEntropy; } }

        /// <summary>
        /// Maximum entropy capacity.
        /// </summary>
        public float MaxEntropy { get { return _maxEntropy; } }

        /// <summary>
        /// Total blocks destroyed this match.
        /// </summary>
        public int TotalBlocksDestroyed { get { return _totalBlocksDestroyed; } }

        /// <summary>
        /// Current entropy regeneration rate (per second). Dynamic based on RPM.
        /// </summary>
        public float CurrentRegen { get; private set; }

        /// <summary>
        /// Whether the player is currently in earthquake targeting mode.
        /// </summary>
        public bool IsEarthquakeTargeting { get { return _earthquakeTargeting; } }

        /// <summary>
        /// Remaining seconds on earthquake cooldown. 0 = ready.
        /// </summary>
        public float EarthquakeCooldownRemaining { get { return _earthquakeCooldownTimer > 0f ? _earthquakeCooldownTimer : 0f; } }

        /// <summary>
        /// Maximum earthquake cooldown (for HUD bar display).
        /// </summary>
        public float EarthquakeMaxCooldown { get { return _earthquakeCooldown; } }

        /// <summary>
        /// Whether earthquake is ready (off cooldown AND enough entropy).
        /// </summary>
        public bool IsEarthquakeReady { get { return _earthquakeCooldownTimer <= 0f && _currentEntropy >= _earthquakeCost; } }

        /// <summary>
        /// Earthquake entropy cost (for HUD display).
        /// </summary>
        public float EarthquakeCost { get { return _earthquakeCost; } }

        /// <summary>
        /// Currently selected obstacle type. -1 means no obstacle selected.
        /// </summary>
        public int SelectedObstacleType { get { return _selectedObstacleType; } }

        /// <summary>
        /// Remaining seconds on obstacle placement cooldown. 0 = ready.
        /// </summary>
        public float ObstacleCooldownRemaining { get { return _obstacleCooldownTimer > 0f ? _obstacleCooldownTimer : 0f; } }

        /// <summary>
        /// Number of currently active obstacles.
        /// </summary>
        public int ActiveObstacleCount { get { return _obstacleManager != null ? _obstacleManager.ActiveCount : 0; } }

        /// <summary>
        /// Maximum active obstacles allowed.
        /// </summary>
        public int MaxActiveObstacles { get { return _obstacleManager != null ? _obstacleManager.MaxObstacles : 0; } }

        /// <summary>
        /// Get entropy cost for a given obstacle type index.
        /// </summary>
        public float GetObstacleCost(int typeIndex)
        {
            if (_obstacleConfig == null) return 0f;
            return _obstacleConfig.GetCost((ObstacleType)typeIndex);
        }

        // ===== LIFECYCLE =====

        private void Awake()
        {
            // Cache Camera.main in Awake — do NOT call per-frame (allocates via FindGameObjectWithTag)
            _cachedCamera = Camera.main;
        }

        /// <summary>
        /// Initialize with system references. Called by SimulationManager after all systems created.
        /// </summary>
        public void Initialize(SharedGrid grid, VisualizationConfig vizConfig,
            MatchManager matchManager, TowerBuilder towerBuilder, MetricsCollector metricsCollector,
            ResourceManager resourceManager, GhostBlockPool ghostBlockPool, CameraShake cameraShake,
            EarthquakeParticles earthquakeParticles, TowerRenderer towerRenderer,
            ColonyAdaptation colonyAdaptation,
            ObstacleManager obstacleManager, ObstacleConfig obstacleConfig,
            ExperienceMap experienceMap,
            DemolitionOutpost outpost)
        {
            _grid = grid;
            _vizConfig = vizConfig;
            _matchManager = matchManager;
            _towerBuilder = towerBuilder;
            _metricsCollector = metricsCollector;
            _resourceManager = resourceManager;
            _ghostBlockPool = ghostBlockPool;
            _cameraShake = cameraShake;
            _earthquakeParticles = earthquakeParticles;
            _towerRenderer = towerRenderer;
            _colonyAdaptation = colonyAdaptation;
            _obstacleManager = obstacleManager;
            _obstacleConfig = obstacleConfig;
            _experienceMap = experienceMap;
            _outpost = outpost;
            _currentEntropy = _maxEntropy;
            CurrentRegen = _baseRegen;
            _pendingDestructions = new NativeQueue<GridCoord>(Allocator.Persistent);

            // Earthquake ability (Sprint 2B)
            _earthquakeAbility = new EarthquakeAbility(EarthquakeConfig.Default);
            _earthquakeBuffer = new NativeList<GridCoord>(256, Allocator.Persistent);
            _earthquakeCooldownTimer = 0f;
            _earthquakeTargeting = false;

            // Sprint 2B-3/2B-4: Earthquake visual event sequencer
            _earthquakeEvent = new EarthquakeEvent(_cameraShake, _ghostBlockPool,
                _towerRenderer, _earthquakeParticles);

            // Debris column deduplication arrays (Sprint 2B-2)
            _debrisSpawnedX = new int[16];
            _debrisSpawnedY = new int[16];
            _debrisSpawnedCount = 0;

            // Pre-allocated debris position buffer (Sprint 2B-3)
            _preparedDebrisPositions = new GridCoord[16];
            _preparedDebrisCount = 0;

            _initialized = true;
        }

        private void OnDestroy()
        {
            if (_pendingDestructions.IsCreated)
                _pendingDestructions.Dispose();
            if (_earthquakeBuffer.IsCreated)
                _earthquakeBuffer.Dispose();
        }

        // ===== TICK =====

        /// <summary>
        /// Process player input and regenerate entropy.
        /// Called by SimulationManager each frame (not Update, for controlled execution order).
        /// </summary>
        private bool _tickLoggedOnce;

        public void Tick(float dt)
        {
            if (!_initialized)
            {
                if (!_tickLoggedOnce)
                {
                    Debug.LogWarning("[Chaos] Tick called but NOT initialized!");
                    _tickLoggedOnce = true;
                }
                return;
            }

            // Gate: only process during active match
            if (_matchManager != null && !_matchManager.IsMatchRunning()) return;

            // Dynamic entropy regen (Sprint 2A): sqrt curve from RPM
            if (_metricsCollector != null)
            {
                float rpm = _metricsCollector.CurrentRPM;
                float dynamicGain = math.sqrt(rpm) * _throughputFactor;
                CurrentRegen = _baseRegen + dynamicGain;
            }
            else
            {
                if (!_metricsWarningLogged)
                {
                    Debug.LogWarning("[Chaos] MetricsCollector is null — using base regen only");
                    _metricsWarningLogged = true;
                }
                CurrentRegen = _baseRegen;
            }

            _currentEntropy = math.min(_currentEntropy + CurrentRegen * dt, _maxEntropy);

            // ===== EARTHQUAKE EVENT TICK (Sprint 2B-3) =====
            if (_earthquakeEvent != null && _earthquakeEvent.IsActive)
            {
                _earthquakeEvent.Tick(dt);
            }

            // ===== EARTHQUAKE COOLDOWN =====

            if (_earthquakeCooldownTimer > 0f)
                _earthquakeCooldownTimer -= dt;

            // ===== OBSTACLE COOLDOWN =====

            if (_obstacleCooldownTimer > 0f)
                _obstacleCooldownTimer -= dt;

            // ===== OBSTACLE TYPE SELECTION (Z/X/C keys, V to cancel) =====
            // Note: Alpha1/2 are used by CameraController for camera modes

            if (Input.GetKeyDown(KeyCode.Z))
            {
                _selectedObstacleType = 0; // Cluster
                _earthquakeTargeting = false;
            }
            else if (Input.GetKeyDown(KeyCode.X))
            {
                _selectedObstacleType = 1; // Barrier
                _earthquakeTargeting = false;
            }
            else if (Input.GetKeyDown(KeyCode.C))
            {
                _selectedObstacleType = 2; // TerrainDistortion
                _earthquakeTargeting = false;
            }
            else if (Input.GetKeyDown(KeyCode.V))
            {
                _selectedObstacleType = -1;
            }

            // ===== OBSTACLE PLACEMENT (left click when obstacle selected) =====

            if (_selectedObstacleType >= 0 && Input.GetMouseButtonDown(0))
            {
                TryPlaceObstacle();
                return; // Consume click
            }

            // ===== EARTHQUAKE TARGETING TOGGLE (E key) =====

            if (Input.GetKeyDown(KeyCode.E))
            {
                if (_earthquakeTargeting)
                {
                    // Cancel targeting mode
                    _earthquakeTargeting = false;
                }
                else if (_earthquakeCooldownTimer <= 0f && _currentEntropy >= _earthquakeCost)
                {
                    // Enter targeting mode
                    _earthquakeTargeting = true;
                }
            }

            // Cancel targeting with Escape or right-click
            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButtonDown(1))
            {
                if (_earthquakeTargeting)
                    _earthquakeTargeting = false;
                if (_selectedObstacleType >= 0)
                    _selectedObstacleType = -1;
            }

            // ===== INPUT: EARTHQUAKE ACTIVATION (left click in targeting mode) =====

            if (_earthquakeTargeting && Input.GetMouseButtonDown(0))
            {
                TryActivateEarthquake();
                return; // Consume the click — don't fall through to single-block destroy
            }

            // ===== INPUT: SINGLE-CLICK DESTRUCTION (existing, only when NOT targeting) =====

            if (!_earthquakeTargeting && Input.GetMouseButtonDown(0))
            {
                TryDestroyBlock();
            }
        }

        // ===== OBSTACLE PLACEMENT =====

        /// <summary>
        /// Attempt to place an obstacle at the clicked position.
        /// Raycasts to layer 0 ground plane, validates entropy and cooldown.
        /// </summary>
        private void TryPlaceObstacle()
        {
            if (_obstacleManager == null || _obstacleConfig == null)
                return;
            if (_selectedObstacleType < 0 || _selectedObstacleType > 2)
                return;
            if (_cachedCamera == null)
                return;

            ObstacleType type = (ObstacleType)_selectedObstacleType;
            float cost = _obstacleConfig.GetCost(type);

            if (_currentEntropy < cost)
                return;
            if (_obstacleCooldownTimer > 0f)
                return;

            Ray ray = _cachedCamera.ScreenPointToRay(Input.mousePosition);

            float cellSize = _vizConfig.CellSize;

            // Raycast to layer 0 ground plane
            Plane groundPlane = new Plane(Vector3.up, new Vector3(0f, 0f, 0f));
            float enter;
            if (!groundPlane.Raycast(ray, out enter))
                return;

            Vector3 hitPoint = ray.GetPoint(enter);

            int gridX = (int)(hitPoint.x / cellSize + 0.5f);
            int gridY = (int)(hitPoint.z / cellSize + 0.5f);

            if (gridX < 0 || gridX >= _grid.Width ||
                gridY < 0 || gridY >= _grid.Height)
                return;

            GridCoord origin = new GridCoord(gridX, gridY, 0);

            bool placed = _obstacleManager.TryPlaceObstacle(type, origin,
                _grid, _towerBuilder, _experienceMap);

            if (placed)
            {
                _currentEntropy -= cost;
                _obstacleCooldownTimer = _obstacleConfig.PlacementCooldown;
            }
        }

        // ===== EARTHQUAKE ACTIVATION =====

        /// <summary>
        /// Attempt to activate earthquake at the clicked position.
        /// Raycasts to layer 0 only, validates within tower footprint + buffer.
        /// </summary>
        private void TryActivateEarthquake()
        {
            if (_cachedCamera == null)
            {
                Debug.LogWarning("[Earthquake] _cachedCamera is null!");
                return;
            }
            if (_currentEntropy < _earthquakeCost)
            {
                return;
            }
            if (_towerBuilder == null)
            {
                Debug.LogWarning("[Earthquake] _towerBuilder is null!");
                return;
            }

            Ray ray = _cachedCamera.ScreenPointToRay(Input.mousePosition);

            float cellSize = _vizConfig.CellSize;
            float layerHeight = _vizConfig.LayerHeight;

            // Raycast to layer 0 ONLY (ground plane at y=0)
            float planeY = 0f;
            Plane groundPlane = new Plane(Vector3.up, new Vector3(0f, planeY, 0f));

            float enter;
            if (!groundPlane.Raycast(ray, out enter))
            {
                return;
            }

            Vector3 hitPoint = ray.GetPoint(enter);

            // Convert to grid coordinates
            int gridX = (int)(hitPoint.x / cellSize + 0.5f);
            int gridY = (int)(hitPoint.z / cellSize + 0.5f);

            // Bounds check
            if (gridX < 0 || gridX >= _grid.Width ||
                gridY < 0 || gridY >= _grid.Height)
            {
                return;
            }

            // Validate: click must be within tower footprint + buffer radius.
            // Uses Chebyshev distance (max of |dx|,|dy|) so the valid area is a square
            // matching the square tower footprint. Euclidean would clip corners.
            int towerCenterX = _towerBuilder.TowerCenterX;
            int towerCenterY = _towerBuilder.TowerCenterY;
            int footprintRadius = _towerBuilder.TowerFootprintRadius;
            int maxDist = footprintRadius + _earthquakeMaxRadiusFromCenter;

            int absDx = gridX - towerCenterX;
            if (absDx < 0) absDx = -absDx;
            int absDy = gridY - towerCenterY;
            if (absDy < 0) absDy = -absDy;
            int chebyshevDist = absDx > absDy ? absDx : absDy;

            if (chebyshevDist > maxDist)
            {
                return;
            }

            // Calculate destruction
            int highestLayer = _towerBuilder.HighestBuiltLayer;
            int destroyed = _earthquakeAbility.CalculateDestruction(
                gridX, gridY,
                towerCenterX, towerCenterY,
                footprintRadius,
                highestLayer,
                _grid,
                _earthquakeBuffer);

            // If no blocks found, cancel — don't waste entropy or cooldown
            if (destroyed == 0)
            {
                return; // Stay in targeting mode, let player try again
            }

            // Guard: don't activate during an active event (cooldown prevents this, but guard anyway)
            if (_earthquakeEvent != null && _earthquakeEvent.IsActive)
            {
                _earthquakeEvent.Abort();
            }

            // ===== SPRINT 2B-3: IMMEDIATE GRID DESTRUCTION + EVENT START =====
            // Grid destruction happens NOW (T+0.00) — agents react immediately.
            // Visual effects (ghost blocks, debris) are handled by the event sequencer.

            for (int i = 0; i < _earthquakeBuffer.Length; i++)
            {
                FlushSingleDestruction(_grid, _earthquakeBuffer[i]);
            }

            // Pre-calculate debris positions (same logic as TrySpawnDebris but don't activate yet)
            _debrisSpawnedCount = 0;
            _preparedDebrisCount = 0;
            for (int i = 0; i < _earthquakeBuffer.Length; i++)
            {
                TryPrepareDebris(_earthquakeBuffer[i].X, _earthquakeBuffer[i].Y);
            }

            // Deduct entropy and start cooldown
            _currentEntropy -= _earthquakeCost;
            _earthquakeCooldownTimer = _earthquakeCooldown;
            _earthquakeTargeting = false;

            // Sprint 3: Notify colony adaptation system
            if (_colonyAdaptation != null)
                _colonyAdaptation.OnEarthquakeUsed();

            // Calculate impact world position for particles (tower center at highest layer)
            Vector3 impactWorldPos = GridToWorld.ToWorld(
                towerCenterX, towerCenterY, highestLayer > 0 ? highestLayer / 2 : 0);

            // Start visual event sequence
            if (_earthquakeEvent != null)
            {
                _earthquakeEvent.Start(_earthquakeBuffer,
                    _preparedDebrisPositions, _preparedDebrisCount,
                    _resourceManager, impactWorldPos);
            }

            // Determine profile for logging
            EarthquakeProfile profile = _earthquakeAbility.GetProfile(
                gridX, gridY, towerCenterX, towerCenterY, footprintRadius);

            Debug.Log(string.Concat("[Earthquake] ACTIVATED at (",
                gridX.ToString(), ",", gridY.ToString(),
                ") profile=", profile.ToString(),
                " blocks=", destroyed.ToString(),
                " debris=", _preparedDebrisCount.ToString(),
                " entropy=", ((int)_currentEntropy).ToString(),
                " cooldown=", _earthquakeCooldown.ToString("F0"), "s"));

            // Per-layer destruction breakdown for balance tuning
            LogEarthquakeBreakdown(destroyed);
        }

        /// <summary>
        /// Log per-layer block counts from the earthquake buffer for balance tuning.
        /// Only called once per earthquake activation — not a hot path.
        /// </summary>
        private void LogEarthquakeBreakdown(int totalDestroyed)
        {
            // Count blocks per layer from the buffer (still populated from CalculateDestruction)
            // Use string.Concat chain — no string.Format, no LINQ
            string breakdown = "[Earthquake] Destruction breakdown:";
            int maxLayer = 0;
            for (int i = 0; i < _earthquakeBuffer.Length; i++)
            {
                if (_earthquakeBuffer[i].Layer > maxLayer)
                    maxLayer = _earthquakeBuffer[i].Layer;
            }

            for (int layer = 0; layer <= maxLayer; layer++)
            {
                int count = 0;
                for (int i = 0; i < _earthquakeBuffer.Length; i++)
                {
                    if (_earthquakeBuffer[i].Layer == layer)
                        count++;
                }
                if (count > 0)
                {
                    breakdown = string.Concat(breakdown, " L", layer.ToString(), "=", count.ToString());
                }
            }
            breakdown = string.Concat(breakdown, " total=", totalDestroyed.ToString());
            Debug.Log(breakdown);
        }

        // ===== MATH RAYCAST (single-click) =====

        /// <summary>
        /// Attempt to find and queue a block for destruction via mathematical raycasting.
        /// Iterates layers top-down, intersects ray with horizontal planes.
        /// </summary>
        private void TryDestroyBlock()
        {
            if (_cachedCamera == null)
            {
                Debug.LogWarning("[Chaos] TryDestroyBlock: _cachedCamera is null!");
                return;
            }
            if (_currentEntropy < _destroyCost)
            {
                return;
            }

            Ray ray = _cachedCamera.ScreenPointToRay(Input.mousePosition);

            float cellSize = _vizConfig.CellSize;
            float layerHeight = _vizConfig.LayerHeight;
            int layerCount = _grid.LayerCount;

            // Iterate from highest layer down to layer 1 (layer 0 is protected for single-click)
            for (int layer = layerCount - 1; layer >= 1; layer--)
            {
                // Create horizontal plane at this layer's world Y position
                float planeY = layer * layerHeight;
                Plane layerPlane = new Plane(Vector3.up, new Vector3(0f, planeY, 0f));

                float enter;
                if (!layerPlane.Raycast(ray, out enter))
                    continue;

                // Get the world-space hit point
                Vector3 hitPoint = ray.GetPoint(enter);

                // Convert world position to grid coordinates
                int gridX = (int)(hitPoint.x / cellSize + 0.5f);
                int gridY = (int)(hitPoint.z / cellSize + 0.5f);

                // Bounds check
                if (gridX < 0 || gridX >= _grid.Width ||
                    gridY < 0 || gridY >= _grid.Height)
                    continue;

                GridCoord target = new GridCoord(gridX, gridY, layer);
                CellState state = _grid.GetCell(target);

                // Only destroy cells that have the Built flag
                if ((state & CellState.Built) == 0)
                    continue;

                // Skip outpost cells (indestructible)
                if (_outpost != null && _outpost.IsOutpostCell(target))
                    continue;

                // Valid target found — deduct entropy and enqueue destruction
                _currentEntropy -= _destroyCost;
                _pendingDestructions.Enqueue(target);
                return; // One destruction per click — topmost block wins
            }
        }

        // ===== FLUSH =====

        /// <summary>
        /// Apply all pending single-click block destructions to the grid.
        /// Called by SimulationManager at the start of each frame, before any other system ticks.
        /// Earthquake destructions are now handled inline in TryActivateEarthquake (Sprint 2B-3).
        /// </summary>
        public void FlushPendingActions(SharedGrid grid)
        {
            // ===== SINGLE-CLICK DESTRUCTIONS (no debris) =====
            while (_pendingDestructions.IsCreated && _pendingDestructions.Count > 0)
            {
                GridCoord coord = _pendingDestructions.Dequeue();
                FlushSingleDestruction(grid, coord);
            }
        }

        /// <summary>
        /// Destroy a single block at the given coordinate. Returns true if block was actually destroyed.
        /// </summary>
        private bool FlushSingleDestruction(SharedGrid grid, GridCoord coord)
        {
            // Final validation: bounds and still Built (state may have changed since enqueue)
            if (!grid.IsValid(coord))
            {
                Debug.LogWarning(string.Concat("[Chaos] Flush: invalid coord (",
                    coord.X.ToString(), ",", coord.Y.ToString(), ",L", coord.Layer.ToString(), ")"));
                return false;
            }
            CellState state = grid.GetCell(coord);
            if ((state & CellState.Built) == 0)
            {
                return false; // Silently skip — common during earthquake (block may already be destroyed)
            }

            // Clear Built and Blocked flags — preserves Ramp, Resource, Occupied etc.
            // Each call fires OnGridChanged → TowerRenderer.MarkDirty
            grid.ClearCellFlags(coord, CellState.Built | CellState.Blocked);

            // Ensure Walkable is set so agents can path through the cleared cell
            CellState afterClear = grid.GetCell(coord);
            if ((afterClear & CellState.Walkable) == 0)
            {
                grid.SetCellFlags(coord, CellState.Walkable);
            }

            // Notify TowerBuilder to re-enable the build site and fix counters
            if (_towerBuilder != null)
                _towerBuilder.OnBlockDestroyed(coord);

            _totalBlocksDestroyed++;
            return true;
        }

        /// <summary>
        /// Pre-calculate a debris spawn position for a destroyed earthquake block.
        /// Same logic as old TrySpawnDebris but stores position instead of activating.
        /// Sprint 2B-3: debris activation is delayed to T+0.30 by EarthquakeEvent.
        /// </summary>
        private void TryPrepareDebris(int x, int y)
        {
            if (_resourceManager == null) return;
            if (_preparedDebrisCount >= 16) return;

            // Column deduplication: only 1 debris per (x,y) column per earthquake
            for (int j = 0; j < _debrisSpawnedCount; j++)
            {
                if (_debrisSpawnedX[j] == x && _debrisSpawnedY[j] == y)
                    return; // Already prepared debris at this column
            }

            // 70% chance to spawn debris
            if (DeterministicRNG.NextFloat01() >= DEBRIS_SPAWN_CHANCE)
                return;

            // Find spawn position (outside tower footprint, 2-4 cells from edge)
            GridCoord spawnPos = _resourceManager.FindDebrisSpawnPosition(x, y);
            if (spawnPos == GridCoord.Invalid)
            {
                if (!_debrisPoolWarningLogged)
                {
                    Debug.LogWarning("[Chaos] No valid debris spawn position");
                    _debrisPoolWarningLogged = true;
                }
                return;
            }

            // Store position for EarthquakeEvent to activate later
            _preparedDebrisPositions[_preparedDebrisCount] = spawnPos;
            _preparedDebrisCount++;

            // Track column for deduplication
            if (_debrisSpawnedCount < 16)
            {
                _debrisSpawnedX[_debrisSpawnedCount] = x;
                _debrisSpawnedY[_debrisSpawnedCount] = y;
                _debrisSpawnedCount++;
            }
        }
    }
}
