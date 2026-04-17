// ObstacleManager.cs — Obstacle Mechanics
// Manages obstacle pool, lifetime tracking, grid modification, removal, and render data.
// Terrain Distortion: dynamic shifting maze where blocks pop up/down within affected area.
// Plain C# class (not MonoBehaviour). Zero per-frame allocations.

using UnityEngine;
using Unity.Mathematics;

namespace NeuralArchitects
{
    /// <summary>
    /// Manages all player-placed obstacles: pooling, lifetime, grid modification,
    /// dynamic terrain distortion maze, and render data generation.
    /// </summary>
    public class ObstacleManager
    {
        // ===== CONSTANTS =====

        /// <summary>Max cells any single obstacle can affect (TerrainRadius=3 → 7×7=49).</summary>
        private const int MAX_CELLS_PER_OBSTACLE = 49;

        /// <summary>Rise/lower animation duration for terrain distortion blocks.</summary>
        private const float TERRAIN_ANIM_DURATION = 0.15f;

        // ===== CONFIGURATION =====

        private readonly ObstacleConfig _config;

        // ===== POOL =====

        private readonly ObstacleData[] _obstacles;
        private readonly GridCoord[] _cellPool;
        private readonly float[] _cellLandTimes;  // Per-cell: relative time from spawn when cell lands
        private readonly bool[] _cellApplied;      // Per-cell: whether grid change has been applied
        private readonly int _maxObstacles;
        private int _activeCount;
        private int _nextId;

        // ===== TERRAIN DISTORTION STATE =====

        private readonly bool[] _terrainCellRaised;     // Per-cell: currently raised (blocking)
        private readonly float[] _terrainNextToggle;     // Per-cell: Time.time when cell should toggle
        private readonly float[] _terrainAnimStart;      // Per-cell: Time.time of last rise/lower transition
        private readonly Unity.Mathematics.Random[] _terrainRng; // Per-obstacle: child RNG for toggle timing

        // ===== RENDER DATA (pre-allocated) =====

        private readonly Matrix4x4[] _renderMatrices;
        private readonly Color[] _renderColors;
        private readonly int _maxRenderCells;

        // Per-obstacle-slot random rotations for cluster visual (seeded, computed once)
        private readonly Quaternion[] _clusterRotations;
        private readonly Vector3[] _clusterScatters;

        // ===== OUTPOST REFERENCE =====

        private DemolitionOutpost _outpost;

        // ===== VFX REFERENCE =====

        private ObstacleSpawnVFX _spawnVFX;
        private VisualizationConfig _vizConfig;

        // ===== COLORS =====

        private static readonly Color CLUSTER_COLOR = new Color(0.6f, 0.15f, 0.1f);
        private static readonly Color BARRIER_COLOR = new Color(0.3f, 0.3f, 0.35f);
        private static readonly Color TERRAIN_COLOR = new Color(0.5f, 0.2f, 0.6f);

        // ===== CONSTRUCTOR =====

        /// <summary>
        /// Create an obstacle manager with pre-allocated pools.
        /// </summary>
        public ObstacleManager(ObstacleConfig config)
        {
            _config = config;
            _maxObstacles = config.MaxActiveObstacles;

            int totalCells = _maxObstacles * MAX_CELLS_PER_OBSTACLE;

            _obstacles = new ObstacleData[_maxObstacles];
            _cellPool = new GridCoord[totalCells];
            _cellLandTimes = new float[totalCells];
            _cellApplied = new bool[totalCells];

            // Terrain distortion per-cell state
            _terrainCellRaised = new bool[totalCells];
            _terrainNextToggle = new float[totalCells];
            _terrainAnimStart = new float[totalCells];
            _terrainRng = new Unity.Mathematics.Random[_maxObstacles];

            _maxRenderCells = totalCells;
            _renderMatrices = new Matrix4x4[_maxRenderCells];
            _renderColors = new Color[_maxRenderCells];

            _clusterRotations = new Quaternion[_maxRenderCells];
            _clusterScatters = new Vector3[_maxRenderCells];

            // Pre-compute seeded rotations for each possible cell slot
            for (int i = 0; i < _maxRenderCells; i++)
            {
                uint seed = (uint)(i * 73856093 + 19349669);
                float rotY = (seed % 360000) / 1000f;
                seed *= 2654435761;
                float rotX = ((seed % 20000) / 1000f) - 10f;
                seed *= 2654435761;
                float rotZ = ((seed % 20000) / 1000f) - 10f;
                seed *= 2654435761;
                float scatterX = ((seed % 200) / 1000f) - 0.1f;
                seed *= 2654435761;
                float scatterZ = ((seed % 200) / 1000f) - 0.1f;

                _clusterRotations[i] = Quaternion.Euler(rotX, rotY, rotZ);
                _clusterScatters[i] = new Vector3(scatterX, 0f, scatterZ);
            }

            _activeCount = 0;
            _nextId = 1;
        }

