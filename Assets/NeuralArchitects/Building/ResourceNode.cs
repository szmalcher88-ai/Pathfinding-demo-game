// ResourceNode.cs - Phase 3: Building Logic
// Ground-level resource pickups with depletion and respawn

using System.Diagnostics;
using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Resource node that agents collect from. Located on layer 0.
    /// Depletes after a number of collections and respawns after a timer.
    /// Debris variant: spawned by earthquake, 10s lifetime, no respawn.
    /// </summary>
    public struct ResourceNode
    {
        /// <summary>
        /// Grid position of this resource node.
        /// </summary>
        public GridCoord Position;

        /// <summary>
        /// Remaining resources before depletion.
        /// </summary>
        public int RemainingResources;

        /// <summary>
        /// Maximum resources (for respawn reset).
        /// </summary>
        public int MaxResources;

        /// <summary>
        /// Whether this node is currently active (has resources).
        /// </summary>
        public bool IsActive;

        /// <summary>
        /// Elapsed seconds since depletion (for respawn timing).
        /// </summary>
        public float DepletionElapsed;

        /// <summary>
        /// Time in seconds until respawn after depletion.
        /// </summary>
        public float RespawnTime;

        // ===== DEBRIS FIELDS (Sprint 2B-2) =====

        /// <summary>
        /// True for earthquake-spawned debris nodes.
        /// </summary>
        public bool IsDebris;

        /// <summary>
        /// True = no respawn after depletion or expiry (debris nodes).
        /// </summary>
        public bool IsVolatile;

        /// <summary>
        /// Maximum lifetime in seconds for debris nodes.
        /// </summary>
        public float DebrisLifetime;

        /// <summary>
        /// Elapsed seconds since debris was spawned (counts up toward DebrisLifetime).
        /// </summary>
        public float DebrisElapsed;

        /// <summary>
        /// Time.time after which this debris becomes collectible by agents.
        /// Set to float.MaxValue for uncollectible debris (Sprint 2B-3 delayed activation).
        /// </summary>
        public float CollectibleAfterTime;
    }

    /// <summary>
    /// Manages all resource nodes in the simulation.
    /// Handles spawning, depletion, respawn, and debris pool.
    /// </summary>
    public class ResourceManager
    {
        // ===== STORAGE =====

        private ResourceNode[] _nodes;
        private int _nodeCount;
        private readonly SharedGrid _grid;
        private readonly BuildingConfig _config;
        private readonly Stopwatch _timer;

        // ===== DEBRIS POOL (Sprint 2B-2) =====

        /// <summary>
        /// Pre-allocated debris node pool. Earthquake can destroy max ~9 blocks, pool of 16 is safe.
        /// </summary>
        private const int DEBRIS_POOL_SIZE = 16;

        /// <summary>
        /// Index offset for debris nodes in targeting API. Debris index i → DEBRIS_INDEX_OFFSET + i.
        /// Keeps agent targeting code unchanged — agents just see an index number.
        /// </summary>
        private const int DEBRIS_INDEX_OFFSET = 10000;

        /// <summary>
        /// Debris appears 60% closer than normal resources in scoring, creating local preference.
        /// </summary>
        private const float DEBRIS_DISTANCE_MULTIPLIER = 0.4f;

        /// <summary>
        /// Default lifetime for debris nodes in seconds.
        /// </summary>
        private const float DEBRIS_DEFAULT_LIFETIME = 10f;

        private ResourceNode[] _debrisNodes;
        private int[] _debrisTargetingCounts;

        // Sprint 3: Colony adaptation for dynamic debris bias
        private ColonyAdaptation _colonyAdaptation;

        // ===== TARGETING (LOAD BALANCING) =====

        /// <summary>
        /// Number of agents currently targeting each resource node.
        /// Parallel array to _nodes. Used by FindNearestResource for load balancing.
        /// </summary>
        private int[] _targetingCounts;

        /// <summary>
        /// Total active resource nodes.
        /// </summary>
        public int ActiveNodeCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _nodeCount; i++)
                {
                    if (_nodes[i].IsActive) count++;
                }
                return count;
            }
        }

        /// <summary>
        /// Total resource node count.
        /// </summary>
        public int TotalNodeCount { get { return _nodeCount; } }

        /// <summary>
        /// Number of currently active debris nodes.
        /// </summary>
        public int ActiveDebrisCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < DEBRIS_POOL_SIZE; i++)
                {
                    if (_debrisNodes[i].IsActive) count++;
                }
                return count;
            }
        }

        /// <summary>
        /// Debris pool size (for iteration in renderers).
        /// </summary>
        public int DebrisPoolSize { get { return DEBRIS_POOL_SIZE; } }

        // ===== CONSTRUCTOR =====

        /// <summary>
        /// Create a resource manager.
        /// </summary>
        public ResourceManager(SharedGrid grid, BuildingConfig config)
        {
            _grid = grid;
            _config = config;
            _nodes = new ResourceNode[config.ResourceNodeCount];
            _targetingCounts = new int[config.ResourceNodeCount];
            _nodeCount = 0;
            _timer = new Stopwatch();
            _timer.Start();

            // Pre-allocate debris pool (Sprint 2B-2)
            _debrisNodes = new ResourceNode[DEBRIS_POOL_SIZE];
            _debrisTargetingCounts = new int[DEBRIS_POOL_SIZE];
        }

        // ===== INITIALIZATION =====

        /// <summary>
        /// Spawn resource nodes on layer 0, avoiding the tower area.
        /// </summary>
        public void SpawnResourceNodes()
        {
            _nodeCount = 0;
            int attempts = 0;
            int maxAttempts = _config.ResourceNodeCount * 20;

            // Minimum distance from tower center: towerBaseWidth + 5 ensures nodes are
            // well outside the tower footprint even after pyramid growth.
            int minDist = _config.TowerBaseWidth + 5;

            // Tower footprint bounds (layer 0) for explicit exclusion
            int halfW = _config.TowerBaseWidth / 2;
            int footMinX = _config.TowerCenterX - halfW;
            int footMaxX = _config.TowerCenterX + halfW - 1;
            int footMinY = _config.TowerCenterY - halfW;
            int footMaxY = _config.TowerCenterY + halfW - 1;

            while (_nodeCount < _config.ResourceNodeCount && attempts < maxAttempts)
            {
                attempts++;

                int x = DeterministicRNG.NextInt(1, _grid.Width - 1);
                int y = DeterministicRNG.NextInt(1, _grid.Height - 1);
                GridCoord pos = new GridCoord(x, y, 0);

                // Must be walkable
                if (!_grid.IsWalkable(pos)) continue;

                // Explicit tower footprint exclusion (safety net)
                if (x >= footMinX && x <= footMaxX && y >= footMinY && y <= footMaxY) continue;

                // Must be far enough from tower center (Manhattan distance)
                int dx = x - _config.TowerCenterX;
                if (dx < 0) dx = -dx;
                int dy = y - _config.TowerCenterY;
                if (dy < 0) dy = -dy;
                if (dx + dy < minDist) continue;

                // Check not too close to existing nodes
                bool tooClose = false;
                for (int i = 0; i < _nodeCount; i++)
                {
                    int ndx = _nodes[i].Position.X - x;
                    if (ndx < 0) ndx = -ndx;
                    int ndy = _nodes[i].Position.Y - y;
                    if (ndy < 0) ndy = -ndy;
                    if (ndx + ndy < 3)
                    {
                        tooClose = true;
                        break;
                    }
                }
                if (tooClose) continue;

                // Place resource
                _nodes[_nodeCount] = new ResourceNode
                {
                    Position = pos,
                    RemainingResources = _config.ResourcesPerNode,
                    MaxResources = _config.ResourcesPerNode,
                    IsActive = true,
                    DepletionElapsed = 0f,
                    RespawnTime = _config.ResourceRespawnTime
                };
                _nodeCount++;

                // Mark cell as Resource
                _grid.SetCellFlags(pos, CellState.Resource);
            }

        }

        // ===== TICK =====

        /// <summary>
        /// Update resource nodes — handle respawning of depleted nodes.
        /// Call once per frame.
        /// </summary>
        public void Tick(float deltaTime)
        {
            for (int i = 0; i < _nodeCount; i++)
            {
                // ===== CHECK ACTIVE NODES FOR DYNAMIC BLOCKING =====
                if (_nodes[i].IsActive)
                {
                    if (!_grid.IsWalkable(_nodes[i].Position))
                    {
                        // Node's cell was blocked (e.g., tower built on it) — relocate
                        _nodes[i].IsActive = false;
                        _grid.ClearCellFlags(_nodes[i].Position, CellState.Resource);

                        GridCoord newPos = FindSafeResourcePosition();
                        if (newPos != GridCoord.Invalid)
                        {
                            _nodes[i].Position = newPos;
                            _nodes[i].RemainingResources = _nodes[i].MaxResources;
                            _nodes[i].IsActive = true;
                            _nodes[i].DepletionElapsed = 0f;
                            _grid.SetCellFlags(newPos, CellState.Resource);
                        }
                        else
                        {
                            // Can't find safe position — start depletion timer for retry
                            _nodes[i].DepletionElapsed = 0f;
                        }
                    }
                    continue;
                }

                // ===== HANDLE DEPLETED NODES — RESPAWN =====

                // Volatile nodes (debris) skip respawn entirely
                if (_nodes[i].IsVolatile) continue;

                _nodes[i].DepletionElapsed += deltaTime;
                if (_nodes[i].DepletionElapsed >= _nodes[i].RespawnTime)
                {
                    // If original position is blocked, find a new safe position
                    GridCoord respawnPos = _nodes[i].Position;
                    if (!_grid.IsWalkable(respawnPos))
                    {
                        respawnPos = FindSafeResourcePosition();
                        if (respawnPos == GridCoord.Invalid)
                        {
                            // Still no safe position — retry next respawn cycle
                            _nodes[i].DepletionElapsed = 0f;
                            continue;
                        }
                        _nodes[i].Position = respawnPos;
                    }

                    _nodes[i].RemainingResources = _nodes[i].MaxResources;
                    _nodes[i].IsActive = true;
                    _nodes[i].DepletionElapsed = 0f;
                    _targetingCounts[i] = 0; // Reset targeting on respawn
                    _grid.SetCellFlags(respawnPos, CellState.Resource);
                }
            }

            // ===== DEBRIS LIFETIME CHECK (Sprint 2B-2) =====
            TickDebris(deltaTime);
        }

        /// <summary>
        /// Update debris nodes — expire after lifetime, deactivate and return to pool.
        /// Iterates only the debris pool (max 16), not all resource nodes.
        /// </summary>
        private void TickDebris(float deltaTime)
        {
            for (int i = 0; i < DEBRIS_POOL_SIZE; i++)
            {
                if (!_debrisNodes[i].IsActive) continue;

                _debrisNodes[i].DebrisElapsed += deltaTime;
                if (_debrisNodes[i].DebrisElapsed >= _debrisNodes[i].DebrisLifetime)
                {
                    // Expired — deactivate and return to pool
                    DeactivateDebris(i);
                }
            }
        }

        // ===== SAFE POSITION HELPER =====

        /// <summary>
        /// Find a safe position for a resource node: walkable, outside tower footprint,
        /// far enough from tower center, not too close to other nodes.
        /// </summary>
        private GridCoord FindSafeResourcePosition()
        {
            int minDist = _config.TowerBaseWidth + 5;
            int halfW = _config.TowerBaseWidth / 2;
            int footMinX = _config.TowerCenterX - halfW;
            int footMaxX = _config.TowerCenterX + halfW - 1;
            int footMinY = _config.TowerCenterY - halfW;
            int footMaxY = _config.TowerCenterY + halfW - 1;

            for (int attempt = 0; attempt < 100; attempt++)
            {
                int x = DeterministicRNG.NextInt(1, _grid.Width - 1);
                int y = DeterministicRNG.NextInt(1, _grid.Height - 1);
                GridCoord pos = new GridCoord(x, y, 0);

                if (!_grid.IsWalkable(pos)) continue;

                // Exclude tower footprint
                if (x >= footMinX && x <= footMaxX && y >= footMinY && y <= footMaxY) continue;

                // Minimum Manhattan distance from tower center
                int dx = x - _config.TowerCenterX;
                if (dx < 0) dx = -dx;
                int dy = y - _config.TowerCenterY;
                if (dy < 0) dy = -dy;
                if (dx + dy < minDist) continue;

                // Not too close to existing nodes
                bool tooClose = false;
                for (int i = 0; i < _nodeCount; i++)
                {
                    int ndx = _nodes[i].Position.X - x;
                    if (ndx < 0) ndx = -ndx;
                    int ndy = _nodes[i].Position.Y - y;
                    if (ndy < 0) ndy = -ndy;
                    if (ndx + ndy < 3)
                    {
                        tooClose = true;
                        break;
                    }
                }
                if (tooClose) continue;

                return pos;
            }

            return GridCoord.Invalid;
        }

        // ===== COLLECTION =====

        /// <summary>
        /// Try to collect a resource from the node at the given position.
        /// Checks both normal resource nodes and debris pool.
        /// Returns true if a resource was collected.
        /// </summary>
        public bool TryCollect(GridCoord position)
        {
            // Check normal resource nodes
            for (int i = 0; i < _nodeCount; i++)
            {
                if (!_nodes[i].IsActive) continue;
                if (_nodes[i].Position.X != position.X || _nodes[i].Position.Y != position.Y
                    || _nodes[i].Position.Layer != position.Layer) continue;

                _nodes[i].RemainingResources--;
                if (_nodes[i].RemainingResources <= 0)
                {
                    // Deplete
                    _nodes[i].IsActive = false;
                    _nodes[i].DepletionElapsed = 0f;
                    _grid.ClearCellFlags(position, CellState.Resource);
                }
                return true;
            }

            // Check debris pool (Sprint 2B-2)
            for (int i = 0; i < DEBRIS_POOL_SIZE; i++)
            {
                if (!_debrisNodes[i].IsActive) continue;
                if (_debrisNodes[i].CollectibleAfterTime > Time.time) continue; // Sprint 2B-3: not yet collectible
                if (_debrisNodes[i].Position.X != position.X || _debrisNodes[i].Position.Y != position.Y
                    || _debrisNodes[i].Position.Layer != position.Layer) continue;

                _debrisNodes[i].RemainingResources--;
                if (_debrisNodes[i].RemainingResources <= 0)
                {
                    DeactivateDebris(i);
                }

                return true;
            }

            return false;
        }

        // ===== QUERIES =====

        /// <summary>
        /// Find the best active resource node for an agent. Uses load-balanced scoring:
        /// score = distance + targetingAgents * TARGETING_PENALTY.
        /// Debris nodes get a distance multiplier (0.4x) making them appear closer.
        /// Returns GridCoord.Invalid if none found. Also returns node index via out param.
        /// Debris node indices are encoded as DEBRIS_INDEX_OFFSET + debrisIndex.
        /// </summary>
        public GridCoord FindNearestResource(GridCoord from, out int nodeIndex)
        {
            const int TARGETING_PENALTY = 5;

            int bestScore = int.MaxValue;
            GridCoord bestPos = GridCoord.Invalid;
            nodeIndex = -1;

            // Check normal resource nodes
            for (int i = 0; i < _nodeCount; i++)
            {
                if (!_nodes[i].IsActive) continue;

                // Skip depleted nodes (safety: IsActive should already be false, but double-check)
                if (_nodes[i].RemainingResources <= 0) continue;

                // Skip nodes on blocked/non-walkable cells (dynamically blocked by tower)
                if (!_grid.IsWalkable(_nodes[i].Position)) continue;

                int dist = GridCoord.Manhattan(from, _nodes[i].Position);
                int score = dist + _targetingCounts[i] * TARGETING_PENALTY;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestPos = _nodes[i].Position;
                    nodeIndex = i;
                }
            }

            // Check debris pool — debris appears 60% closer via distance multiplier (Sprint 2B-2)
            for (int i = 0; i < DEBRIS_POOL_SIZE; i++)
            {
                if (!_debrisNodes[i].IsActive) continue;
                if (_debrisNodes[i].RemainingResources <= 0) continue;
                if (_debrisNodes[i].CollectibleAfterTime > Time.time) continue; // Sprint 2B-3: not yet collectible
                if (!_grid.IsWalkable(_debrisNodes[i].Position)) continue;

                int dist = GridCoord.Manhattan(from, _debrisNodes[i].Position);
                // Apply distance bias: debris appears closer, creating local preference
                // Sprint 3: Use dynamic bias from colony adaptation if available
                float debrisBias = _colonyAdaptation != null ? _colonyAdaptation.GetDebrisBias() : DEBRIS_DISTANCE_MULTIPLIER;
                int biasedDist = (int)(dist * debrisBias);
                int score = biasedDist + _debrisTargetingCounts[i] * TARGETING_PENALTY;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestPos = _debrisNodes[i].Position;
                    nodeIndex = DEBRIS_INDEX_OFFSET + i;
                }
            }

            return bestPos;
        }

        /// <summary>
        /// Find the best active resource node (convenience overload without node index).
        /// </summary>
        public GridCoord FindNearestResource(GridCoord from)
        {
            int unused;
            return FindNearestResource(from, out unused);
        }

        // ===== TARGETING API =====

        /// <summary>
        /// Increment the targeting count for a node. Call when agent sets this as target.
        /// Handles both normal nodes (index &lt; DEBRIS_INDEX_OFFSET) and debris nodes.
        /// </summary>
        public void IncrementTargeting(int nodeIndex)
        {
            if (nodeIndex >= DEBRIS_INDEX_OFFSET)
            {
                int di = nodeIndex - DEBRIS_INDEX_OFFSET;
                if (di >= 0 && di < DEBRIS_POOL_SIZE)
                    _debrisTargetingCounts[di]++;
            }
            else if (nodeIndex >= 0 && nodeIndex < _nodeCount)
            {
                _targetingCounts[nodeIndex]++;
            }
        }

        /// <summary>
        /// Decrement the targeting count for a node. Call when agent changes target or arrives.
        /// Handles both normal nodes and debris nodes.
        /// </summary>
        public void DecrementTargeting(int nodeIndex)
        {
            if (nodeIndex >= DEBRIS_INDEX_OFFSET)
            {
                int di = nodeIndex - DEBRIS_INDEX_OFFSET;
                if (di >= 0 && di < DEBRIS_POOL_SIZE)
                {
                    _debrisTargetingCounts[di]--;
                    if (_debrisTargetingCounts[di] < 0)
                        _debrisTargetingCounts[di] = 0;
                }
            }
            else if (nodeIndex >= 0 && nodeIndex < _nodeCount)
            {
                _targetingCounts[nodeIndex]--;
                if (_targetingCounts[nodeIndex] < 0)
                    _targetingCounts[nodeIndex] = 0;
            }
        }

        // ===== META-ARCHITECT SETTERS =====

        /// <summary>
        /// Set the respawn time for all resource nodes. Clamped to [3, 30].
        /// Called by MetaArchitect to adjust resource pressure.
        /// </summary>
        /// <summary>
        /// Set colony adaptation reference for dynamic debris distance bias.
        /// </summary>
        public void SetColonyAdaptation(ColonyAdaptation colonyAdaptation)
        {
            _colonyAdaptation = colonyAdaptation;
        }

        public void SetRespawnTime(float seconds)
        {
            if (seconds < 3f) seconds = 3f;
            if (seconds > 30f) seconds = 30f;
            for (int i = 0; i < _nodeCount; i++)
            {
                _nodes[i].RespawnTime = seconds;
            }
        }

        /// <summary>
        /// Get resource node data by index (for debug display).
        /// </summary>
        public ResourceNode GetNode(int index)
        {
            return _nodes[index];
        }

        // ===== DEBRIS API (Sprint 2B-2) =====

        /// <summary>
        /// Get debris node data by pool index (for rendering/debug).
        /// </summary>
        public ResourceNode GetDebrisNode(int index)
        {
            return _debrisNodes[index];
        }

        /// <summary>
        /// Activate a pooled debris node at the given ground position.
        /// Finds a free pool slot, finds walkable ground cell, sets grid flags.
        /// Returns true if debris was spawned, false if pool full or no valid position.
        /// </summary>
        public bool ActivateDebris(int gridX, int gridY, float lifetime)
        {
            // Find free pool slot
            int slot = -1;
            for (int i = 0; i < DEBRIS_POOL_SIZE; i++)
            {
                if (!_debrisNodes[i].IsActive)
                {
                    slot = i;
                    break;
                }
            }

            if (slot < 0)
            {
                // Pool full — skip silently (spec: log warning once)
                return false;
            }

            // Find valid ground position
            GridCoord spawnPos = FindDebrisSpawnPosition(gridX, gridY);
            if (spawnPos == GridCoord.Invalid) return false;

            // Activate debris node
            _debrisNodes[slot].Position = spawnPos;
            _debrisNodes[slot].RemainingResources = 1;
            _debrisNodes[slot].MaxResources = 1;
            _debrisNodes[slot].IsActive = true;
            _debrisNodes[slot].IsDebris = true;
            _debrisNodes[slot].IsVolatile = true;
            _debrisNodes[slot].DebrisLifetime = lifetime;
            _debrisNodes[slot].DebrisElapsed = 0f;
            _debrisNodes[slot].DepletionElapsed = 0f;
            _debrisNodes[slot].RespawnTime = 0f;
            _debrisNodes[slot].CollectibleAfterTime = 0f; // Immediately collectible
            _debrisTargetingCounts[slot] = 0;

            // Mark cell as Resource on grid
            _grid.SetCellFlags(spawnPos, CellState.Resource);

            return true;
        }

        /// <summary>
        /// Activate debris at a pre-calculated position, but NOT collectible yet.
        /// Returns the pool slot index for later MakeDebrisCollectible call, or -1 on failure.
        /// Sprint 2B-3: used by EarthquakeEvent for delayed collectibility.
        /// </summary>
        public int ActivateDebrisAtPosition(GridCoord spawnPos, float lifetime)
        {
            if (spawnPos == GridCoord.Invalid) return -1;

            // Find free pool slot
            int slot = -1;
            for (int i = 0; i < DEBRIS_POOL_SIZE; i++)
            {
                if (!_debrisNodes[i].IsActive)
                {
                    slot = i;
                    break;
                }
            }

            if (slot < 0) return -1;

            // Activate debris node — uncollectible until MakeDebrisCollectible
            _debrisNodes[slot].Position = spawnPos;
            _debrisNodes[slot].RemainingResources = 1;
            _debrisNodes[slot].MaxResources = 1;
            _debrisNodes[slot].IsActive = true;
            _debrisNodes[slot].IsDebris = true;
            _debrisNodes[slot].IsVolatile = true;
            _debrisNodes[slot].DebrisLifetime = lifetime;
            _debrisNodes[slot].DebrisElapsed = 0f;
            _debrisNodes[slot].DepletionElapsed = 0f;
            _debrisNodes[slot].RespawnTime = 0f;
            _debrisNodes[slot].CollectibleAfterTime = float.MaxValue; // NOT collectible yet
            _debrisTargetingCounts[slot] = 0;

            _grid.SetCellFlags(spawnPos, CellState.Resource);

            return slot;
        }

        /// <summary>
        /// Make a previously uncollectible debris node collectible by agents.
        /// Sprint 2B-3: called by EarthquakeEvent at T+0.65.
        /// </summary>
        public void MakeDebrisCollectible(int debrisIndex)
        {
            if (debrisIndex < 0 || debrisIndex >= DEBRIS_POOL_SIZE) return;
            if (!_debrisNodes[debrisIndex].IsActive) return;
            _debrisNodes[debrisIndex].CollectibleAfterTime = 0f;
        }

        /// <summary>
        /// Deactivate a debris node and return it to the pool.
        /// Clears grid Resource flag and resets targeting.
        /// </summary>
        public void DeactivateDebris(int debrisIndex)
        {
            if (debrisIndex < 0 || debrisIndex >= DEBRIS_POOL_SIZE) return;
            if (!_debrisNodes[debrisIndex].IsActive) return;

            GridCoord pos = _debrisNodes[debrisIndex].Position;
            _debrisNodes[debrisIndex].IsActive = false;
            _debrisTargetingCounts[debrisIndex] = 0;

            // Clear Resource flag on grid (only if no other resource node is on same cell)
            bool otherResourceOnCell = false;
            for (int i = 0; i < _nodeCount; i++)
            {
                if (_nodes[i].IsActive && _nodes[i].Position.X == pos.X
                    && _nodes[i].Position.Y == pos.Y && _nodes[i].Position.Layer == pos.Layer)
                {
                    otherResourceOnCell = true;
                    break;
                }
            }
            if (!otherResourceOnCell)
            {
                for (int i = 0; i < DEBRIS_POOL_SIZE; i++)
                {
                    if (i == debrisIndex) continue;
                    if (_debrisNodes[i].IsActive && _debrisNodes[i].Position.X == pos.X
                        && _debrisNodes[i].Position.Y == pos.Y && _debrisNodes[i].Position.Layer == pos.Layer)
                    {
                        otherResourceOnCell = true;
                        break;
                    }
                }
            }
            if (!otherResourceOnCell)
            {
                _grid.ClearCellFlags(pos, CellState.Resource);
            }
        }

        /// <summary>
        /// Find a valid ground-level spawn position for debris near the given (x,y).
        /// Checks the exact position first, then spirals outward. Must be walkable on layer 0
        /// and not already have a resource on it.
        /// </summary>
        public GridCoord FindDebrisSpawnPosition(int x, int y)
        {
            // Spawn debris OUTSIDE the tower footprint, 2-4 cells from the edge
            // in the direction away from tower center (simulates falling outward).

            int centerX = _config.TowerCenterX;
            int centerY = _config.TowerCenterY;
            int halfW = _config.TowerBaseWidth / 2;
            int footMinX = centerX - halfW;
            int footMaxX = centerX + halfW - 1;
            int footMinY = centerY - halfW;
            int footMaxY = centerY + halfW - 1;

            // Direction from tower center to destroyed block
            float dirX = (float)(x - centerX);
            float dirY = (float)(y - centerY);
            float mag = dirX * dirX + dirY * dirY;

            if (mag < 0.01f)
            {
                // Block is at tower center — pick random outward direction
                dirX = DeterministicRNG.NextFloat01() * 2f - 1f;
                dirY = DeterministicRNG.NextFloat01() * 2f - 1f;
                mag = dirX * dirX + dirY * dirY;
                if (mag < 0.01f) { dirX = 1f; dirY = 0f; mag = 1f; }
            }

            // Normalize
            mag = (float)System.Math.Sqrt(mag);
            float normX = dirX / mag;
            float normY = dirY / mag;

            // Find the tower edge point in this direction
            // Walk from destroyed block outward until we exit the footprint
            int edgeX = x;
            int edgeY = y;
            for (int step = 0; step < 40; step++)
            {
                int nextX = x + (int)(normX * step);
                int nextY = y + (int)(normY * step);
                if (nextX < footMinX || nextX > footMaxX || nextY < footMinY || nextY > footMaxY)
                {
                    edgeX = nextX;
                    edgeY = nextY;
                    break;
                }
                edgeX = nextX;
                edgeY = nextY;
            }

            // Random offset of 2, 3, or 4 cells beyond the edge
            int offset = 2 + DeterministicRNG.NextInt(0, 3); // 0,1,2 → 2,3,4
            int targetX = edgeX + (int)(normX * offset);
            int targetY = edgeY + (int)(normY * offset);

            // Clamp to grid bounds
            if (targetX < 0) targetX = 0;
            if (targetX >= _grid.Width) targetX = _grid.Width - 1;
            if (targetY < 0) targetY = 0;
            if (targetY >= _grid.Height) targetY = _grid.Height - 1;

            // Safety: push outside footprint if somehow still inside
            if (targetX >= footMinX && targetX <= footMaxX &&
                targetY >= footMinY && targetY <= footMaxY)
            {
                // Push outward along dominant axis
                if (System.Math.Abs(normX) >= System.Math.Abs(normY))
                    targetX = normX >= 0 ? footMaxX + 2 : footMinX - 2;
                else
                    targetY = normY >= 0 ? footMaxY + 2 : footMinY - 2;

                if (targetX < 0) targetX = 0;
                if (targetX >= _grid.Width) targetX = _grid.Width - 1;
                if (targetY < 0) targetY = 0;
                if (targetY >= _grid.Height) targetY = _grid.Height - 1;
            }

            // Check target cell
            GridCoord target = new GridCoord(targetX, targetY, 0);
            if (_grid.IsValid(target) && _grid.IsWalkable(target)
                && (_grid.GetCell(target) & CellState.Resource) == 0)
            {
                return target;
            }

            // Fallback: spiral search outward from target, ONLY outside tower footprint
            for (int r = 1; r <= 6; r++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (dx > -r && dx < r && dy > -r && dy < r) continue; // Ring only
                        int nx = targetX + dx;
                        int ny = targetY + dy;
                        if (nx < 0 || nx >= _grid.Width || ny < 0 || ny >= _grid.Height) continue;
                        // Must be outside tower footprint
                        if (nx >= footMinX && nx <= footMaxX &&
                            ny >= footMinY && ny <= footMaxY) continue;
                        GridCoord c = new GridCoord(nx, ny, 0);
                        if (_grid.IsWalkable(c) && (_grid.GetCell(c) & CellState.Resource) == 0)
                        {
                            return c;
                        }
                    }
                }
            }

            return GridCoord.Invalid;
        }
    }
}
