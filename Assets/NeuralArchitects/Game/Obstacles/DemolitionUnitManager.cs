// DemolitionUnitManager.cs — Demolition Unit Pool and Spawn Logic
// Manages pool of 3 units, spawn timing, target selection.
// Plain C# class. Zero per-frame allocations.

using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Manages a pool of 3 demolition units: spawning from outpost entrance,
    /// target assignment via scoring heuristic, destruction coordination.
    /// </summary>
    public class DemolitionUnitManager
    {
        // ===== CONSTANTS =====

        private const int POOL_SIZE = 3;
        private const float SPAWN_INTERVAL = 5f;
        private const float MOVE_SPEED = 7f;
        private const float SCORE_DISTANCE_WEIGHT = 0.6f;
        private const float SCORE_AGE_WEIGHT = 0.4f;
        private const float MAX_SCORE_DISTANCE = 30f;

        // ===== REFERENCES =====

        private readonly PathfindingManager _pathManager;
        private readonly ObstacleManager _obstacleManager;
        private readonly DemolitionOutpost _outpost;
        private readonly SharedGrid _grid;
        private readonly TowerBuilder _towerBuilder;
        private readonly ExperienceMap _experienceMap;
        private readonly MazePressureSystem _mazePressure;
        private DemolitionDebris _debris;

        // ===== POOL =====

        private readonly DemolitionUnitController[] _units;
        private float _spawnTimer;
        private bool _firstSpawnTriggered;

        // ===== CONSTRUCTOR =====

        /// <summary>Create demolition unit manager with pre-allocated pool.</summary>
        public DemolitionUnitManager(PathfindingManager pathManager,
            ObstacleManager obstacleManager, DemolitionOutpost outpost,
            SharedGrid grid, TowerBuilder towerBuilder,
            ExperienceMap experienceMap, MazePressureSystem mazePressure)
        {
            _pathManager = pathManager;
            _obstacleManager = obstacleManager;
            _outpost = outpost;
            _grid = grid;
            _towerBuilder = towerBuilder;
            _experienceMap = experienceMap;
            _mazePressure = mazePressure;

            _units = new DemolitionUnitController[POOL_SIZE];
            for (int i = 0; i < POOL_SIZE; i++)
            {
                _units[i] = new DemolitionUnitController(i, pathManager, obstacleManager);
            }

            _spawnTimer = SPAWN_INTERVAL;
        }

        // ===== PUBLIC ACCESSORS =====

        /// <summary>Number of active (non-Inactive) units.</summary>
        public int ActiveUnitCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < POOL_SIZE; i++)
                {
                    if (_units[i].IsActive) count++;
                }
                return count;
            }
        }

        /// <summary>Get unit at pool index (0-2).</summary>
        public DemolitionUnitController GetUnit(int index)
        {
            return _units[index];
        }

        /// <summary>Pool size (always 3).</summary>
        public int PoolSize { get { return POOL_SIZE; } }

        /// <summary>Set debris pool reference for spawning debris on destruction.</summary>
        public void SetDebris(DemolitionDebris debris)
        {
            _debris = debris;
        }

        // ===== TICK =====

        /// <summary>
        /// Update all units, handle destructions, assign targets, spawn new units.
        /// </summary>
        public void Tick(float dt, float currentTime)
        {
            // 1. Tick all active units
            for (int i = 0; i < POOL_SIZE; i++)
            {
                if (!_units[i].IsActive) continue;
                _units[i].Tick(dt, MOVE_SPEED, _grid);
            }

            // 1b. Check Moving units for expired targets — redirect to nearest
            for (int i = 0; i < POOL_SIZE; i++)
            {
                if (!_units[i].IsActive) continue;
                if (_units[i].State != DemolitionUnitState.Moving) continue;
                int tid = _units[i].TargetObstacleId;
                if (tid < 0) continue;
                if (_obstacleManager.IsObstacleActive(tid)) continue;

                // Target expired mid-transit — find nearest obstacle to unit's current position
                RedirectToNearest(i, currentTime);
            }

            // 2. Handle destruction completions
            for (int i = 0; i < POOL_SIZE; i++)
            {
                if (!_units[i].IsActive) continue;
                if (!_units[i].DestructionReady) continue;

                int targetId = _units[i].TargetObstacleId;

                // Spawn visual debris at unit position
                if (_debris != null && targetId >= 0)
                {
                    // Find obstacle type before removing
                    ObstacleType debrisType = ObstacleType.Cluster;
                    int maxObs = _obstacleManager.MaxObstacles;
                    for (int j = 0; j < maxObs; j++)
                    {
                        ObstacleData obs = _obstacleManager.GetObstacle(j);
                        if (obs.IsActive && obs.Id == targetId)
                        {
                            debrisType = obs.Type;
                            break;
                        }
                    }
                    _debris.SpawnDebris(_units[i].WorldPosition, debrisType);
                }

                // Remove the obstacle from grid
                if (targetId >= 0)
                {
                    _obstacleManager.RemoveObstacleById(targetId, _grid, _experienceMap);
                }

                _units[i].ClearDestructionReady();
            }

            // 3. Assign targets for seeking units
            for (int i = 0; i < POOL_SIZE; i++)
            {
                if (!_units[i].IsActive) continue;
                if (_units[i].State != DemolitionUnitState.Seeking) continue;

                TryAssignTarget(i, currentTime);
            }

            // 4. Try to spawn new units
            if (_outpost.State == OutpostState.Active && _mazePressure.IsAlert)
            {
                // First time outpost is active: use shorter 2s delay
                if (!_firstSpawnTriggered)
                {
                    _firstSpawnTriggered = true;
                    _spawnTimer = 2f;
                }

                _spawnTimer -= dt;
                if (_spawnTimer <= 0f)
                {
                    TrySpawnUnit();
                    _spawnTimer = SPAWN_INTERVAL;
                }
            }
            else
            {
                // Reset timer so next spawn is immediate when conditions met again
                _spawnTimer = 0f;
            }
        }

        // ===== SPAWN =====

        private void TrySpawnUnit()
        {
            // Find free slot
            int slot = -1;
            for (int i = 0; i < POOL_SIZE; i++)
            {
                if (!_units[i].IsActive)
                {
                    slot = i;
                    break;
                }
            }
            if (slot < 0) return; // All units active

            // Spawn outside the entrance, not inside the outpost
            GridCoord spawnPos = _outpost.GetSpawnPosition();
            if (!_grid.IsValid(spawnPos) || !_grid.IsWalkable(spawnPos))
            {
                // Fallback to entrance cell
                spawnPos = _outpost.GetEntrancePosition();
            }
            _units[slot].Spawn(spawnPos);
        }

        // ===== TARGET ASSIGNMENT =====

        private void TryAssignTarget(int unitIndex, float currentTime)
        {
            int bestObstacleId = -1;
            GridCoord bestOrigin = new GridCoord(0, 0, 0);
            float bestScore = -1f;

            int towerCX = _towerBuilder.TowerCenterX;
            int towerCY = _towerBuilder.TowerCenterY;
            int maxObs = _obstacleManager.MaxObstacles;

            for (int i = 0; i < maxObs; i++)
            {
                ObstacleData obs = _obstacleManager.GetObstacle(i);
                if (!obs.IsActive) continue;

                // Skip if already targeted by another unit
                if (IsAlreadyTargeted(obs.Id, unitIndex)) continue;

                // Distance score: closer to tower = higher
                int dx = obs.Origin.X - towerCX;
                int dy = obs.Origin.Y - towerCY;
                if (dx < 0) dx = -dx;
                if (dy < 0) dy = -dy;
                int chebyshev = dx > dy ? dx : dy;

                float distScore = 1f - chebyshev / MAX_SCORE_DISTANCE;
                if (distScore < 0f) distScore = 0f;

                // Age score: older = higher
                float elapsed = currentTime - obs.SpawnTime;
                float ageRatio = elapsed / obs.Lifetime;
                if (ageRatio > 1f) ageRatio = 1f;

                float score = distScore * SCORE_DISTANCE_WEIGHT + ageRatio * SCORE_AGE_WEIGHT;

                if (score > bestScore)
                {
                    bestScore = score;
                    bestObstacleId = obs.Id;
                    bestOrigin = obs.Origin;
                }
            }

            if (bestObstacleId >= 0)
            {
                // Path to a walkable cell adjacent to the obstacle (origin is blocked)
                GridCoord pathGoal;
                if (!FindWalkableAdjacentCell(bestOrigin, out pathGoal))
                {
                    // No walkable neighbor — skip this obstacle
                    Debug.Log(string.Concat("[Demo] Unit ", unitIndex.ToString(),
                        " no walkable cell near obstacle ", bestObstacleId.ToString()));
                    _units[unitIndex].SetIdle();
                    return;
                }

                Debug.Log(string.Concat("[Demo] Unit ", unitIndex.ToString(),
                    " assigned target ", bestObstacleId.ToString(),
                    " at (", bestOrigin.X.ToString(), ",", bestOrigin.Y.ToString(),
                    ") pathGoal=(", pathGoal.X.ToString(), ",", pathGoal.Y.ToString(), ")"));
                _units[unitIndex].AssignTarget(pathGoal, bestObstacleId);
            }
            else
            {
                // No targets — return to outpost
                ReturnToOutpost(unitIndex);
            }
        }

        /// <summary>
        /// Redirect a Moving unit to the nearest active obstacle from its current position.
        /// If no obstacle found, return to outpost.
        /// </summary>
        private void RedirectToNearest(int unitIndex, float currentTime)
        {
            GridCoord unitPos = _units[unitIndex].GridPosition;
            int bestId = -1;
            GridCoord bestOrigin = new GridCoord(0, 0, 0);
            int bestDist = int.MaxValue;

            int maxObs = _obstacleManager.MaxObstacles;
            for (int i = 0; i < maxObs; i++)
            {
                ObstacleData obs = _obstacleManager.GetObstacle(i);
                if (!obs.IsActive) continue;
                if (IsAlreadyTargeted(obs.Id, unitIndex)) continue;

                // Manhattan distance from unit's current position
                int dx = obs.Origin.X - unitPos.X;
                int dy = obs.Origin.Y - unitPos.Y;
                if (dx < 0) dx = -dx;
                if (dy < 0) dy = -dy;
                int dist = dx + dy;

                if (dist < bestDist)
                {
                    bestDist = dist;
                    bestId = obs.Id;
                    bestOrigin = obs.Origin;
                }
            }

            if (bestId >= 0)
            {
                // Path to walkable cell adjacent to obstacle
                GridCoord pathGoal;
                if (!FindWalkableAdjacentCell(bestOrigin, out pathGoal))
                {
                    ReturnToOutpost(unitIndex);
                    return;
                }
                _units[unitIndex].AssignTarget(pathGoal, bestId);
            }
            else
            {
                ReturnToOutpost(unitIndex);
            }
        }

        private bool IsAlreadyTargeted(int obstacleId, int excludeUnit)
        {
            for (int i = 0; i < POOL_SIZE; i++)
            {
                if (i == excludeUnit) continue;
                if (!_units[i].IsActive) continue;
                if (_units[i].TargetObstacleId == obstacleId) return true;
            }
            return false;
        }

        // ===== PATHFINDING HELPERS =====

        /// <summary>
        /// Find a walkable cell adjacent to the given origin (4-connected neighbors).
        /// Obstacle cells are blocked, so we path to a neighbor instead.
        /// Returns true if a walkable neighbor was found.
        /// </summary>
        private bool FindWalkableAdjacentCell(GridCoord origin, out GridCoord result)
        {
            // Check 4-connected neighbors (N, S, E, W)
            int[] dxArr = { 0, 0, 1, -1 };
            int[] dyArr = { 1, -1, 0, 0 };

            for (int d = 0; d < 4; d++)
            {
                GridCoord neighbor = new GridCoord(origin.X + dxArr[d], origin.Y + dyArr[d], 0);
                if (_grid.IsValid(neighbor) && _grid.IsWalkable(neighbor))
                {
                    result = neighbor;
                    return true;
                }
            }

            // Try diagonals as fallback
            int[] ddx = { 1, 1, -1, -1 };
            int[] ddy = { 1, -1, 1, -1 };
            for (int d = 0; d < 4; d++)
            {
                GridCoord neighbor = new GridCoord(origin.X + ddx[d], origin.Y + ddy[d], 0);
                if (_grid.IsValid(neighbor) && _grid.IsWalkable(neighbor))
                {
                    result = neighbor;
                    return true;
                }
            }

            result = origin;
            return false;
        }

        /// <summary>
        /// Send a unit back to the outpost spawn position, then Idle.
        /// Uses special target ID = -2 to indicate "returning to outpost".
        /// </summary>
        private void ReturnToOutpost(int unitIndex)
        {
            GridCoord unitPos = _units[unitIndex].GridPosition;
            GridCoord outpostPos = _outpost.GetSpawnPosition();

            // Already near outpost? Just idle
            int dx = unitPos.X - outpostPos.X;
            int dy = unitPos.Y - outpostPos.Y;
            if (dx < 0) dx = -dx;
            if (dy < 0) dy = -dy;
            if (dx + dy <= 3)
            {
                _units[unitIndex].SetIdle();
                return;
            }

            // Path back to outpost (targetId = -1, no obstacle to destroy)
            _units[unitIndex].AssignTarget(outpostPos, -1);
        }

        // ===== CLEANUP =====

        /// <summary>Dispose all unit controllers.</summary>
        public void Dispose()
        {
            for (int i = 0; i < POOL_SIZE; i++)
            {
                _units[i].Dispose();
            }
        }
    }
}