        // ===== PUBLIC ACCESSORS =====

        /// <summary>
        /// Set the outpost reference for proximity rejection.
        /// </summary>
        public void SetOutpost(DemolitionOutpost outpost)
        {
            _outpost = outpost;
        }

        /// <summary>
        /// Set spawn VFX controller and visualization config for obstacle placement effects.
        /// </summary>
        public void SetSpawnVFX(ObstacleSpawnVFX spawnVFX, VisualizationConfig vizConfig)
        {
            _spawnVFX = spawnVFX;
            _vizConfig = vizConfig;
        }

        /// <summary>Number of currently active obstacles.</summary>
        public int ActiveCount { get { return _activeCount; } }

        /// <summary>Maximum allowed active obstacles.</summary>
        public int MaxObstacles { get { return _maxObstacles; } }

        /// <summary>
        /// Get obstacle data at a pool slot index. Caller should check IsActive.
        /// </summary>
        public ObstacleData GetObstacle(int slotIndex)
        {
            return _obstacles[slotIndex];
        }

        /// <summary>Check if an obstacle with the given ID is still active.</summary>
        public bool IsObstacleActive(int obstacleId)
        {
            for (int i = 0; i < _maxObstacles; i++)
            {
                if (_obstacles[i].IsActive && _obstacles[i].Id == obstacleId)
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Fill buffer with origins of all active obstacles.
        /// Buffer must be at least MaxObstacles in size.
        /// </summary>
        public void GetActiveObstacleOrigins(GridCoord[] buffer, out int count)
        {
            count = 0;
            for (int i = 0; i < _maxObstacles; i++)
            {
                if (_obstacles[i].IsActive)
                {
                    buffer[count++] = _obstacles[i].Origin;
                }
            }
        }

        // ===== PLACEMENT =====

        /// <summary>
        /// Try to place an obstacle. Returns true if placed successfully.
        /// Caller is responsible for entropy deduction.
        /// </summary>
        public bool TryPlaceObstacle(ObstacleType type, GridCoord origin,
            SharedGrid grid, TowerBuilder tower, ExperienceMap experienceMap)
        {
            // Validate grid bounds (layer 0 only for obstacles)
            GridCoord groundOrigin = new GridCoord(origin.X, origin.Y, 0);
            bool isValid = grid.IsValid(groundOrigin);
            bool inTower = tower.IsInTowerFootprint(groundOrigin);

            if (!isValid)
                return false;

            // Cannot place inside tower footprint
            if (inTower)
                return false;

            // Find free pool slot
            int slotIndex = -1;
            for (int i = 0; i < _maxObstacles; i++)
            {
                if (!_obstacles[i].IsActive)
                {
                    slotIndex = i;
                    break;
                }
            }
            if (slotIndex < 0)
            {
                Debug.LogWarning("[ObstacleMgr] REJECTED: pool full");
                return false;
            }

            int cellStart = slotIndex * MAX_CELLS_PER_OBSTACLE;
            int cellCount = 0;

            // Calculate affected cells by type
            if (type == ObstacleType.Cluster)
            {
                cellCount = CalculateClusterCells(groundOrigin, grid, cellStart);
            }
            else if (type == ObstacleType.Barrier)
            {
                cellCount = CalculateBarrierCells(groundOrigin, grid, tower, cellStart);
            }
            else // TerrainDistortion
            {
                cellCount = CalculateTerrainCells(groundOrigin, grid, cellStart);
            }

            Debug.Log(string.Concat("[ObstacleMgr] Cell calculation: type=", type.ToString(),
                " cellCount=", cellCount.ToString()));

            if (cellCount == 0)
            {
                Debug.LogWarning("[ObstacleMgr] REJECTED: no valid cells found");
                return false;
            }

            // Record obstacle — grid changes deferred per-cell until each animation lands
            _obstacles[slotIndex].Id = _nextId++;
            _obstacles[slotIndex].Type = type;
            _obstacles[slotIndex].Origin = groundOrigin;
            _obstacles[slotIndex].SpawnTime = Time.time;
            _obstacles[slotIndex].Lifetime = _config.GetLifetime(type);
            _obstacles[slotIndex].IsActive = true;
            _obstacles[slotIndex].CellCount = cellCount;
            _obstacles[slotIndex].CellStartIndex = cellStart;
            _obstacles[slotIndex].GridApplied = false;
            _obstacles[slotIndex].CellsAppliedCount = 0;
            _activeCount++;

            // Clear per-cell applied flags
            for (int c = 0; c < cellCount; c++)
                _cellApplied[cellStart + c] = false;

            // Pre-compute terrain distortion initial states (raised/lowered + stagger)
            if (type == ObstacleType.TerrainDistortion)
            {
                _terrainRng[slotIndex] = DeterministicRNG.CreateChildRNG(
                    _obstacles[slotIndex].Id * 7919 + slotIndex);

                for (int c = 0; c < cellCount; c++)
                {
                    int idx = cellStart + c;
                    _terrainCellRaised[idx] = _terrainRng[slotIndex].NextFloat() < 0.5f;
                    // Relative stagger — converted to absolute in ApplySingleCellChange
                    _terrainNextToggle[idx] = _terrainRng[slotIndex].NextFloat(0f, 1.5f);
                    _terrainAnimStart[idx] = 0f;
                }
            }

            // Trigger spawn VFX — fills _cellLandTimes with per-cell relative land times
            if (_spawnVFX != null && _vizConfig != null)
            {
                if (type == ObstacleType.Cluster)
                {
                    _spawnVFX.SpawnClusterEffect(_cellPool, cellStart, cellCount,
                        _vizConfig, _cellLandTimes);
                }
                else if (type == ObstacleType.Barrier)
                {
                    _spawnVFX.SpawnBarrierEffect(_cellPool, cellStart, cellCount,
                        _vizConfig, _cellLandTimes);
                }
                else
                {
                    _spawnVFX.SpawnTerrainRisingEffect(_cellPool, cellStart, cellCount,
                        groundOrigin, _vizConfig, _cellLandTimes);
                }
            }
            else
            {
                // No VFX — apply immediately (land time = 0)
                for (int c = 0; c < cellCount; c++)
                    _cellLandTimes[cellStart + c] = 0f;
            }

            Debug.Log(string.Concat("[Obstacle] Placed ", type.ToString(),
                " at (", origin.X.ToString(), ",", origin.Y.ToString(),
                ") cells=", cellCount.ToString(),
                " active=", _activeCount.ToString()));

            return true;
        }

        // ===== CELL CALCULATION =====

        private int CalculateClusterCells(GridCoord origin, SharedGrid grid, int cellStart)
        {
            int radius = _config.ClusterRadius;
            int minBlocks = _config.ClusterMinBlocks;
            int maxBlocks = _config.ClusterMaxBlocks;
            int targetBlocks = minBlocks + (int)(DeterministicRNG.NextFloat01() * (maxBlocks - minBlocks + 1));
            if (targetBlocks > maxBlocks) targetBlocks = maxBlocks;

            // Collect candidate walkable cells within radius
            // Use a fixed-size scratch buffer to avoid allocations
            int candidateCount = 0;
            int diameter = radius * 2 + 1;
            int maxCandidates = diameter * diameter;
            if (maxCandidates > MAX_CELLS_PER_OBSTACLE) maxCandidates = MAX_CELLS_PER_OBSTACLE;

            // Store candidates temporarily in the cell pool area (we'll overwrite with chosen cells)
            int tempStart = cellStart;
            for (int dy = -radius; dy <= radius; dy++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    int cx = origin.X + dx;
                    int cy = origin.Y + dy;
                    GridCoord candidate = new GridCoord(cx, cy, 0);

                    if (!grid.IsValid(candidate)) continue;
                    if (!grid.IsWalkable(candidate)) continue;

                    CellState state = grid.GetCell(candidate);
                    if ((state & CellState.Built) != 0) continue;
                    if ((state & CellState.Resource) != 0) continue;
                    if ((state & CellState.Ramp) != 0) continue;

                    // Skip cells near outpost
                    if (_outpost != null && _outpost.State != OutpostState.None
                        && IsNearOutpost(candidate)) continue;

                    if (candidateCount < maxCandidates)
                    {
                        _cellPool[tempStart + candidateCount] = candidate;
                        candidateCount++;
                    }
                }
            }

            if (candidateCount == 0) return 0;
            if (targetBlocks > candidateCount) targetBlocks = candidateCount;

            // Fisher-Yates shuffle first targetBlocks elements using DeterministicRNG
            for (int i = 0; i < targetBlocks && i < candidateCount - 1; i++)
            {
                int remaining = candidateCount - i;
                int swapIdx = i + (int)(DeterministicRNG.NextFloat01() * remaining);
                if (swapIdx >= candidateCount) swapIdx = candidateCount - 1;

                // Swap
                GridCoord tmp = _cellPool[tempStart + i];
                _cellPool[tempStart + i] = _cellPool[tempStart + swapIdx];
                _cellPool[tempStart + swapIdx] = tmp;
            }

            // First targetBlocks entries are now our selected cells
            return targetBlocks;
        }

        private int CalculateBarrierCells(GridCoord origin, SharedGrid grid,
            TowerBuilder tower, int cellStart)
        {
            int length = _config.BarrierLength;
            int width = _config.BarrierWidth;

            // Direction perpendicular to tower center
            int towerCX = tower.TowerCenterX;
            int towerCY = tower.TowerCenterY;
            int toTowerX = towerCX - origin.X;
            int toTowerY = towerCY - origin.Y;

            // Perpendicular: rotate 90 degrees (dx,dy) → (-dy, dx)
            int perpX, perpY;
            if (toTowerX == 0 && toTowerY == 0)
            {
                // At tower center — default to east-west barrier
                perpX = 1;
                perpY = 0;
            }
            else
            {
                // Pick the dominant axis for clean grid alignment
                int absTX = toTowerX < 0 ? -toTowerX : toTowerX;
                int absTY = toTowerY < 0 ? -toTowerY : toTowerY;

                if (absTX >= absTY)
                {
                    // Tower is mostly east/west → barrier runs north-south
                    perpX = 0;
                    perpY = 1;
                }
                else
                {
                    // Tower is mostly north/south → barrier runs east-west
                    perpX = 1;
                    perpY = 0;
                }
            }

            int cellCount = 0;
            int halfLen = length / 2;

            for (int w = 0; w < width; w++)
            {
                for (int l = -halfLen; l <= halfLen; l++)
                {
                    if (cellCount >= MAX_CELLS_PER_OBSTACLE) break;

                    int cx = origin.X + l * perpX + w * toTowerX;
                    int cy = origin.Y + l * perpY + w * toTowerY;

                    // Normalize width offset direction
                    if (w > 0)
                    {
                        int normX = toTowerX == 0 ? 0 : (toTowerX > 0 ? 1 : -1);
                        int normY = toTowerY == 0 ? 0 : (toTowerY > 0 ? 1 : -1);
                        cx = origin.X + l * perpX + w * normX;
                        cy = origin.Y + l * perpY + w * normY;
                    }

                    GridCoord candidate = new GridCoord(cx, cy, 0);
                    if (!grid.IsValid(candidate)) continue;
                    if (!grid.IsWalkable(candidate)) continue;

                    CellState state = grid.GetCell(candidate);
                    if ((state & CellState.Built) != 0) continue;
                    if ((state & CellState.Resource) != 0) continue;
                    if ((state & CellState.Ramp) != 0) continue;

                    _cellPool[cellStart + cellCount] = candidate;
                    cellCount++;
                }
            }

            return cellCount;
        }

        private int CalculateTerrainCells(GridCoord origin, SharedGrid grid, int cellStart)
        {
            int radius = _config.TerrainRadius;
            int cellCount = 0;

            for (int dy = -radius; dy <= radius; dy++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    if (cellCount >= MAX_CELLS_PER_OBSTACLE) break;

                    int cx = origin.X + dx;
                    int cy = origin.Y + dy;
                    GridCoord candidate = new GridCoord(cx, cy, 0);

                    if (!grid.IsValid(candidate)) continue;
                    if (!grid.IsWalkable(candidate)) continue;

                    // Skip cells near outpost
                    if (_outpost != null && _outpost.State != OutpostState.None
                        && IsNearOutpost(candidate)) continue;

                    _cellPool[cellStart + cellCount] = candidate;
                    cellCount++;
                }
            }

            return cellCount;
        }

