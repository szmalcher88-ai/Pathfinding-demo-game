// PathfindingManager.cs - Phase 1+2+3: Pathfinding Foundation + Meta-Controller + Agent Integration
// Request queue, job scheduling, stale path detection, budget enforcement
// Phase 3: Agents submit path requests via RequestPath, receive results via OnPathComplete event.
//
// Phase 1 Fixes:
// 1. PathResult.Path is now GridCoord[] managed array (was NativeArray leak)
// 2. Grid snapshot uses Allocator.Persistent (was TempJob — stale after 4 frames)
// 3. Algorithm selection uses IMetaController when provided (was hardcoded A*→BFS)
// 4. Path arrays pooled to avoid per-request allocations
//
// Phase 2 Integration:
// 5. ContextBuilder builds 6D feature vectors for LinUCB
// 6. ExperienceMap records path results for cost learning
// 7. LinUCBController.GetParameters() provides algorithm + tuned hyperparameters
// 8. RewardPipeline receives path results for hierarchical reward

using System;
using System.Diagnostics;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Manages pathfinding requests with priority queue, budget enforcement, and job scheduling.
    /// Processes up to PathBudgetPerFrame requests per frame.
    /// Phase 2: Full integration with LinUCBController, ContextBuilder, ExperienceMap, and RewardPipeline.
    /// </summary>
    public class PathfindingManager : IDisposable
    {
        // ===== CONFIGURATION =====

        private readonly GridConfig _config;
        private readonly SharedGrid _grid;

        // ===== ALGORITHMS =====

        private AStarPathfinder _astar;
        private BFSPathfinder _bfs;

        /// <summary>
        /// Optional meta-controller for algorithm selection (Phase 2).
        /// When null, falls back to hardcoded A* → BFS.
        /// </summary>
        private IMetaController _metaController;

        // ===== PHASE 2: INTEGRATED SYSTEMS =====

        private ContextBuilder _contextBuilder;
        private IExperienceMap _experienceMap;
        private RewardPipeline _rewardPipeline;
        private LinUCBController _linucbController;

        // ===== REQUEST QUEUE =====

        private PathRequest[] _requestQueue;
        private int _queueCount;
        private int _nextRequestId;
        private const int MAX_QUEUE_SIZE = 512;

        // ===== PATH ARRAY POOL =====

        // Pool of managed GridCoord[] arrays to avoid per-request allocation.
        // Pool size = budget per frame * 2 (headroom).
        private GridCoord[][] _pathArrayPool;
        private int _poolCount;
        private int _poolCapacity;
        private const int DEFAULT_PATH_ARRAY_SIZE = 256;

        // ===== JOB STATE =====

        private NativeArray<byte> _gridSnapshot;
        private bool _snapshotValid;
        private bool _disposed;

        // ===== METRICS =====

        private readonly Stopwatch _stopwatch;
        private int _currentFrame;

        /// <summary>
        /// Number of paths computed this frame.
        /// </summary>
        public int PathsThisFrame { get; private set; }

        /// <summary>
        /// Total paths computed since creation.
        /// </summary>
        public int TotalPathsComputed { get; private set; }

        /// <summary>
        /// Total paths that failed.
        /// </summary>
        public int TotalPathsFailed { get; private set; }

        /// <summary>
        /// Pending request count.
        /// </summary>
        public int PendingRequests { get { return _queueCount; } }

        // ===== EVENTS =====

        /// <summary>
        /// Fired when a path result is ready. Parameters: PathResult.
        /// </summary>
        public event Action<PathResult> OnPathComplete;

        // ===== METRICS COLLECTOR =====

        private MetricsCollector _metricsCollector;

        /// <summary>
        /// Set the metrics collector so path results are recorded for stats/HUD.
        /// </summary>
        public void SetMetricsCollector(MetricsCollector collector)
        {
            _metricsCollector = collector;
        }

        // ===== DEBUG =====


        // ===== PATH LENGTH ROLLING TRACKER (for MetaArchitect) =====

        private float[] _pathLengthRing;
        private int _pathLengthWriteIndex;
        private int _pathLengthCount;
        private const int PATH_LENGTH_RING_SIZE = 100;

        // ===== CACHED ARRAYS (zero allocation in hot path) =====

        /// <summary>
        /// Cached 6-element feature array for ContextBuilder (Phase 2 upgraded from 5D).
        /// </summary>
        private readonly float[] _cachedFeatures = new float[LinUCBArm.D];

        // ===== CONSTRUCTOR =====

        /// <summary>
        /// Create a PathfindingManager for the given grid and config.
        /// </summary>
        public PathfindingManager(SharedGrid grid, GridConfig config)
        {
            _grid = grid;
            _config = config;

            _astar = new AStarPathfinder(config.MaxNodesPerPath);
            _bfs = new BFSPathfinder(config.MaxNodesPerPath);

            _requestQueue = new PathRequest[MAX_QUEUE_SIZE];
            _queueCount = 0;
            _nextRequestId = 1;

            _stopwatch = new Stopwatch();

            // Pre-allocate path array pool
            _poolCapacity = config.PathBudgetPerFrame * 2;
            _pathArrayPool = new GridCoord[_poolCapacity][];
            _poolCount = 0;

            // Path length rolling tracker for MetaArchitect
            _pathLengthRing = new float[PATH_LENGTH_RING_SIZE];
            _pathLengthWriteIndex = 0;
            _pathLengthCount = 0;

            // Listen to grid changes to invalidate snapshot
            _grid.OnGridChanged += OnGridChanged;
        }

        // ===== META-CONTROLLER =====

        /// <summary>
        /// Set the meta-controller for adaptive algorithm selection.
        /// Pass null to revert to hardcoded A* → BFS fallback.
        /// </summary>
        public void SetMetaController(IMetaController controller)
        {
            _metaController = controller;

            // If it's a LinUCBController, store the typed reference too
            _linucbController = controller as LinUCBController;
        }

        /// <summary>
        /// Get the currently assigned meta-controller (null if none).
        /// </summary>
        public IMetaController MetaController { get { return _metaController; } }

        // ===== PHASE 2: SYSTEM INTEGRATION =====

        /// <summary>
        /// Set the context builder for 6D feature extraction.
        /// </summary>
        public void SetContextBuilder(ContextBuilder contextBuilder)
        {
            _contextBuilder = contextBuilder;
        }

        /// <summary>
        /// Set the experience map for cost learning and recording.
        /// </summary>
        public void SetExperienceMap(IExperienceMap experienceMap)
        {
            _experienceMap = experienceMap;
        }

        /// <summary>
        /// Set the reward pipeline for hierarchical reward processing.
        /// </summary>
        public void SetRewardPipeline(RewardPipeline rewardPipeline)
        {
            _rewardPipeline = rewardPipeline;
        }

        /// <summary>
        /// Get the context builder reference.
        /// </summary>
        public ContextBuilder ContextBuilder { get { return _contextBuilder; } }

        /// <summary>
        /// Get the experience map reference.
        /// </summary>
        public IExperienceMap ExperienceMap { get { return _experienceMap; } }

        /// <summary>
        /// Get the reward pipeline reference.
        /// </summary>
        public RewardPipeline RewardPipeline { get { return _rewardPipeline; } }

        // ===== META-ARCHITECT QUERIES =====

        /// <summary>
        /// Get the ratio of failed paths to total processed paths. Range [0, 1].
        /// Returns 0 if no paths have been processed.
        /// </summary>
        public float GetFailedPathRatio()
        {
            int total = TotalPathsComputed + TotalPathsFailed;
            if (total == 0) return 0f;
            return (float)TotalPathsFailed / total;
        }

        /// <summary>
        /// Get the average path length (in cells) from the last 100 successful paths.
        /// Returns 0 if no paths recorded.
        /// </summary>
        public float GetAvgPathLength()
        {
            if (_pathLengthCount == 0) return 0f;
            float sum = 0f;
            for (int i = 0; i < _pathLengthCount; i++)
            {
                sum += _pathLengthRing[i];
            }
            return sum / _pathLengthCount;
        }

        // ===== REQUEST SUBMISSION =====

        /// <summary>
        /// Submit a path request. Returns the request ID, or -1 if queue is full.
        /// </summary>
        public int RequestPath(int agentId, GridCoord start, GridCoord goal,
            PathPriority priority = PathPriority.Normal, int maxAgeFrames = 10)
        {
            if (_queueCount >= MAX_QUEUE_SIZE)
                return -1;

            int requestId = _nextRequestId++;

            PathRequest request = new PathRequest
            {
                RequestId = requestId,
                AgentId = agentId,
                Start = start,
                Goal = goal,
                Priority = priority,
                SubmitFrame = _currentFrame,
                MaxAgeFrames = maxAgeFrames
            };

            // Insert sorted by priority (high priority first)
            int insertIdx = _queueCount;
            for (int i = 0; i < _queueCount; i++)
            {
                if (request.Priority > _requestQueue[i].Priority)
                {
                    insertIdx = i;
                    break;
                }
            }

            // Shift elements to make room
            for (int i = _queueCount; i > insertIdx; i--)
            {
                _requestQueue[i] = _requestQueue[i - 1];
            }

            _requestQueue[insertIdx] = request;
            _queueCount++;

            return requestId;
        }

        // ===== FRAME PROCESSING =====

        /// <summary>
        /// Process queued path requests up to the budget. Call once per frame.
        /// </summary>
        public void ProcessRequests(int frameNumber)
        {
            _currentFrame = frameNumber;
            PathsThisFrame = 0;

            // Remove stale requests
            PurgeStaleRequests();

            int budget = _config.PathBudgetPerFrame;
            PathfindingConfig pfConfig = PathfindingConfig.FromGridConfig(_config);

            // Allocate a shared path buffer for this frame (Temp — freed at end of frame)
            var pathBuffer = new NativeList<GridCoord>(DEFAULT_PATH_ARRAY_SIZE, Allocator.Temp);

            int processed = 0;

            while (processed < budget && _queueCount > 0)
            {
                // Take from front (highest priority)
                PathRequest request = _requestQueue[0];

                // Shift queue forward
                _queueCount--;
                for (int i = 0; i < _queueCount; i++)
                {
                    _requestQueue[i] = _requestQueue[i + 1];
                }

                // Check for staleness again
                if (request.IsStale(_currentFrame))
                {
                    EmitResult(request, PathStatus.Stale, null, 0, 0, 0f, "Stale");
                    continue;
                }

                ProcessSingleRequest(request, ref pathBuffer, pfConfig);
                processed++;
            }

            pathBuffer.Dispose();
        }

        private void ProcessSingleRequest(PathRequest request, ref NativeList<GridCoord> pathBuffer,
            PathfindingConfig config)
        {
            pathBuffer.Clear();

            // Validate start/goal
            if (!_grid.IsWalkable(request.Start))
            {
                EmitResult(request, PathStatus.StartBlocked, null, 0, 0, 0f, "N/A");
                TotalPathsFailed++;

                // Phase 2: Record failure in experience map
                if (_experienceMap != null)
                    _experienceMap.UpdateFromBlocked(request.Start);

                return;
            }
            if (!_grid.IsWalkable(request.Goal))
            {
                EmitResult(request, PathStatus.GoalBlocked, null, 0, 0, 0f, "N/A");
                TotalPathsFailed++;

                // Phase 2: Record failure in experience map
                if (_experienceMap != null)
                    _experienceMap.UpdateFromBlocked(request.Goal);

                return;
            }

            bool found;
            float timeMs;
            int nodesExpanded;
            string algoName;

            if (_metaController != null)
            {
                // ===== META-CONTROLLER PATH: delegate algorithm selection =====
                ProcessWithMetaController(request, ref pathBuffer, config,
                    out found, out timeMs, out nodesExpanded, out algoName);
            }
            else
            {
                // ===== FALLBACK PATH: A* with BFS fallback =====
                ProcessWithFallback(request, ref pathBuffer, config,
                    out found, out timeMs, out nodesExpanded, out algoName);
            }

            if (found)
            {
                // Copy path from NativeList into pooled managed array
                int pathLen = pathBuffer.Length;
                GridCoord[] pathArray = RentPathArray(pathLen);
                for (int i = 0; i < pathLen; i++)
                {
                    pathArray[i] = pathBuffer[i];
                }

                EmitResult(request, PathStatus.Success, pathArray, pathLen,
                    nodesExpanded, timeMs, algoName);
                TotalPathsComputed++;
                PathsThisFrame++;

                // Track path length in rolling buffer (for MetaArchitect)
                _pathLengthRing[_pathLengthWriteIndex] = pathLen;
                _pathLengthWriteIndex = (_pathLengthWriteIndex + 1) % PATH_LENGTH_RING_SIZE;
                if (_pathLengthCount < PATH_LENGTH_RING_SIZE) _pathLengthCount++;

                // Phase 2: Record success in experience map
                RecordSuccessInExperienceMap(ref pathBuffer, pathLen, timeMs);

                // Phase 2: Feed to reward pipeline
                if (_rewardPipeline != null)
                {
                    PathResult successResult;
                    successResult.RequestId = request.RequestId;
                    successResult.AgentId = request.AgentId;
                    successResult.Status = PathStatus.Success;
                    successResult.Path = pathArray;
                    successResult.PathLength = pathLen;
                    successResult.NodesExpanded = nodesExpanded;
                    successResult.TimeMs = timeMs;
                    successResult.AlgorithmName = algoName;
                    _rewardPipeline.RegisterPathResult(successResult);
                }
            }
            else
            {
                PathStatus status = nodesExpanded >= config.MaxNodes
                    ? PathStatus.NodeLimitReached
                    : PathStatus.NoPathFound;

                EmitResult(request, status, null, 0, nodesExpanded, timeMs, algoName);
                TotalPathsFailed++;

                // Phase 2: Record failure in experience map
                if (_experienceMap != null)
                    _experienceMap.UpdateFromFailure(request.Start, request.Goal);

                // Phase 2: Feed failure to reward pipeline
                if (_rewardPipeline != null)
                {
                    PathResult failResult;
                    failResult.RequestId = request.RequestId;
                    failResult.AgentId = request.AgentId;
                    failResult.Status = status;
                    failResult.Path = null;
                    failResult.PathLength = 0;
                    failResult.NodesExpanded = nodesExpanded;
                    failResult.TimeMs = timeMs;
                    failResult.AlgorithmName = algoName;
                    _rewardPipeline.RegisterPathResult(failResult);
                }
            }
        }

        // ===== ALGORITHM SELECTION =====

        private void ProcessWithMetaController(PathRequest request, ref NativeList<GridCoord> pathBuffer,
            PathfindingConfig config, out bool found, out float timeMs,
            out int nodesExpanded, out string algoName)
        {
            // Phase 2: Use ContextBuilder for full 6D feature extraction
            float[] features = _cachedFeatures;

            if (_contextBuilder != null)
            {
                _contextBuilder.BuildContext(request.Start, request.Goal, features);
            }
            else
            {
                // Legacy 5D fallback (Phase 1 compatibility)
                float obstacleDensity = _grid.GetLocalObstacleDensity(request.Start, 5);
                int manhattan = GridCoord.Manhattan(request.Start, request.Goal);
                float maxDist = _grid.Width + _grid.Height;
                float normalizedDistance = maxDist > 0 ? (float)manhattan / maxDist : 0f;
                float openSpaceRatio = 1f - obstacleDensity;
                float verticalDistance = (float)GridCoord.LayerDistance(request.Start, request.Goal)
                                        / (_grid.LayerCount > 1 ? _grid.LayerCount - 1 : 1);
                float experienceCost = 0.5f;

                features[0] = obstacleDensity;
                features[1] = normalizedDistance;
                features[2] = openSpaceRatio;
                features[3] = verticalDistance;
                features[4] = experienceCost;
                if (features.Length > 5) features[5] = 0f;
            }

            // Phase 2: Use LinUCBController.GetParameters() for full parameter modulation
            PathfindingConfig modifiedConfig = config;
            PathfindingAlgorithm selected;

            if (_linucbController != null)
            {
                PathfindingParameters parameters = _linucbController.GetParameters(features);
                selected = parameters.Algorithm;

                // Apply sigmoid-mapped parameters to config
                modifiedConfig.HeuristicWeight = parameters.HeuristicWeight;
                modifiedConfig.MaxNodes = parameters.MaxSearchDepth;
            }
            else
            {
                selected = _metaController.Select(features);
            }

            IPathfinder primary;
            IPathfinder fallback;

            if (selected == PathfindingAlgorithm.BFS)
            {
                primary = _bfs;
                fallback = _astar;
            }
            else
            {
                primary = _astar;
                fallback = _bfs;
            }

            // Run primary with modulated config
            _stopwatch.Restart();
            found = primary.FindPath(request.Start, request.Goal, _grid, ref pathBuffer, modifiedConfig);
            _stopwatch.Stop();
            timeMs = (float)_stopwatch.Elapsed.TotalMilliseconds;
            nodesExpanded = primary.LastNodesExpanded;
            algoName = primary.Name;

            // Fallback if primary fails
            if (!found)
            {
                pathBuffer.Clear();
                _stopwatch.Restart();
                found = fallback.FindPath(request.Start, request.Goal, _grid, ref pathBuffer, config);
                _stopwatch.Stop();
                timeMs += (float)_stopwatch.Elapsed.TotalMilliseconds;
                nodesExpanded += fallback.LastNodesExpanded;
                algoName = fallback.Name;
            }

            // Feed reward to meta-controller (negative time = reward)
            // Note: LinUCBController gets reward via RewardPipeline.UpdateReward()
            // but we still call Update() for the IMetaController interface compatibility
            _metaController.Update(selected, features, -timeMs);
        }

        private void ProcessWithFallback(PathRequest request, ref NativeList<GridCoord> pathBuffer,
            PathfindingConfig config, out bool found, out float timeMs,
            out int nodesExpanded, out string algoName)
        {
            // A* first
            _stopwatch.Restart();
            found = _astar.FindPath(request.Start, request.Goal, _grid, ref pathBuffer, config);
            _stopwatch.Stop();
            timeMs = (float)_stopwatch.Elapsed.TotalMilliseconds;
            nodesExpanded = _astar.LastNodesExpanded;
            algoName = _astar.Name;

            // BFS fallback if A* fails
            if (!found)
            {
                pathBuffer.Clear();
                _stopwatch.Restart();
                found = _bfs.FindPath(request.Start, request.Goal, _grid, ref pathBuffer, config);
                _stopwatch.Stop();
                timeMs += (float)_stopwatch.Elapsed.TotalMilliseconds;
                nodesExpanded += _bfs.LastNodesExpanded;
                algoName = _bfs.Name;
            }
        }

        // ===== PHASE 2: EXPERIENCE MAP RECORDING =====

        private void RecordSuccessInExperienceMap(ref NativeList<GridCoord> pathBuffer, int pathLen, float timeMs)
        {
            if (_experienceMap == null || pathLen <= 0) return;

            // Convert NativeList to NativeArray for the interface
            var pathArray = new NativeArray<GridCoord>(pathLen, Allocator.Temp);
            for (int i = 0; i < pathLen; i++)
            {
                pathArray[i] = pathBuffer[i];
            }

            // Expected time based on path length (rough estimate: 0.01ms per cell)
            float expectedTimeMs = pathLen * 0.01f;

            _experienceMap.UpdateFromSuccess(pathArray, pathLen, timeMs, expectedTimeMs);
            pathArray.Dispose();
        }

        // ===== PATH ARRAY POOL =====

        /// <summary>
        /// Get a managed GridCoord[] from the pool, or allocate if pool is empty.
        /// Array may be larger than requested size.
        /// </summary>
        private GridCoord[] RentPathArray(int minSize)
        {
            // Try to find a suitable array in the pool
            for (int i = _poolCount - 1; i >= 0; i--)
            {
                if (_pathArrayPool[i].Length >= minSize)
                {
                    GridCoord[] arr = _pathArrayPool[i];
                    _poolCount--;
                    _pathArrayPool[i] = _pathArrayPool[_poolCount];
                    _pathArrayPool[_poolCount] = null;
                    return arr;
                }
            }

            // Allocate new — round up to DEFAULT_PATH_ARRAY_SIZE
            int size = minSize > DEFAULT_PATH_ARRAY_SIZE ? minSize : DEFAULT_PATH_ARRAY_SIZE;
            return new GridCoord[size];
        }

        /// <summary>
        /// Return a managed GridCoord[] to the pool for reuse.
        /// </summary>
        public void ReturnPathArray(GridCoord[] array)
        {
            if (array == null) return;
            if (_poolCount < _poolCapacity)
            {
                _pathArrayPool[_poolCount] = array;
                _poolCount++;
            }
            // If pool is full, array is abandoned to GC (rare)
        }

        // ===== RESULTS =====

        private void EmitResult(PathRequest request, PathStatus status, GridCoord[] path,
            int pathLength, int nodesExpanded, float timeMs, string algoName)
        {
            PathResult result = new PathResult
            {
                RequestId = request.RequestId,
                AgentId = request.AgentId,
                Status = status,
                Path = path,
                PathLength = pathLength,
                NodesExpanded = nodesExpanded,
                TimeMs = timeMs,
                AlgorithmName = algoName
            };

            // Feed metrics collector for HUD stats
            if (_metricsCollector != null)
            {
                _metricsCollector.RecordPath(result);
            }

            OnPathComplete?.Invoke(result);
        }

        // ===== STALENESS =====

        private void PurgeStaleRequests()
        {
            int writeIdx = 0;
            for (int readIdx = 0; readIdx < _queueCount; readIdx++)
            {
                if (_requestQueue[readIdx].IsStale(_currentFrame))
                {
                    // CRITICAL: Emit Stale result so agents clear _waitingForPath.
                    // Previously these were silently dropped, leaving agents permanently stuck.
                    EmitResult(_requestQueue[readIdx], PathStatus.Stale, null, 0, 0, 0f, "Stale");
                }
                else
                {
                    if (writeIdx != readIdx)
                    {
                        _requestQueue[writeIdx] = _requestQueue[readIdx];
                    }
                    writeIdx++;
                }
            }
            _queueCount = writeIdx;
        }

        // ===== GRID CHANGE HANDLER =====

        private void OnGridChanged(GridCoord coord, CellState oldState, CellState newState)
        {
            _snapshotValid = false;

            // Phase 2: Notify experience map of blocked cells
            if (_experienceMap != null && (newState & CellState.Blocked) != 0)
            {
                _experienceMap.UpdateFromBlocked(coord);
            }
        }

        // ===== JOB-BASED PROCESSING =====

        /// <summary>
        /// Schedule a batch of A* jobs for parallel processing. Returns the combined job handle.
        /// Caller must complete the handle and read results from the output arrays.
        /// Grid snapshot uses Allocator.Persistent and is cached until grid changes.
        /// </summary>
        public JobHandle ScheduleJobs(NativeArray<PathRequest> requests, int requestCount,
            NativeArray<int> outPathX, NativeArray<int> outPathY, NativeArray<int> outPathLayer,
            NativeArray<int> outPathLengths, NativeArray<int> outNodesExpanded,
            int maxPathLength)
        {
            // Create or refresh grid snapshot (Persistent — lives until grid changes)
            if (!_snapshotValid || !_gridSnapshot.IsCreated)
            {
                if (_gridSnapshot.IsCreated)
                    _gridSnapshot.Dispose();
                _gridSnapshot = _grid.CreateSnapshot(Allocator.Persistent);
                _snapshotValid = true;
            }

            PathfindingConfig pfConfig = PathfindingConfig.FromGridConfig(_config);
            JobHandle combined = default;

            for (int i = 0; i < requestCount; i++)
            {
                PathRequest req = requests[i];

                var job = new AStarJob
                {
                    GridData = _gridSnapshot,
                    GridWidth = _grid.Width,
                    GridHeight = _grid.Height,
                    GridLayers = _grid.LayerCount,
                    CellsPerLayer = _grid.Width * _grid.Height,

                    StartX = req.Start.X,
                    StartY = req.Start.Y,
                    StartLayer = req.Start.Layer,
                    GoalX = req.Goal.X,
                    GoalY = req.Goal.Y,
                    GoalLayer = req.Goal.Layer,

                    MaxNodes = pfConfig.MaxNodes,
                    HeuristicWeight = pfConfig.HeuristicWeight,
                    LayerTransitionPenalty = pfConfig.LayerTransitionPenalty,

                    PathX = outPathX.GetSubArray(i * maxPathLength, maxPathLength),
                    PathY = outPathY.GetSubArray(i * maxPathLength, maxPathLength),
                    PathLayer = outPathLayer.GetSubArray(i * maxPathLength, maxPathLength),
                    PathLength = outPathLengths.GetSubArray(i, 1),
                    NodesExpanded = outNodesExpanded.GetSubArray(i, 1)
                };

                combined = job.Schedule(combined);
            }

            return combined;
        }

        // ===== LIFECYCLE =====

        /// <summary>
        /// Dispose all native containers and unsubscribe from events.
        /// </summary>
        public void Dispose()
        {
            if (_disposed) return;

            _grid.OnGridChanged -= OnGridChanged;

            _astar.Dispose();
            _bfs.Dispose();

            if (_gridSnapshot.IsCreated)
                _gridSnapshot.Dispose();

            _disposed = true;
        }
    }
}
