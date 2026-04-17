// AgentController.cs - Phase 3: Agent Behavior
// Agent FSM with 8 states: Idle, SeekingResource, CollectingResource,
// CarryingToSite, PlacingBlock, Exploring, Returning, Stuck.
// Smooth movement via Vector3.MoveTowards with cell interpolation.

using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Controls a single agent's behavior via FSM.
    /// Handles pathfinding requests, movement, resource collection, and block placement.
    /// No MonoBehaviour — pure C# class ticked by AgentSpawner.
    /// </summary>
    public class AgentController
    {
        // ===== IDENTITY =====

        /// <summary>
        /// Unique agent ID.
        /// </summary>
        public int AgentId { get; private set; }

        /// <summary>
        /// Agent role determining behavior.
        /// </summary>
        public AgentRole Role { get; private set; }

        // ===== STATE =====

        /// <summary>
        /// Current FSM state.
        /// </summary>
        public AgentState State { get; private set; }

        /// <summary>
        /// Current grid position (discrete).
        /// </summary>
        public GridCoord GridPosition { get; private set; }

        /// <summary>
        /// Current world position (smooth interpolated).
        /// </summary>
        public Vector3 WorldPosition { get; private set; }

        /// <summary>
        /// Whether the agent is carrying a resource.
        /// </summary>
        public bool IsCarrying { get; private set; }

        /// <summary>
        /// Whether the agent is currently active.
        /// </summary>
        public bool IsActive { get; private set; }

        /// <summary>
        /// Index of the resource node this agent is targeting.
        /// Debris indices are encoded as DEBRIS_INDEX_OFFSET + debrisIndex (10000+).
        /// -1 if not targeting any resource.
        /// </summary>
        public int TargetResourceNodeIndex { get { return _targetResourceNodeIndex; } }

        // ===== REFERENCES =====

        private readonly AgentConfig _config;
        private readonly SharedGrid _grid;
        private readonly PathfindingManager _pathManager;
        private readonly TowerBuilder _towerBuilder;
        private readonly ResourceManager _resourceManager;
        private readonly IExperienceMap _experienceMap;
        private readonly ColonyAdaptation _colonyAdaptation;

        // ===== PATH FOLLOWING =====

        private GridCoord[] _currentPath;
        private int _currentPathLength;
        private int _pathIndex;
        private bool _waitingForPath;
        private int _pendingRequestId;
        private GridCoord _moveTarget;

        // ===== TIMERS =====

        private float _stateTimer;
        private float _stuckTimer;
        private float _actionTimer;

        // ===== BUILD SITE =====

        private int _claimedSiteIndex;
        private GridCoord _targetResource;
        private int _targetResourceNodeIndex;

        // ===== FAILSAFE =====

        private int _consecutivePathFailures;
        private const int MAX_PATH_FAILURES_BEFORE_DROP = 3;

        // ===== EXPLORER =====

        private GridCoord _explorerTarget;

        // ===== CONSTRUCTOR =====

        /// <summary>
        /// Create an agent controller.
        /// </summary>
        public AgentController(int agentId, AgentRole role, GridCoord startPosition,
            AgentConfig config, SharedGrid grid, PathfindingManager pathManager,
            TowerBuilder towerBuilder, ResourceManager resourceManager,
            IExperienceMap experienceMap, ColonyAdaptation colonyAdaptation)
        {
            AgentId = agentId;
            Role = role;
            GridPosition = startPosition;
            WorldPosition = GridToWorld.ToWorld(startPosition);
            _config = config;
            _grid = grid;
            _pathManager = pathManager;
            _towerBuilder = towerBuilder;
            _resourceManager = resourceManager;
            _experienceMap = experienceMap;
            _colonyAdaptation = colonyAdaptation;

            State = AgentState.Idle;
            IsActive = true;
            IsCarrying = false;
            _claimedSiteIndex = -1;
            _targetResource = GridCoord.Invalid;
            _targetResourceNodeIndex = -1;
            _explorerTarget = GridCoord.Invalid;

            // Subscribe to path completions
            _pathManager.OnPathComplete += OnPathComplete;
        }

        // ===== TICK =====

        /// <summary>
        /// Update the agent for one frame. Call from AgentSpawner.
        /// </summary>
        public void Tick(float deltaTime)
        {
            if (!IsActive) return;

            _stateTimer += deltaTime;

            switch (State)
            {
                case AgentState.Idle:
                    TickIdle();
                    break;
                case AgentState.SeekingResource:
                    TickSeekingResource(deltaTime);
                    break;
                case AgentState.CollectingResource:
                    TickCollectingResource(deltaTime);
                    break;
                case AgentState.CarryingToSite:
                    TickCarryingToSite(deltaTime);
                    break;
                case AgentState.PlacingBlock:
                    TickPlacingBlock(deltaTime);
                    break;
                case AgentState.Exploring:
                    TickExploring(deltaTime);
                    break;
                case AgentState.Returning:
                    TickReturning(deltaTime);
                    break;
                case AgentState.Stuck:
                    TickStuck(deltaTime);
                    break;
            }

            // Update stuck detection (applies to movement states)
            if (State == AgentState.SeekingResource || State == AgentState.CarryingToSite
                || State == AgentState.Returning || State == AgentState.Exploring)
            {
                if (!_waitingForPath && _currentPath == null)
                {
                    _stuckTimer += deltaTime;
                    if (_stuckTimer >= _config.StuckTimeout)
                    {
                        TransitionTo(AgentState.Stuck);
                    }
                }
            }
        }

        // ===== STATE TRANSITIONS =====

        private void TransitionTo(AgentState newState)
        {
            // Exit current state: release resources
            if (State == AgentState.SeekingResource && newState != AgentState.CollectingResource)
            {
                // Leaving SeekingResource without collecting — clear targeting
                ClearResourceTarget();
            }
            if (State == AgentState.CarryingToSite || State == AgentState.PlacingBlock)
            {
                if (_claimedSiteIndex >= 0 && newState == AgentState.Stuck)
                {
                    _towerBuilder.ReleaseBuildSite(_claimedSiteIndex);
                    _claimedSiteIndex = -1;
                }
            }

            State = newState;
            _stateTimer = 0f;
            _stuckTimer = 0f;
        }

        // ===== IDLE =====

        private void TickIdle()
        {
            // Rescue: if position blocked by building, teleport to nearby walkable
            if (!_grid.IsWalkable(GridPosition))
            {
                GridCoord rescued = FindNearbyWalkable(GridPosition);
                if (rescued != GridCoord.Invalid)
                {
                    UpdateGridPosition(rescued);
                    WorldPosition = GridToWorld.ToWorld(rescued);
                }
                else
                {
                    // Completely trapped even with radius 12 — go Stuck and retry later
                    TransitionTo(AgentState.Stuck);
                    return;
                }
            }

            switch (Role)
            {
                case AgentRole.Builder:
                case AgentRole.Courier:
                    // Builders and Couriers: seek resources (load-balanced)
                    SetResourceTarget();
                    if (_targetResource != GridCoord.Invalid)
                    {
                        RequestPathTo(_targetResource);
                        TransitionTo(AgentState.SeekingResource);
                    }
                    break;

                case AgentRole.Explorer:
                    // Explorer: find high-cost cells to visit
                    _explorerTarget = FindExplorerTarget();
                    if (_explorerTarget != GridCoord.Invalid)
                    {
                        RequestPathTo(_explorerTarget);
                        TransitionTo(AgentState.Exploring);
                    }
                    break;
            }
        }

        // ===== SEEKING RESOURCE =====

        private void TickSeekingResource(float deltaTime)
        {
            // Rescue FIRST — before anything else, including _waitingForPath.
            // Block placement can trap agents while they wait for path results.
            if (!_grid.IsWalkable(GridPosition))
            {
                GridCoord rescued = FindNearbyWalkable(GridPosition);
                if (rescued != GridCoord.Invalid)
                {
                    UpdateGridPosition(rescued);
                    WorldPosition = GridToWorld.ToWorld(rescued);
                }
                else
                {
                    TransitionTo(AgentState.Stuck);
                    return;
                }
            }

            if (_waitingForPath) return;

            if (_currentPath != null)
            {
                bool arrived = FollowPath(deltaTime);
                if (arrived)
                {
                    _actionTimer = 0f;
                    TransitionTo(AgentState.CollectingResource);
                }
            }
            else
            {
                // Path failed or expired — try again
                SetResourceTarget();
                if (_targetResource != GridCoord.Invalid)
                {
                    RequestPathTo(_targetResource);
                }
                else
                {
                    TransitionTo(AgentState.Idle);
                }
            }
        }

        // ===== COLLECTING RESOURCE =====

        private void TickCollectingResource(float deltaTime)
        {
            _actionTimer += deltaTime;
            if (_actionTimer >= _config.CollectTime)
            {
                // Clear targeting — we've arrived at the node
                ClearResourceTarget();

                // Try to collect
                bool collected = _resourceManager.TryCollect(GridPosition);

                if (collected)
                {
                    IsCarrying = true;

                    // Find a build site to deliver to
                    _claimedSiteIndex = _towerBuilder.ClaimBuildSite(AgentId, GridPosition);
                    if (_claimedSiteIndex >= 0)
                    {
                        BuildSite site = _towerBuilder.GetSite(_claimedSiteIndex);
                        RequestPathTo(site.StandingCell);
                        TransitionTo(AgentState.CarryingToSite);
                    }
                    else
                    {
                        // No build site available — return to idle
                        // (ClaimBuildSite logs throttled diagnostic)
                        TransitionTo(AgentState.Returning);
                    }
                }
                else
                {
                    // Resource depleted before we finished — go idle
                    TransitionTo(AgentState.Idle);
                }
            }
        }

        // ===== CARRYING TO SITE =====

        private void TickCarryingToSite(float deltaTime)
        {
            // Rescue FIRST — before _waitingForPath check.
            // Block placement can trap carrying agents while they wait for path results.
            if (!_grid.IsWalkable(GridPosition))
            {
                GridCoord rescued = FindNearbyWalkable(GridPosition);
                if (rescued != GridCoord.Invalid)
                {
                    UpdateGridPosition(rescued);
                    WorldPosition = GridToWorld.ToWorld(rescued);
                }
                else
                {
                    // Completely trapped — drop resource and go Stuck
                    DropResourceAndReset();
                    TransitionTo(AgentState.Stuck);
                    return;
                }
            }

            if (_waitingForPath) return;

            if (_currentPath != null)
            {
                bool arrived = FollowPath(deltaTime);
                if (arrived)
                {
                    _actionTimer = 0f;
                    _consecutivePathFailures = 0;
                    TransitionTo(AgentState.PlacingBlock);
                }
            }
            else
            {
                _consecutivePathFailures++;

                // Failsafe: after too many failures, drop resource and go idle
                if (_consecutivePathFailures >= MAX_PATH_FAILURES_BEFORE_DROP)
                {
                    DropResourceAndReset();
                    return;
                }

                // Path failed — try a different build site
                if (_claimedSiteIndex >= 0)
                {
                    _towerBuilder.ReleaseBuildSite(_claimedSiteIndex);
                }

                // Claim a new site (different from previous)
                _claimedSiteIndex = _towerBuilder.ClaimBuildSite(AgentId, GridPosition);
                if (_claimedSiteIndex >= 0)
                {
                    BuildSite newSite = _towerBuilder.GetSite(_claimedSiteIndex);
                    RequestPathTo(newSite.StandingCell);
                }
                else
                {
                    // No sites available — drop and go idle
                    DropResourceAndReset();
                }
            }
        }

        /// <summary>
        /// Drop carried resource, release build site, transition to Idle.
        /// </summary>
        private void DropResourceAndReset()
        {
            IsCarrying = false;
            _consecutivePathFailures = 0;
            if (_claimedSiteIndex >= 0)
            {
                _towerBuilder.ReleaseBuildSite(_claimedSiteIndex);
                _claimedSiteIndex = -1;
            }
            TransitionTo(AgentState.Idle);
        }

        // ===== PLACING BLOCK =====

        private void TickPlacingBlock(float deltaTime)
        {
            _actionTimer += deltaTime;
            if (_actionTimer >= _config.PlaceTime)
            {
                if (_claimedSiteIndex >= 0)
                {
                    bool placed = _towerBuilder.PlaceBlock(_claimedSiteIndex);
                    if (placed)
                    {
                        IsCarrying = false;
                        _claimedSiteIndex = -1;

                        // After placing a block, retreat outside tower footprint.
                        // The agent is standing on a cell that will become Blocked
                        // when adjacent blocks are placed — staying here is a death trap.
                        RetreatFromTower();
                        return;
                    }
                }

                // Failed to place — drop resource and retreat
                IsCarrying = false;
                if (_claimedSiteIndex >= 0)
                {
                    _towerBuilder.ReleaseBuildSite(_claimedSiteIndex);
                    _claimedSiteIndex = -1;
                }
                RetreatFromTower();
            }
        }

        /// <summary>
        /// After placing a block, retreat to the nearest walkable cell outside
        /// the tower footprint. Uses Returning state to follow the retreat path.
        /// If already outside, or no retreat cell found, go directly to Idle.
        /// </summary>
        private void RetreatFromTower()
        {
            GridCoord retreatCell = _towerBuilder.FindRetreatCell(GridPosition);
            if (retreatCell != GridCoord.Invalid && retreatCell != GridPosition)
            {
                // Teleport immediately if adjacent (1 cell away), path if farther
                int dist = GridCoord.Manhattan(GridPosition, retreatCell);
                if (dist <= 1)
                {
                    UpdateGridPosition(retreatCell);
                    WorldPosition = GridToWorld.ToWorld(retreatCell);
                    TransitionTo(AgentState.Idle);
                }
                else
                {
                    RequestPathTo(retreatCell);
                    TransitionTo(AgentState.Returning);
                }
            }
            else
            {
                TransitionTo(AgentState.Idle);
            }
        }

        // ===== EXPLORING =====

        private void TickExploring(float deltaTime)
        {
            if (_waitingForPath) return;

            if (_currentPath != null)
            {
                bool arrived = FollowPath(deltaTime);
                if (arrived)
                {
                    // Linger at destination
                    _actionTimer += deltaTime;
                    if (_actionTimer >= _config.ExplorerLingerTime)
                    {
                        TransitionTo(AgentState.Idle);
                    }
                }
            }
            else
            {
                // Path failed — find a new target
                _explorerTarget = FindExplorerTarget();
                if (_explorerTarget != GridCoord.Invalid)
                {
                    RequestPathTo(_explorerTarget);
                }
                else
                {
                    TransitionTo(AgentState.Idle);
                }
            }
        }

        // ===== RETURNING =====

        private void TickReturning(float deltaTime)
        {
            // Rescue first — can get trapped during retreat by concurrent block placement
            if (!_grid.IsWalkable(GridPosition))
            {
                GridCoord rescued = FindNearbyWalkable(GridPosition);
                if (rescued != GridCoord.Invalid)
                {
                    UpdateGridPosition(rescued);
                    WorldPosition = GridToWorld.ToWorld(rescued);
                }
                else
                {
                    TransitionTo(AgentState.Stuck);
                    return;
                }
            }

            if (_waitingForPath) return;

            if (_currentPath != null)
            {
                bool arrived = FollowPath(deltaTime);
                if (arrived)
                {
                    IsCarrying = false;
                    TransitionTo(AgentState.Idle);
                }
            }
            else
            {
                // Retreat path failed — teleport directly if possible
                GridCoord retreatCell = _towerBuilder.FindRetreatCell(GridPosition);
                if (retreatCell != GridCoord.Invalid && retreatCell != GridPosition)
                {
                    UpdateGridPosition(retreatCell);
                    WorldPosition = GridToWorld.ToWorld(retreatCell);
                }
                TransitionTo(AgentState.Idle);
            }
        }

        // ===== STUCK =====

        private void TickStuck(float deltaTime)
        {
            _actionTimer += deltaTime;
            if (_actionTimer >= _config.StuckRetryDelay)
            {
                // Release any claimed resources
                if (_claimedSiteIndex >= 0)
                {
                    _towerBuilder.ReleaseBuildSite(_claimedSiteIndex);
                    _claimedSiteIndex = -1;
                }
                IsCarrying = false;
                TransitionTo(AgentState.Idle);
            }
        }

        // ===== PATH FOLLOWING =====

        /// <summary>
        /// Follow the current path. Returns true when arrived at destination.
        /// </summary>
        private bool FollowPath(float deltaTime)
        {
            if (_currentPath == null || _pathIndex >= _currentPathLength)
                return true;

            GridCoord nextCell = _currentPath[_pathIndex];
            Vector3 targetWorld = GridToWorld.ToWorld(nextCell);
            float adaptedSpeed = _config.MoveSpeed * (_colonyAdaptation != null ? _colonyAdaptation.GetSpeedMultiplier() : 1f);
            float moveDistance = adaptedSpeed * deltaTime;

            // Layer transition: smooth ramp movement
            // Move XZ normally, interpolate Y based on XZ progress from segment start
            bool layerChange = nextCell.Layer != GridPosition.Layer;
            if (layerChange)
            {
                Vector3 startWorld = GridToWorld.ToWorld(GridPosition);
                float startY = startWorld.y;
                float endY = targetWorld.y;

                // Move XZ only (keep current Y, will override)
                Vector3 xzTarget = new Vector3(targetWorld.x, WorldPosition.y, targetWorld.z);
                Vector3 xzPos = Vector3.MoveTowards(WorldPosition, xzTarget, moveDistance);

                // Compute XZ progress: how far along the XZ segment are we?
                float segDx = targetWorld.x - startWorld.x;
                float segDz = targetWorld.z - startWorld.z;
                float totalXZSqr = segDx * segDx + segDz * segDz;

                float t;
                if (totalXZSqr > 0.0001f)
                {
                    float progDx = xzPos.x - startWorld.x;
                    float progDz = xzPos.z - startWorld.z;
                    // Dot product projection to get progress along segment
                    t = (progDx * segDx + progDz * segDz) / totalXZSqr;
                    if (t < 0f) t = 0f;
                    if (t > 1f) t = 1f;
                }
                else
                {
                    // Same XZ position (vertical move only) — just lerp Y over time
                    t = 1f;
                }

                xzPos.y = startY + (endY - startY) * t;
                WorldPosition = xzPos;
            }
            else
            {
                WorldPosition = Vector3.MoveTowards(WorldPosition, targetWorld, moveDistance);
            }

            // Check if we reached the next cell
            float dx = WorldPosition.x - targetWorld.x;
            float dy = WorldPosition.y - targetWorld.y;
            float dz = WorldPosition.z - targetWorld.z;
            float sqrDist = dx * dx + dy * dy + dz * dz;

            if (sqrDist < 0.01f)
            {
                // Update grid position
                UpdateGridPosition(nextCell);
                _pathIndex++;
                _stuckTimer = 0f;

                if (_pathIndex >= _currentPathLength)
                {
                    // Arrived at destination
                    ReturnPath();
                    return true;
                }

                // Check if next cell is still walkable
                if (_pathIndex < _currentPathLength)
                {
                    GridCoord upcoming = _currentPath[_pathIndex];
                    if (!_grid.IsWalkable(upcoming))
                    {
                        // Path blocked — stop and re-request
                        ReturnPath();
                        return false;
                    }
                }
            }

            return false;
        }

        private void UpdateGridPosition(GridCoord newPos)
        {
            // Clear occupied on old cell
            if (_grid.IsValid(GridPosition))
            {
                _grid.ClearCellFlags(GridPosition, CellState.Occupied);
            }

            GridPosition = newPos;

            // Set occupied on new cell
            if (_grid.IsValid(newPos))
            {
                _grid.SetCellFlags(newPos, CellState.Occupied);
            }
        }

        // ===== PATHFINDING =====

        private void RequestPathTo(GridCoord goal)
        {
            if (_waitingForPath) return;

            _pendingRequestId = _pathManager.RequestPath(
                AgentId, GridPosition, goal,
                PathPriority.Normal, _config.PathRequestMaxAge
            );

            if (_pendingRequestId > 0)
            {
                _waitingForPath = true;
            }
        }

        private void OnPathComplete(PathResult result)
        {
            if (result.AgentId != AgentId) return;
            if (result.RequestId != _pendingRequestId) return;

            _waitingForPath = false;

            if (result.Status == PathStatus.Success && result.PathLength > 0)
            {
                _currentPath = result.Path;
                _currentPathLength = result.PathLength;
                _pathIndex = 0;
                _stuckTimer = 0f;
                _actionTimer = 0f;

                // If path is too long, reject it
                if (_currentPathLength > _config.MaxAcceptablePathLength)
                {
                    ReturnPath();
                }
            }
            else
            {
                // Path failed
                _currentPath = null;
                _currentPathLength = 0;
            }
        }

        private void ReturnPath()
        {
            if (_currentPath != null)
            {
                _pathManager.ReturnPathArray(_currentPath);
                _currentPath = null;
                _currentPathLength = 0;
                _pathIndex = 0;
            }
        }

        // ===== RESOURCE TARGETING =====

        /// <summary>
        /// Clear resource targeting (decrement count on currently targeted node).
        /// </summary>
        private void ClearResourceTarget()
        {
            if (_targetResourceNodeIndex >= 0)
            {
                _resourceManager.DecrementTargeting(_targetResourceNodeIndex);
                _targetResourceNodeIndex = -1;
            }
            _targetResource = GridCoord.Invalid;
        }

        /// <summary>
        /// Set a new resource target with load-balanced selection.
        /// </summary>
        private void SetResourceTarget()
        {
            ClearResourceTarget();
            int nodeIdx;
            _targetResource = _resourceManager.FindNearestResource(GridPosition, out nodeIdx);
            if (_targetResource != GridCoord.Invalid && nodeIdx >= 0)
            {
                _targetResourceNodeIndex = nodeIdx;
                _resourceManager.IncrementTargeting(nodeIdx);
            }
        }

        // ===== EXPLORER TARGET =====

        private GridCoord FindExplorerTarget()
        {
            if (_experienceMap == null) return GridCoord.Invalid;

            float bestCost = _config.ExplorerCostThreshold;
            GridCoord bestCoord = GridCoord.Invalid;

            for (int i = 0; i < _config.ExplorerSampleCount; i++)
            {
                int x = DeterministicRNG.NextInt(0, _grid.Width);
                int y = DeterministicRNG.NextInt(0, _grid.Height);
                int layer = DeterministicRNG.NextInt(0, _grid.LayerCount);
                GridCoord candidate = new GridCoord(x, y, layer);

                if (!_grid.IsWalkable(candidate)) continue;

                float cost = _experienceMap.GetCost(candidate);
                if (cost > bestCost)
                {
                    bestCost = cost;
                    bestCoord = candidate;
                }
            }

            return bestCoord;
        }

        // ===== POSITION RESCUE =====

        /// <summary>
        /// Find a walkable cell near the given position (spiral outward, radius 12).
        /// Radius must cover the full tower footprint (16x16 = 8 from center) + buffer.
        /// Used to rescue agents trapped by block placement.
        /// </summary>
        private GridCoord FindNearbyWalkable(GridCoord from)
        {
            // Spiral outward up to radius 12 (covers 16x16 tower footprint + buffer)
            for (int r = 1; r <= 12; r++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (dx > -r && dx < r && dy > -r && dy < r) continue; // Only ring
                        int nx = from.X + dx;
                        int ny = from.Y + dy;
                        if (nx < 0 || nx >= _grid.Width || ny < 0 || ny >= _grid.Height) continue;
                        GridCoord candidate = new GridCoord(nx, ny, from.Layer);
                        if (_grid.IsWalkable(candidate))
                            return candidate;
                    }
                }
            }
            return GridCoord.Invalid;
        }

        // ===== LIFECYCLE =====

        /// <summary>
        /// Deactivate the agent and clean up.
        /// </summary>
        public void Deactivate()
        {
            IsActive = false;

            // Clear resource targeting
            ClearResourceTarget();

            // Clear occupied flag
            if (_grid.IsValid(GridPosition))
            {
                _grid.ClearCellFlags(GridPosition, CellState.Occupied);
            }

            // Release build site
            if (_claimedSiteIndex >= 0)
            {
                _towerBuilder.ReleaseBuildSite(_claimedSiteIndex);
                _claimedSiteIndex = -1;
            }

            // Return path array
            ReturnPath();

            // Unsubscribe
            _pathManager.OnPathComplete -= OnPathComplete;
        }
    }
}