        // ===== TICK =====

        /// <summary>
        /// Tick all active obstacles. Apply per-cell grid changes as animations land,
        /// toggle terrain distortion cells, remove expired ones.
        /// Called by SimulationManager every frame.
        /// </summary>
        public void Tick(float currentTime, SharedGrid grid, ExperienceMap experienceMap)
        {
            for (int i = 0; i < _maxObstacles; i++)
            {
                if (!_obstacles[i].IsActive) continue;

                // Apply per-cell grid modifications as each animation block lands
                if (!_obstacles[i].GridApplied)
                {
                    float elapsed = currentTime - _obstacles[i].SpawnTime;
                    int cellStart = _obstacles[i].CellStartIndex;
                    int cellCount = _obstacles[i].CellCount;

                    for (int c = 0; c < cellCount; c++)
                    {
                        if (_cellApplied[cellStart + c]) continue;

                        if (elapsed >= _cellLandTimes[cellStart + c])
                        {
                            ApplySingleCellChange(i, c, grid, currentTime);
                            _cellApplied[cellStart + c] = true;
                            _obstacles[i].CellsAppliedCount++;
                        }
                    }

                    if (_obstacles[i].CellsAppliedCount >= cellCount)
                        _obstacles[i].GridApplied = true;
                }

                // Tick terrain distortion cell toggling (dynamic maze)
                if (_obstacles[i].Type == ObstacleType.TerrainDistortion)
                {
                    TickTerrainCells(i, currentTime, grid);
                }

                // Check lifetime expiry
                if (currentTime - _obstacles[i].SpawnTime >= _obstacles[i].Lifetime)
                {
                    RemoveObstacle(i, grid);
                }
            }
        }

