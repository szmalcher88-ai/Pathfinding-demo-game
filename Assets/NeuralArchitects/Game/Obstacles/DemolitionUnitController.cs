// DemolitionUnitController.cs — Per-unit state machine for demolition units
// Navigates to player obstacles, destroys them, seeks next target.
// Plain C# class. Zero per-frame allocations. Uses existing pathfinding.

using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>Demolition unit lifecycle states.</summary>
    public enum DemolitionUnitState
    {
        Inactive,
        Spawning,
        Moving,
        Destroying,
        Seeking,
        Idle,
        Despawning
    }

    /// <summary>
    /// Per-unit state machine for demolition units. Spawns from outpost entrance,
    /// navigates to obstacles, destroys them over 3-6s, despawns after 30s lifetime.
    /// </summary>
    public class DemolitionUnitController
    {
        // ===== CONSTANTS =====

        private const int PATH_BUFFER_SIZE = 256;
        private const float SPAWN_DURATION = 0.5f;
        private const float DESPAWN_DURATION = 0.5f;
        private const float LIFETIME = 30f;
        private const float IDLE_RECHECK_INTERVAL = 1f;
        private const float POST_DESTROY_DELAY = 0.5f;

        // ===== IDENTITY =====

        private readonly int _unitIndex;
        private readonly int _agentId;
        private readonly PathfindingManager _pathManager;
        private readonly ObstacleManager _obstacleManager;

        // ===== STATE =====

        private DemolitionUnitState _state;
        private Vector3 _worldPosition;
        private GridCoord _gridPosition;
        private float _stateTimer;
        private float _lifetimeTimer;
        private int _targetObstacleId;
        private float _destroyDuration;
        private bool _destructionReady;
        private float _idleTimer;
        private Vector3 _targetWorldPos;

        // ===== PATHFINDING =====

        private readonly GridCoord[] _pathBuffer;
        private int _pathLength;
        private int _pathIndex;
        private bool _waitingForPath;
        private int _pendingRequestId;

        // ===== CONSTRUCTOR =====

        /// <summary>
        /// Create a demolition unit controller. Subscribes to pathfinding events.
        /// </summary>
        public DemolitionUnitController(int unitIndex, PathfindingManager pathManager,
            ObstacleManager obstacleManager)
        {
            _unitIndex = unitIndex;
            _agentId = 1000 + unitIndex;
            _pathManager = pathManager;
            _obstacleManager = obstacleManager;

            _state = DemolitionUnitState.Inactive;
            _pathBuffer = new GridCoord[PATH_BUFFER_SIZE];
            _targetObstacleId = -1;

            _pathManager.OnPathComplete += OnPathComplete;
        }

        // ===== PUBLIC ACCESSORS =====

        /// <summary>Current state.</summary>
        public DemolitionUnitState State { get { return _state; } }

        /// <summary>Whether unit is alive (not Inactive).</summary>
        public bool IsActive { get { return _state != DemolitionUnitState.Inactive; } }

        /// <summary>Current world position for rendering.</summary>
        public Vector3 WorldPosition { get { return _worldPosition; } }

        /// <summary>Current grid position.</summary>
        public GridCoord GridPosition { get { return _gridPosition; } }

        /// <summary>ID of obstacle being targeted (-1 if none).</summary>
        public int TargetObstacleId { get { return _targetObstacleId; } }

        /// <summary>True when unit finished destroying its target. Manager reads and clears this.</summary>
        public bool DestructionReady { get { return _destructionReady; } }

        /// <summary>Agent ID used for pathfinding requests.</summary>
        public int AgentId { get { return _agentId; } }

        /// <summary>Destroy progress 0→1 for charge visual phases. 0 when not destroying.</summary>
        public float DestroyProgress
        {
            get
            {
                if (_state != DemolitionUnitState.Destroying) return 0f;
                float t = _stateTimer / _destroyDuration;
                return t > 1f ? 1f : t;
            }
        }

        /// <summary>World position of the target obstacle for lunge direction.</summary>
        public Vector3 TargetWorldPos { get { return _targetWorldPos; } }

        /// <summary>Scale multiplier for spawn/despawn animation (0-1).</summary>
        public float ScaleMultiplier
        {
            get
            {
                if (_state == DemolitionUnitState.Spawning)
                {
                    float t = _stateTimer / SPAWN_DURATION;
                    return t > 1f ? 1f : t;
                }
                if (_state == DemolitionUnitState.Despawning)
                {
                    float t = 1f - _stateTimer / DESPAWN_DURATION;
                    return t < 0f ? 0f : t;
                }
                return 1f;
            }
        }

        // ===== SPAWN =====

        /// <summary>Activate unit at outpost entrance position.</summary>
        public void Spawn(GridCoord entrancePosition)
        {
            _state = DemolitionUnitState.Spawning;
            _gridPosition = entrancePosition;
            _worldPosition = GridToWorld.ToWorld(entrancePosition);
            _worldPosition.y += 0.4f; // Half agent height offset
            _stateTimer = 0f;
            _lifetimeTimer = 0f;
            _targetObstacleId = -1;
            _destructionReady = false;
            _pathLength = 0;
            _pathIndex = 0;
            _waitingForPath = false;
            _idleTimer = 0f;
        }

        // ===== TARGET ASSIGNMENT =====

        /// <summary>
        /// Assign a target obstacle and request path to it.
        /// Called by DemolitionUnitManager when unit is in Seeking state.
        /// </summary>
        public void AssignTarget(GridCoord targetPosition, int obstacleId)
        {
            _targetObstacleId = obstacleId;
            _destructionReady = false;
            _targetWorldPos = GridToWorld.ToWorld(targetPosition);

            Debug.Log(string.Concat("[Demo] Unit ", _unitIndex.ToString(),
                " requesting path from (", _gridPosition.X.ToString(), ",", _gridPosition.Y.ToString(),
                ") to (", targetPosition.X.ToString(), ",", targetPosition.Y.ToString(),
                ") obstacleId=", obstacleId.ToString()));

            // Request path to target
            _pendingRequestId = _pathManager.RequestPath(
                _agentId, _gridPosition, targetPosition,
                PathPriority.High, 15);

            if (_pendingRequestId > 0)
            {
                _waitingForPath = true;
                _state = DemolitionUnitState.Moving;
            }
            else
            {
                Debug.Log(string.Concat("[Demo] Unit ", _unitIndex.ToString(),
                    " path queue full, going Idle"));
                // Queue full — go to idle, will retry
                _state = DemolitionUnitState.Idle;
                _idleTimer = 0f;
            }
        }

        /// <summary>Transition to Idle (no targets available).</summary>
        public void SetIdle()
        {
            _state = DemolitionUnitState.Idle;
            _targetObstacleId = -1;
            _idleTimer = 0f;
        }

        /// <summary>Clear destruction flag after manager has processed it.</summary>
        public void ClearDestructionReady()
        {
            _destructionReady = false;
        }

        // ===== TICK =====

        /// <summary>
        /// Update unit state machine. Call once per frame.
        /// Returns true if unit became Inactive this frame.
        /// </summary>
        public bool Tick(float dt, float moveSpeed, SharedGrid grid)
        {
            if (_state == DemolitionUnitState.Inactive) return false;

            _lifetimeTimer += dt;

            // Check lifetime expiry
            if (_lifetimeTimer >= LIFETIME && _state != DemolitionUnitState.Despawning)
            {
                _state = DemolitionUnitState.Despawning;
                _stateTimer = 0f;
                _targetObstacleId = -1;
                ClearPath();
            }

            _stateTimer += dt;

            switch (_state)
            {
                case DemolitionUnitState.Spawning:
                    TickSpawning();
                    break;

                case DemolitionUnitState.Moving:
                    TickMoving(dt, moveSpeed, grid);
                    break;

                case DemolitionUnitState.Destroying:
                    TickDestroying();
                    break;

                case DemolitionUnitState.Seeking:
                    // Manager handles target assignment externally
                    break;

                case DemolitionUnitState.Idle:
                    TickIdle(dt);
                    break;

                case DemolitionUnitState.Despawning:
                    if (_stateTimer >= DESPAWN_DURATION)
                    {
                        _state = DemolitionUnitState.Inactive;
                        return true;
                    }
                    break;
            }

            return false;
        }

        // ===== STATE HANDLERS =====

        private void TickSpawning()
        {
            if (_stateTimer >= SPAWN_DURATION)
            {
                _state = DemolitionUnitState.Seeking;
                _stateTimer = 0f;
            }
        }

        private void TickMoving(float dt, float moveSpeed, SharedGrid grid)
        {
            if (_waitingForPath) return; // Waiting for pathfinding result

            if (_pathLength == 0)
            {
                // No path — go to seeking
                Debug.Log(string.Concat("[Demo] Unit ", _unitIndex.ToString(),
                    " has no path, returning to Seeking"));
                _state = DemolitionUnitState.Seeking;
                _stateTimer = 0f;
                return;
            }

            // Log first step
            if (_pathIndex == 0)
            {
                Debug.Log(string.Concat("[Demo] Unit ", _unitIndex.ToString(),
                    " starting move, pathLen=", _pathLength.ToString(),
                    " from (", _gridPosition.X.ToString(), ",", _gridPosition.Y.ToString(),
                    ") target=", _targetObstacleId.ToString()));
            }

            // Follow path
            bool arrived = FollowPath(dt, moveSpeed, grid);

            if (arrived)
            {
                ClearPath();

                if (_targetObstacleId < 0)
                {
                    // Returning to outpost — arrived, go to Idle
                    _state = DemolitionUnitState.Idle;
                    _stateTimer = 0f;
                    _idleTimer = 0f;
                    return;
                }

                // Reached target obstacle — start destroying
                Debug.Log(string.Concat("[Demo] Unit ", _unitIndex.ToString(),
                    " arrived at obstacle ", _targetObstacleId.ToString(), ", destroying"));
                _state = DemolitionUnitState.Destroying;
                _stateTimer = 0f;
                _destroyDuration = DeterministicRNG.NextFloat(3f, 6f);
            }
        }

        private void TickDestroying()
        {
            // Check if target obstacle expired or was removed
            if (_targetObstacleId >= 0 && !_obstacleManager.IsObstacleActive(_targetObstacleId))
            {
                Debug.Log(string.Concat("[Demo] Unit ", _unitIndex.ToString(),
                    " target ", _targetObstacleId.ToString(), " expired during Destroying, seeking new"));
                _targetObstacleId = -1;
                _destructionReady = false;
                _state = DemolitionUnitState.Seeking;
                _stateTimer = 0f;
                return;
            }

            if (_stateTimer >= _destroyDuration)
            {
                Debug.Log(string.Concat("[Demo] Unit ", _unitIndex.ToString(),
                    " destroyed obstacle ", _targetObstacleId.ToString(), ", transitioning to Seeking"));
                _destructionReady = true;
                _state = DemolitionUnitState.Seeking;
                _stateTimer = 0f;
            }
        }

        private void TickIdle(float dt)
        {
            _idleTimer += dt;
            if (_idleTimer >= IDLE_RECHECK_INTERVAL)
            {
                // Signal manager to re-check for targets
                _state = DemolitionUnitState.Seeking;
                _stateTimer = 0f;
                _idleTimer = 0f;
            }
        }

        // ===== PATH FOLLOWING =====

        private bool FollowPath(float dt, float moveSpeed, SharedGrid grid)
        {
            if (_pathIndex >= _pathLength) return true;

            GridCoord nextCell = _pathBuffer[_pathIndex];
            Vector3 target = GridToWorld.ToWorld(nextCell);
            target.y += 0.4f; // Half agent height

            float distance = moveSpeed * dt;
            _worldPosition = Vector3.MoveTowards(_worldPosition, target, distance);

            // Check arrival at cell
            float dx = _worldPosition.x - target.x;
            float dz = _worldPosition.z - target.z;
            float sqrDist = dx * dx + dz * dz;

            if (sqrDist < 0.01f)
            {
                _gridPosition = nextCell;
                _pathIndex++;

                // Validate next cell
                if (_pathIndex < _pathLength)
                {
                    GridCoord upcoming = _pathBuffer[_pathIndex];
                    if (!grid.IsWalkable(upcoming))
                    {
                        // Path blocked — go to seeking for re-target
                        ClearPath();
                        _state = DemolitionUnitState.Seeking;
                        _stateTimer = 0f;
                        return false;
                    }
                }

                if (_pathIndex >= _pathLength) return true;
            }

            return false;
        }

        // ===== PATHFINDING CALLBACK =====

        private void OnPathComplete(PathResult result)
        {
            if (result.AgentId != _agentId) return;
            if (result.RequestId != _pendingRequestId) return;

            _waitingForPath = false;

            if (result.Status == PathStatus.Success && result.PathLength > 0)
            {
                int copyLen = result.PathLength;
                if (copyLen > PATH_BUFFER_SIZE) copyLen = PATH_BUFFER_SIZE;

                System.Array.Copy(result.Path, 0, _pathBuffer, 0, copyLen);
                _pathLength = copyLen;
                _pathIndex = 0;

                Debug.Log(string.Concat("[Demo] Unit ", _unitIndex.ToString(),
                    " path received: length=", copyLen.ToString()));

                _pathManager.ReturnPathArray(result.Path);
            }
            else
            {
                Debug.Log(string.Concat("[Demo] Unit ", _unitIndex.ToString(),
                    " path FAILED: status=", result.Status.ToString()));

                // Path failed — go to seeking
                _pathLength = 0;
                _pathIndex = 0;

                if (result.Path != null)
                    _pathManager.ReturnPathArray(result.Path);

                _state = DemolitionUnitState.Seeking;
                _stateTimer = 0f;
            }
        }

        // ===== CLEANUP =====

        private void ClearPath()
        {
            _pathLength = 0;
            _pathIndex = 0;
            _waitingForPath = false;
        }

        /// <summary>Unsubscribe from pathfinding events.</summary>
        public void Dispose()
        {
            _pathManager.OnPathComplete -= OnPathComplete;
        }
    }
}