        // ===== TERRAIN DISTORTION TICK =====

        /// <summary>
        /// Toggle terrain distortion cells that have reached their next toggle time.
        /// Cells pop up (Blocked) and retract (Walkable) creating a shifting maze.
        /// </summary>
        private void TickTerrainCells(int slotIndex, float currentTime, SharedGrid grid)
        {
            int cellStart = _obstacles[slotIndex].CellStartIndex;
            int cellCount = _obstacles[slotIndex].CellCount;

            for (int c = 0; c < cellCount; c++)
            {
                int idx = cellStart + c;
                if (!_cellApplied[idx]) continue; // Spawn animation hasn't landed yet

                if (currentTime < _terrainNextToggle[idx]) continue;

                GridCoord cell = _cellPool[idx];

                if (_terrainCellRaised[idx])
                {
                    // Lower the block: clear Blocked, set Walkable
                    _terrainCellRaised[idx] = false;
                    grid.ClearCellFlags(cell, CellState.Blocked);
                    grid.SetCellFlags(cell, CellState.Walkable);
                    _terrainNextToggle[idx] = currentTime +
                        _terrainRng[slotIndex].NextFloat(
                            _config.TerrainLoweredTimeMin, _config.TerrainLoweredTimeMax);
                }
                else
                {
                    // Raise the block: clear Walkable, set Blocked
                    _terrainCellRaised[idx] = true;
                    grid.ClearCellFlags(cell, CellState.Walkable);
                    grid.SetCellFlags(cell, CellState.Blocked);
                    _terrainNextToggle[idx] = currentTime +
                        _terrainRng[slotIndex].NextFloat(
                            _config.TerrainRaisedTimeMin, _config.TerrainRaisedTimeMax);
                }

                _terrainAnimStart[idx] = currentTime;
            }
        }

        // ===== PER-CELL GRID APPLICATION =====

        /// <summary>
        /// Apply grid change for a single cell of an obstacle when its animation lands.
        /// For Cluster/Barrier: set Blocked. For TerrainDistortion: initialize dynamic maze cell.
        /// </summary>
        private void ApplySingleCellChange(int slotIndex, int cellIndex,
            SharedGrid grid, float currentTime)
        {
            ObstacleData obs = _obstacles[slotIndex];
            GridCoord cell = _cellPool[obs.CellStartIndex + cellIndex];

            if (obs.Type == ObstacleType.TerrainDistortion)
            {
                // Initialize terrain cell with pre-computed raised/lowered state
                int idx = obs.CellStartIndex + cellIndex;

                // Convert relative stagger to absolute toggle time
                _terrainNextToggle[idx] += currentTime;
                _terrainAnimStart[idx] = currentTime;

                if (_terrainCellRaised[idx])
                {
                    // Start raised: block the cell
                    grid.ClearCellFlags(cell, CellState.Walkable);
                    grid.SetCellFlags(cell, CellState.Blocked);
                }
                // If starting lowered, cell stays Walkable — no grid change needed
            }
            else
            {
                grid.ClearCellFlags(cell, CellState.Walkable);
                grid.SetCellFlags(cell, CellState.Blocked);
            }
        }

        // ===== REMOVAL =====

        /// <summary>
        /// Remove an obstacle by pool index, restoring grid state.
        /// </summary>
        private void RemoveObstacle(int slotIndex, SharedGrid grid)
        {
            ObstacleData obs = _obstacles[slotIndex];
            if (!obs.IsActive) return;

            // Revert only cells whose grid changes were actually applied
            int cellStart = obs.CellStartIndex;
            for (int i = 0; i < obs.CellCount; i++)
            {
                if (!_cellApplied[cellStart + i]) continue;

                GridCoord cell = _cellPool[cellStart + i];

                if (obs.Type == ObstacleType.TerrainDistortion)
                {
                    int idx = cellStart + i;
                    if (_terrainCellRaised[idx])
                    {
                        // Only lower if no other active terrain distortion has this cell raised
                        if (!IsCellRaisedByOtherTerrain(cell, slotIndex))
                        {
                            grid.ClearCellFlags(cell, CellState.Blocked);
                            grid.SetCellFlags(cell, CellState.Walkable);
                        }
                        _terrainCellRaised[idx] = false;
                    }
                    // Lowered cells are already Walkable — no revert needed
                }
                else
                {
                    grid.ClearCellFlags(cell, CellState.Blocked);
                    grid.SetCellFlags(cell, CellState.Walkable);
                }
            }

            _obstacles[slotIndex].IsActive = false;
            _activeCount--;

            Debug.Log(string.Concat("[Obstacle] Expired ", obs.Type.ToString(),
                " id=", obs.Id.ToString(),
                " active=", _activeCount.ToString()));
        }

        /// <summary>
        /// Remove obstacle by ID (for colony clearing via demolition units).
        /// </summary>
        public void RemoveObstacleById(int obstacleId, SharedGrid grid, ExperienceMap experienceMap)
        {
            for (int i = 0; i < _maxObstacles; i++)
            {
                if (_obstacles[i].IsActive && _obstacles[i].Id == obstacleId)
                {
                    RemoveObstacle(i, grid);
                    return;
                }
            }
        }

        // ===== TERRAIN OVERLAP CHECK =====

        /// <summary>
        /// Check if a cell is raised by another active terrain distortion (excluding a given slot).
        /// Used during removal to avoid lowering cells shared with overlapping distortions.
        /// </summary>
        private bool IsCellRaisedByOtherTerrain(GridCoord cell, int excludeSlot)
        {
            for (int i = 0; i < _maxObstacles; i++)
            {
                if (i == excludeSlot) continue;
                if (!_obstacles[i].IsActive) continue;
                if (_obstacles[i].Type != ObstacleType.TerrainDistortion) continue;

                int start = _obstacles[i].CellStartIndex;
                int count = _obstacles[i].CellCount;
                for (int c = 0; c < count; c++)
                {
                    int idx = start + c;
                    if (!_cellApplied[idx]) continue;
                    if (_cellPool[idx].X == cell.X && _cellPool[idx].Y == cell.Y
                        && _cellPool[idx].Layer == cell.Layer
                        && _terrainCellRaised[idx])
                        return true;
                }
            }
            return false;
        }

        // ===== OUTPOST PROXIMITY =====

        /// <summary>
        /// Check if a coordinate is within 2 cells (Chebyshev distance) of any outpost cell.
        /// </summary>
        private bool IsNearOutpost(GridCoord coord)
        {
            // Outpost is 3x3 at origin. Check if coord is within 2 cells of the 3x3 area.
            // Equivalent: check if coord is within the 7x7 area centered on the outpost center.
            GridCoord origin = _outpost.Origin;
            int outpostCX = origin.X + 1;
            int outpostCY = origin.Y + 1;

            int dx = coord.X - outpostCX;
            int dy = coord.Y - outpostCY;
            if (dx < 0) dx = -dx;
            if (dy < 0) dy = -dy;

            // Outpost is 3x3 (radius 1 from center) + 2 cell buffer = check within 3
            return dx <= 3 && dy <= 3;
        }

        // ===== RENDER DATA =====

        /// <summary>
        /// Build render matrices and colors for all active obstacles.
        /// Returns total cell count for rendering.
        /// </summary>
        public int GetRenderData(Matrix4x4[] outputMatrices, Color[] outputColors,
            VisualizationConfig vizConfig)
        {
            int renderCount = 0;
            float cellSize = vizConfig.CellSize;
            Vector3 blockScale = vizConfig.BlockScale;
            float time = Time.time;

            for (int i = 0; i < _maxObstacles; i++)
            {
                if (!_obstacles[i].IsActive) continue;

                ObstacleData obs = _obstacles[i];
                float elapsed = time - obs.SpawnTime;
                float remaining = obs.Lifetime - elapsed;

                // Blink in last 5 seconds
                bool blinkHidden = false;
                if (remaining < 5f)
                {
                    float blink = Mathf.Sin(time * 12f * Mathf.PI);
                    if (blink < 0f) blinkHidden = true;
                }

                if (blinkHidden) continue;

                // Terrain Distortion: animated per-cell rendering (dynamic maze)
                if (obs.Type == ObstacleType.TerrainDistortion)
                {
                    float baseScaleY = blockScale.y * 0.8f;
                    float baseScaleXZ = blockScale.x * 0.8f;

                    for (int c = 0; c < obs.CellCount; c++)
                    {
                        if (renderCount >= outputMatrices.Length) return renderCount;

                        int idx = obs.CellStartIndex + c;
                        if (!_cellApplied[idx]) continue;

                        // Compute animation scale for rise/lower
                        float animTime = time - _terrainAnimStart[idx];
                        float scaleY;

                        if (_terrainCellRaised[idx])
                        {
                            // Rising: scale 0 → 1 over TERRAIN_ANIM_DURATION
                            scaleY = animTime < TERRAIN_ANIM_DURATION
                                ? animTime / TERRAIN_ANIM_DURATION : 1f;
                        }
                        else
                        {
                            // Lowering: scale 1 → 0 over TERRAIN_ANIM_DURATION
                            if (animTime < TERRAIN_ANIM_DURATION)
                                scaleY = 1f - animTime / TERRAIN_ANIM_DURATION;
                            else
                                continue; // Fully lowered — don't render
                        }

                        if (scaleY < 0.01f) continue;

                        GridCoord cell = _cellPool[idx];
                        Vector3 worldPos = GridToWorld.ToWorld(cell);
                        float scaledHeight = baseScaleY * scaleY;
                        worldPos.y += scaledHeight * 0.5f;

                        Vector3 cellScale = new Vector3(baseScaleXZ, scaledHeight, baseScaleXZ);
                        outputMatrices[renderCount] = Matrix4x4.TRS(
                            worldPos, Quaternion.identity, cellScale);
                        outputColors[renderCount] = TERRAIN_COLOR;
                        renderCount++;
                    }

                    continue; // Skip generic cell loop below
                }

                // Cluster / Barrier: static rendered blocks
                Color color;
                Vector3 scale;

                if (obs.Type == ObstacleType.Cluster)
                {
                    color = CLUSTER_COLOR;
                    scale = new Vector3(blockScale.x * 1.1f, blockScale.y * 1.1f, blockScale.z * 1.1f);
                }
                else
                {
                    color = BARRIER_COLOR;
                    scale = new Vector3(blockScale.x, blockScale.y * 1.5f, blockScale.z);
                }

                for (int c = 0; c < obs.CellCount; c++)
                {
                    if (renderCount >= outputMatrices.Length) return renderCount;

                    // Only render cells whose grid change has been applied (animation landed)
                    if (!_cellApplied[obs.CellStartIndex + c]) continue;

                    GridCoord cell = _cellPool[obs.CellStartIndex + c];
                    Vector3 worldPos = GridToWorld.ToWorld(cell);
                    worldPos.y += scale.y * 0.5f;

                    Quaternion rot;
                    if (obs.Type == ObstacleType.Cluster)
                    {
                        int globalIdx = obs.CellStartIndex + c;
                        worldPos += _clusterScatters[globalIdx];
                        rot = _clusterRotations[globalIdx];
                    }
                    else
                    {
                        rot = Quaternion.identity;
                    }

                    outputMatrices[renderCount] = Matrix4x4.TRS(worldPos, rot, scale);
                    outputColors[renderCount] = color;
                    renderCount++;
                }
            }

            return renderCount;
        }
    }
}
