// PathfindingDemo.cs - v10 OPTIMIZED
// Complete with all optimizations: Spatial Hash, Object Pooling, Experience Integration

using UnityEngine;
using UnityEngine.SceneManagement;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;

/// <summary>
/// Adaptive pathfinding demo with machine learning-based algorithm selection.
/// v10: Full optimization - Spatial Hashing, Object Pooling, Experience Integration
/// </summary>
public class PathfindingDemo : MonoBehaviour
{
    [Header("=== GRID SETTINGS ===")]
    [Tooltip("Grid width in cells")]
    public int width = 30;
    [Tooltip("Grid height in cells")]
    public int height = 30;
    [Range(0f, 0.5f)]
    [Tooltip("Probability of obstacle generation")]
    public float obstacleChance = 0.25f;

    [Header("=== SELECTOR SETTINGS ===")]
    [Tooltip("Algorithm selection mode")]
    public SelectorMode selectorMode = SelectorMode.RuleBased;

    public enum SelectorMode { Manual, RuleBased, LinUCB }

    [Header("=== MOVEMENT SETTINGS ===")]
    [Tooltip("Agent movement speed")]
    public float moveSpeed = 8f;
    [Tooltip("Agent radius for collision detection")]
    public float agentRadius = 0.5f;

    [Header("=== LOCAL AVOIDANCE ===")]
    [Tooltip("Enable RVO-based local avoidance")]
    public bool enableLocalAvoidance = true;
    [Tooltip("How far to look for other agents")]
    public float avoidanceRadius = 3f;
    [Tooltip("Avoidance force multiplier")]
    [Range(0.5f, 3f)]
    public float avoidanceStrength = 1.5f;

    [Header("=== PATH SMOOTHING ===")]
    [Tooltip("Enable path smoothing")]
    public bool enablePathSmoothing = true;
    [Tooltip("Smoothing iterations")]
    [Range(1, 5)]
    public int smoothingIterations = 2;

    [Header("=== EXPERIENCE MAP (FAZA 2) ===")]
    [Tooltip("Enable experience-based learning")]
    public bool enableExperienceMap = true;
    [Tooltip("Show experience map overlay")]
    public bool showExperienceOverlay = false;
    [Tooltip("Use experience costs in pathfinding")]
    public bool useExperienceCosts = true;

    [Header("=== REPLANNING (FAZA 2) ===")]
    [Tooltip("Enable automatic replanning")]
    public bool enableReplanning = true;
    [Tooltip("Replanning strategy mode")]
    public ReplanningStrategy.Mode replanningMode = ReplanningStrategy.Mode.Hybrid;

    [Header("=== HPA* SETTINGS (FAZA 3) ===")]
    [Tooltip("Enable Hierarchical Pathfinding")]
    public bool enableHPAStar = true;
    [Tooltip("Cluster size for HPA*")]
    [Range(5, 20)]
    public int hpaClusterSize = 10;
    [Tooltip("Minimum normalized distance to use HPA*")]
    [Range(0.1f, 0.5f)]
    public float hpaDistanceThreshold = 0.3f;
    [Tooltip("Show cluster visualization")]
    public bool showClusters = false;

    [Header("=== BENCHMARK ===")]
    [Tooltip("Number of paths to test")]
    public int benchmarkPathCount = 500;

    [Header("=== DEBUG ===")]
    public bool showGrid = true;
    public bool showFeatures = true;
    public bool showUI = true;
    public bool showBenchmarkUI = true;
    public bool showAvoidanceDebug = false;
    public bool showPerformanceStats = true;

    [Header("=== COLORS ===")]
    public Color astarColor = Color.green;
    public Color bfsColor = Color.blue;
    public Color jpsColor = Color.yellow;
    public Color hpaColor = Color.magenta;
    public Color smoothedPathColor = Color.cyan;

    // ===== PATHFINDER REGISTRY =====
    private Dictionary<PathfindingAlgorithm, IPathfinder> pathfinders;
    private PathfindingGrid pathfindingGrid;

    // ===== LOCAL AVOIDANCE =====
    private LocalAvoidanceSystem localAvoidance;
    private static List<PathfindingDemo> allAgents = new List<PathfindingDemo>();

    // ===== v10: SPATIAL HASHING =====
    private static SpatialHashGrid spatialHash;
    private Vector3 lastSpatialUpdatePos;
    private const float SpatialUpdateThreshold = 0.5f;

    // ===== PATH SMOOTHING =====
    private PathSmoother pathSmoother;

    // ===== EXPERIENCE MAP (FAZA 2) =====
    private static ExperienceMap sharedExperienceMap;

    // ===== REPLANNING (FAZA 2) =====
    private ReplanningStrategy replanningStrategy;
    private Vector3 lastPosition;
    private float pathStartTime;
    private float expectedPathTime;
    private Vector3 currentGoalPosition;

    // ===== HPA* (FAZA 3) =====
    private static HPAGraph sharedHPAGraph;
    private static HPAStarPathfinder hpaPathfinder;
    private static bool hpaInitialized = false;

    // ===== SHARED STATE =====
    private static bool[,] sharedGrid;
    private static bool gridInitialized = false;
    private static AlgorithmSelector sharedSelector;

    // ===== INSTANCE STATE =====
    private List<Vector3> currentPath;
    private List<Vector3> originalPath;
    private PathfindingAlgorithm lastAlgorithm;
    private long lastExecutionTimeMicros = 0;
    private static int totalPathsCalculated = 0;
    private bool isPrimaryAgent = false;

    // ===== v10: CACHED FEATURES (avoid allocation) =====
    private float[] featuresCache = new float[4];
    private float[] lastFeatures;

    // ===== MOVEMENT STATE =====
    private Vector3 currentVelocity;
    private Vector3 desiredVelocity;

    // ===== PER-ALGORITHM STATISTICS =====
    private static float sumTimeAStar = 0f;
    private static int countAStar = 0;
    private static float sumTimeBFS = 0f;
    private static int countBFS = 0;
    private static float sumTimeJPS = 0f;
    private static int countJPS = 0;
    private static float sumTimeHPA = 0f;
    private static int countHPA = 0;
    private static int jpsFallbackCount = 0;

    // ===== SMOOTHING STATISTICS =====
    private static int totalPointsBeforeSmoothing = 0;
    private static int totalPointsAfterSmoothing = 0;

    // ===== v10: PERFORMANCE TRACKING =====
    private static float frameTimeAccumulator = 0f;
    private static int frameCount = 0;
    private static float averageFrameTime = 0f;
    private static int gcCollectionCount = 0;
    private static int lastGCCount = 0;

    // ===== BENCHMARK STATE =====
    public static bool IsBenchmarkRunning { get; private set; }
    private static string benchmarkStatus = "";
    private static BenchmarkResult lastBenchmarkResult;

    // ===== GUI CACHING =====
    private string cachedStatsText = "";
    private float lastStatsUpdateTime = 0f;

    private struct BenchmarkResult
    {
        public float obstacleChance;
        public int pathCount;
        public float avgTimeAStar;
        public float avgTimeBFS;
        public float avgTimeJPS;
        public float avgTimeHPA;
        public string winner;
        public string timestamp;
    }

    // ===== PUBLIC PROPERTIES =====
    public Vector3 CurrentVelocity => currentVelocity;
    public Vector3 Position => transform.position;
    public float AgentRadius => agentRadius;
    public bool HasPath => currentPath != null && currentPath.Count > 0;
    public static ExperienceMap SharedExperienceMap => sharedExperienceMap;
    public static HPAGraph SharedHPAGraph => sharedHPAGraph;
    public static SpatialHashGrid SharedSpatialHash => spatialHash;

    // ===== UNITY LIFECYCLE =====

    void Awake()
    {
        allAgents.Add(this);

        if (!gridInitialized)
        {
            isPrimaryAgent = true;
            sharedSelector = new AlgorithmSelector();
            GenerateGrid();
            gridInitialized = true;

            // Initialize Experience Map
            sharedExperienceMap = new ExperienceMap(width, height);

            // v10: Initialize Spatial Hash Grid
            spatialHash = new SpatialHashGrid(avoidanceRadius);

            SceneManager.sceneUnloaded += OnSceneUnloaded;

            UnityEngine.Debug.Log("=== AdaptivePath v10 (OPTIMIZED) ===");
            UnityEngine.Debug.Log("OPTIMIZATIONS:");
            UnityEngine.Debug.Log("  - Spatial Hash Grid (O(1) neighbor queries)");
            UnityEngine.Debug.Log("  - Object Pooling (zero GC allocations)");
            UnityEngine.Debug.Log("  - Experience Map integration with pathfinding");
            UnityEngine.Debug.Log("  - HPA* cache utilization");
            UnityEngine.Debug.Log("  - Lazy decay (no per-frame iteration)");
            UnityEngine.Debug.Log("Controls:");
            UnityEngine.Debug.Log("  LMB: Find path | R: New map | 1/2/3: Mode");
            UnityEngine.Debug.Log("  H: Cluster view | E: Experience | I: Introspection");
            UnityEngine.Debug.Log("  4: Select HPA* | F: Performance stats");
        }

        InitializePathfinders();
        InitializeLocalAvoidance();
        InitializePathSmoother();
        InitializeReplanning();

        // v10: Register in spatial hash
        if (spatialHash != null)
        {
            spatialHash.AddAgent(this);
            lastSpatialUpdatePos = transform.position;
        }

        // Initialize HPA*
        if (enableHPAStar && isPrimaryAgent)
        {
            InitializeHPAStar();
        }
    }

    void InitializePathfinders()
    {
        pathfindingGrid = new PathfindingGrid(() => sharedGrid, width, height);

        // v10: Integrate Experience Map with grid
        if (enableExperienceMap && sharedExperienceMap != null)
        {
            pathfindingGrid.SetExperienceMap(sharedExperienceMap);
            pathfindingGrid.SetUseExperienceCosts(useExperienceCosts);
        }

        pathfinders = new Dictionary<PathfindingAlgorithm, IPathfinder>
        {
            { PathfindingAlgorithm.AStar, new AStarPathfinder() },
            { PathfindingAlgorithm.BFS, new BFSPathfinder() },
            { PathfindingAlgorithm.JPS, new JPSPathfinder() }
        };
    }

    void InitializeLocalAvoidance()
    {
        localAvoidance = new LocalAvoidanceSystem(
            avoidanceRadius,
            avoidanceStrength,
            agentRadius
        );
    }

    void InitializePathSmoother()
    {
        pathSmoother = new PathSmoother(pathfindingGrid, smoothingIterations);
    }

    void InitializeReplanning()
    {
        replanningStrategy = new ReplanningStrategy();
        replanningStrategy.CurrentMode = replanningMode;
        replanningStrategy.OnReplanRequested += OnReplanRequested;
        lastPosition = transform.position;
    }

    void InitializeHPAStar()
    {
        if (hpaInitialized) return;

        var stopwatch = Stopwatch.StartNew();

        sharedHPAGraph = new HPAGraph(hpaClusterSize);
        sharedHPAGraph.Build(pathfindingGrid, pathfinders[PathfindingAlgorithm.AStar]);

        hpaPathfinder = new HPAStarPathfinder(sharedHPAGraph, pathfinders[PathfindingAlgorithm.AStar]);
        pathfinders[PathfindingAlgorithm.HPAStar] = hpaPathfinder;

        sharedSelector.HPAStarAvailable = true;
        sharedSelector.HPAStarDistanceThreshold = hpaDistanceThreshold;

        hpaInitialized = true;

        stopwatch.Stop();
        UnityEngine.Debug.Log($"[HPA*] Initialized in {stopwatch.ElapsedMilliseconds}ms: " +
                              $"{sharedHPAGraph.TotalClusters} clusters, " +
                              $"{sharedHPAGraph.TotalEntrances} entrances, " +
                              $"{sharedHPAGraph.TotalAbstractNodes} abstract nodes");
    }

    void OnReplanRequested(ReplanningStrategy.ReplanReason reason)
    {
        if (currentPath != null && currentPath.Count > 0)
        {
            UnityEngine.Debug.Log($"[Replan] Reason: {reason}");
            FindPath(transform.position, currentGoalPosition);
        }
    }

    void Update()
    {
        // v10: Track performance
        if (isPrimaryAgent)
        {
            TrackPerformance();
            HandleInput();

            // Update experience map settings
            if (pathfindingGrid != null)
            {
                pathfindingGrid.SetUseExperienceCosts(useExperienceCosts && enableExperienceMap);
            }
        }

        // v10: Update spatial hash when agent moves significantly
        UpdateSpatialHash();

        MoveAlongPath();

        // Check replanning
        if (enableReplanning && replanningStrategy != null && pathfindingGrid != null && HasPath)
        {
            replanningStrategy.ShouldReplan(
                transform.position,
                pathfindingGrid,
                enableExperienceMap ? sharedExperienceMap : null
            );

            replanningStrategy.CheckIfStuck(transform.position, lastPosition, Time.deltaTime);
        }

        lastPosition = transform.position;
    }

    void TrackPerformance()
    {
        frameTimeAccumulator += Time.unscaledDeltaTime;
        frameCount++;

        if (frameCount >= 30)
        {
            averageFrameTime = frameTimeAccumulator / frameCount;
            frameTimeAccumulator = 0f;
            frameCount = 0;

            // Track GC
            int currentGC = System.GC.CollectionCount(0);
            gcCollectionCount = currentGC - lastGCCount;
            lastGCCount = currentGC;
        }
    }

    void UpdateSpatialHash()
    {
        if (spatialHash == null) return;

        float distMoved = Vector3.Distance(transform.position, lastSpatialUpdatePos);
        if (distMoved > SpatialUpdateThreshold)
        {
            spatialHash.UpdateAgent(this);
            lastSpatialUpdatePos = transform.position;
        }
    }

    void HandleInput()
    {
        if (IsBenchmarkRunning) return;

        sharedSelector.CurrentMode = (AlgorithmSelector.Mode)selectorMode;

        if (Input.GetKeyDown(KeyCode.R))
        {
            GenerateGrid();

            if (sharedExperienceMap != null)
            {
                sharedExperienceMap.Resize(width, height);
            }

            if (enableHPAStar && sharedHPAGraph != null)
            {
                RebuildHPAGraph();
            }

            // v10: Update grid reference in pathfinding grid
            if (pathfindingGrid != null)
            {
                pathfindingGrid.SetExperienceMap(sharedExperienceMap);
            }

            ResetAllStatistics();
            UnityEngine.Debug.Log($"Map regenerated! obstacleChance = {obstacleChance}");
        }

        if (Input.GetKeyDown(KeyCode.Alpha1))
        {
            selectorMode = SelectorMode.Manual;
            UnityEngine.Debug.Log("Mode: MANUAL");
        }

        if (Input.GetKeyDown(KeyCode.Alpha2))
        {
            selectorMode = SelectorMode.RuleBased;
            UnityEngine.Debug.Log("Mode: RULE-BASED");
        }

        if (Input.GetKeyDown(KeyCode.Alpha3))
        {
            selectorMode = SelectorMode.LinUCB;
            UnityEngine.Debug.Log("Mode: LINUCB");
        }

        if (Input.GetKeyDown(KeyCode.Alpha4) && selectorMode == SelectorMode.Manual)
        {
            if (enableHPAStar && hpaInitialized)
            {
                sharedSelector.ManualSelection = PathfindingAlgorithm.HPAStar;
                UnityEngine.Debug.Log("Manual: HPA*");
            }
            else
            {
                UnityEngine.Debug.Log("HPA* not available");
            }
        }

        if (Input.GetKeyDown(KeyCode.Space) && selectorMode == SelectorMode.Manual)
        {
            CycleManualAlgorithm();
        }

        if (Input.GetKeyDown(KeyCode.V))
        {
            enableLocalAvoidance = !enableLocalAvoidance;
            UnityEngine.Debug.Log($"Local Avoidance: {(enableLocalAvoidance ? "ON" : "OFF")}");
        }

        if (Input.GetKeyDown(KeyCode.P))
        {
            enablePathSmoothing = !enablePathSmoothing;
            UnityEngine.Debug.Log($"Path Smoothing: {(enablePathSmoothing ? "ON" : "OFF")}");
        }

        if (Input.GetKeyDown(KeyCode.G))
        {
            showAvoidanceDebug = !showAvoidanceDebug;
            UnityEngine.Debug.Log($"Avoidance Debug: {(showAvoidanceDebug ? "ON" : "OFF")}");
        }

        if (Input.GetKeyDown(KeyCode.E))
        {
            showExperienceOverlay = !showExperienceOverlay;
            UnityEngine.Debug.Log($"Experience Map Overlay: {(showExperienceOverlay ? "ON" : "OFF")}");
        }

        if (Input.GetKeyDown(KeyCode.H))
        {
            showClusters = !showClusters;
            UnityEngine.Debug.Log($"Cluster Visualization: {(showClusters ? "ON" : "OFF")}");
        }

        // v10: Toggle performance stats
        if (Input.GetKeyDown(KeyCode.F))
        {
            showPerformanceStats = !showPerformanceStats;
            UnityEngine.Debug.Log($"Performance Stats: {(showPerformanceStats ? "ON" : "OFF")}");
        }

        // v10: Toggle experience cost integration
        if (Input.GetKeyDown(KeyCode.X))
        {
            useExperienceCosts = !useExperienceCosts;
            UnityEngine.Debug.Log($"Experience Costs in Pathfinding: {(useExperienceCosts ? "ON" : "OFF")}");
        }

        if (Input.GetKeyDown(KeyCode.B))
        {
            StartCoroutine(RunBenchmark());
        }

        if (Input.GetKeyDown(KeyCode.C))
        {
            CopyResultsToClipboard();
        }

        if (Input.GetMouseButtonDown(0))
        {
            HandleMouseClick();
        }
    }

    void CycleManualAlgorithm()
    {
        switch (sharedSelector.ManualSelection)
        {
            case PathfindingAlgorithm.AStar:
                sharedSelector.ManualSelection = PathfindingAlgorithm.BFS;
                break;
            case PathfindingAlgorithm.BFS:
                sharedSelector.ManualSelection = PathfindingAlgorithm.JPS;
                break;
            case PathfindingAlgorithm.JPS:
                if (enableHPAStar && hpaInitialized)
                {
                    sharedSelector.ManualSelection = PathfindingAlgorithm.HPAStar;
                }
                else
                {
                    sharedSelector.ManualSelection = PathfindingAlgorithm.AStar;
                }
                break;
            case PathfindingAlgorithm.HPAStar:
                sharedSelector.ManualSelection = PathfindingAlgorithm.AStar;
                break;
        }
        UnityEngine.Debug.Log($"Manual: {sharedSelector.ManualSelection}");
    }

    void HandleMouseClick()
    {
        Camera mainCam = Camera.main;
        if (mainCam == null)
        {
            UnityEngine.Debug.LogWarning("No main camera found!");
            return;
        }

        Ray ray = mainCam.ScreenPointToRay(Input.mousePosition);
        Plane groundPlane = new Plane(Vector3.up, Vector3.zero);

        if (groundPlane.Raycast(ray, out float distance))
        {
            Vector3 clickPoint = ray.GetPoint(distance);
            FindPath(transform.position, clickPoint);
        }
    }

    void RebuildHPAGraph()
    {
        if (sharedHPAGraph == null) return;

        var stopwatch = Stopwatch.StartNew();
        sharedHPAGraph.Rebuild();

        if (hpaPathfinder != null)
        {
            hpaPathfinder.UpdateGraph(sharedHPAGraph);
        }

        stopwatch.Stop();
        UnityEngine.Debug.Log($"[HPA*] Rebuilt in {stopwatch.ElapsedMilliseconds}ms: " +
                              $"{sharedHPAGraph.TotalClusters} clusters, " +
                              $"{sharedHPAGraph.TotalEntrances} entrances");
    }

    void MoveAlongPath()
    {
        if (currentPath == null || currentPath.Count == 0)
        {
            currentVelocity = Vector3.zero;
            desiredVelocity = Vector3.zero;
            return;
        }

        Vector3 nextWaypoint = currentPath[0];
        Vector3 directionToWaypoint = (nextWaypoint - transform.position);
        directionToWaypoint.y = 0;

        float distanceToWaypoint = directionToWaypoint.magnitude;

        if (distanceToWaypoint < 0.15f)
        {
            currentPath.RemoveAt(0);

            if (replanningStrategy != null && originalPath != null)
            {
                int progressIndex = originalPath.Count - currentPath.Count;
                replanningStrategy.UpdateProgress(progressIndex);
            }

            if (currentPath.Count == 0)
            {
                OnPathCompleted();
                currentVelocity = Vector3.zero;
                return;
            }

            nextWaypoint = currentPath[0];
            directionToWaypoint = (nextWaypoint - transform.position);
            directionToWaypoint.y = 0;
        }

        desiredVelocity = directionToWaypoint.normalized * moveSpeed;

        Vector3 finalVelocity;
        if (enableLocalAvoidance)
        {
            // v10: Use spatial hash for O(1) neighbor queries
            var neighbors = GetNearbyAgentsOptimized();
            finalVelocity = localAvoidance.CalculateSafeVelocity(
                transform.position,
                desiredVelocity,
                neighbors,
                this
            );
        }
        else
        {
            finalVelocity = desiredVelocity;
        }

        currentVelocity = finalVelocity;
        transform.position += finalVelocity * Time.deltaTime;

        Vector3 pos = transform.position;
        pos.y = 0.5f;
        transform.position = pos;
    }

    /// <summary>
    /// v10: Use spatial hash for O(1) neighbor queries instead of O(n)
    /// </summary>
    List<PathfindingDemo> GetNearbyAgentsOptimized()
    {
        if (spatialHash != null)
        {
            return spatialHash.GetNearbyExcluding(transform.position, avoidanceRadius, this);
        }

        // Fallback to O(n) search if spatial hash not available
        return GetNearbyAgentsFallback();
    }

    List<PathfindingDemo> GetNearbyAgentsFallback()
    {
        var result = new List<PathfindingDemo>();

        foreach (var agent in allAgents)
        {
            if (agent == this || agent == null) continue;

            float dist = Vector3.Distance(transform.position, agent.transform.position);
            if (dist < avoidanceRadius)
            {
                result.Add(agent);
            }
        }

        return result;
    }

    void OnPathCompleted()
    {
        if (enableExperienceMap && sharedExperienceMap != null && originalPath != null)
        {
            float actualTime = Time.time - pathStartTime;

            // v10: Use pooled list
            var gridPath = PathListPool.Get();

            foreach (var pos in originalPath)
            {
                gridPath.Add(WorldToGrid(pos));
            }

            sharedExperienceMap.UpdateFromSuccess(gridPath, actualTime, expectedPathTime);

            PathListPool.Return(gridPath);
        }
    }

    // ===== STATIC CLEANUP =====

    void OnSceneUnloaded(Scene scene)
    {
        CleanupStatics();
    }

    void OnDestroy()
    {
        allAgents.Remove(this);

        // v10: Remove from spatial hash
        if (spatialHash != null)
        {
            spatialHash.RemoveAgent(this);
        }

        if (replanningStrategy != null)
        {
            replanningStrategy.OnReplanRequested -= OnReplanRequested;
        }

        if (isPrimaryAgent)
        {
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            CleanupStatics();
        }
    }

    void CleanupStatics()
    {
        gridInitialized = false;
        hpaInitialized = false;
        sharedGrid = null;
        sharedSelector = null;
        sharedExperienceMap = null;
        sharedHPAGraph = null;
        hpaPathfinder = null;

        if (spatialHash != null)
        {
            spatialHash.Clear();
            spatialHash = null;
        }

        allAgents.Clear();
        ResetAllStatistics();
    }

    void ResetAllStatistics()
    {
        totalPathsCalculated = 0;
        sumTimeAStar = 0f;
        countAStar = 0;
        sumTimeBFS = 0f;
        countBFS = 0;
        sumTimeJPS = 0f;
        countJPS = 0;
        sumTimeHPA = 0f;
        countHPA = 0;
        jpsFallbackCount = 0;
        totalPointsBeforeSmoothing = 0;
        totalPointsAfterSmoothing = 0;

        if (sharedSelector != null)
        {
            sharedSelector.ResetStatistics();
        }

        if (replanningStrategy != null)
        {
            replanningStrategy.Reset();
        }

        // v10: Return pooled paths
        if (currentPath != null)
        {
            WorldPathPool.Return(currentPath);
            currentPath = null;
        }

        if (originalPath != null)
        {
            WorldPathPool.Return(originalPath);
            originalPath = null;
        }
    }

    // ===== BENCHMARK =====

    System.Collections.IEnumerator RunBenchmark()
    {
        IsBenchmarkRunning = true;
        benchmarkStatus = "Starting benchmark...";

        UnityEngine.Debug.Log($"=== BENCHMARK START === (obstacleChance={obstacleChance}, paths={benchmarkPathCount})");

        var originalMode = selectorMode;
        bool originalSmoothing = enablePathSmoothing;
        bool originalAvoidance = enableLocalAvoidance;
        bool originalExperience = enableExperienceMap;
        bool originalReplanning = enableReplanning;
        bool originalExpCosts = useExperienceCosts;

        enablePathSmoothing = false;
        enableLocalAvoidance = false;
        enableExperienceMap = false;
        enableReplanning = false;
        useExperienceCosts = false;

        List<Vector3> testTargets = new List<Vector3>();
        for (int i = 0; i < benchmarkPathCount; i++)
        {
            float x = Random.Range(2f, width - 2f);
            float z = Random.Range(2f, height - 2f);
            testTargets.Add(new Vector3(x, 0f, z));
        }

        Vector3 startPos = new Vector3(width / 2f, 0.5f, height / 2f);

        // TEST A*
        yield return StartCoroutine(BenchmarkAlgorithm(
            PathfindingAlgorithm.AStar, testTargets, startPos,
            (avg) => lastBenchmarkResult.avgTimeAStar = avg
        ));

        // TEST BFS
        yield return StartCoroutine(BenchmarkAlgorithm(
            PathfindingAlgorithm.BFS, testTargets, startPos,
            (avg) => lastBenchmarkResult.avgTimeBFS = avg
        ));

        // TEST JPS
        yield return StartCoroutine(BenchmarkAlgorithm(
            PathfindingAlgorithm.JPS, testTargets, startPos,
            (avg) => lastBenchmarkResult.avgTimeJPS = avg
        ));

        // TEST HPA*
        if (enableHPAStar && hpaInitialized)
        {
            yield return StartCoroutine(BenchmarkAlgorithm(
                PathfindingAlgorithm.HPAStar, testTargets, startPos,
                (avg) => lastBenchmarkResult.avgTimeHPA = avg
            ));
        }

        // Determine winner
        DetermineBenchmarkWinner();

        // Restore settings
        selectorMode = originalMode;
        enablePathSmoothing = originalSmoothing;
        enableLocalAvoidance = originalAvoidance;
        enableExperienceMap = originalExperience;
        enableReplanning = originalReplanning;
        useExperienceCosts = originalExpCosts;

        benchmarkStatus = $"Done! Winner: {lastBenchmarkResult.winner}";
        yield return new WaitForSeconds(2f);
        IsBenchmarkRunning = false;
    }

    System.Collections.IEnumerator BenchmarkAlgorithm(
        PathfindingAlgorithm algo,
        List<Vector3> targets,
        Vector3 startPos,
        System.Action<float> setAvg)
    {
        benchmarkStatus = $"Testing {algo}...";
        yield return null;

        selectorMode = SelectorMode.Manual;
        sharedSelector.ManualSelection = algo;

        float sumTime = 0f;
        int count = 0;
        totalPathsCalculated = 0;

        float lastYieldTime = Time.realtimeSinceStartup;

        foreach (var target in targets)
        {
            transform.position = startPos;

            Stopwatch sw = Stopwatch.StartNew();
            FindPathInternal(startPos, target);
            sw.Stop();

            float timeMs = sw.ElapsedTicks * 1000f / Stopwatch.Frequency;
            sumTime += timeMs;
            count++;

            if (Time.realtimeSinceStartup - lastYieldTime > 0.016f)
            {
                benchmarkStatus = $"Testing {algo}... {count}/{benchmarkPathCount}";
                yield return null;
                lastYieldTime = Time.realtimeSinceStartup;
            }
        }

        float avg = count > 0 ? sumTime / count : 0f;
        setAvg(avg);

        UnityEngine.Debug.Log($"{algo} done: avg={avg:F3}ms, count={count}");
    }

    void DetermineBenchmarkWinner()
    {
        lastBenchmarkResult.obstacleChance = obstacleChance;
        lastBenchmarkResult.pathCount = benchmarkPathCount;
        lastBenchmarkResult.timestamp = System.DateTime.Now.ToString("HH:mm:ss");

        string winner = "A*";
        float bestTime = lastBenchmarkResult.avgTimeAStar;

        if (lastBenchmarkResult.avgTimeBFS < bestTime && lastBenchmarkResult.avgTimeBFS > 0)
        {
            bestTime = lastBenchmarkResult.avgTimeBFS;
            winner = "BFS";
        }

        if (lastBenchmarkResult.avgTimeJPS < bestTime && lastBenchmarkResult.avgTimeJPS > 0)
        {
            bestTime = lastBenchmarkResult.avgTimeJPS;
            winner = "JPS";
        }

        if (lastBenchmarkResult.avgTimeHPA < bestTime && lastBenchmarkResult.avgTimeHPA > 0)
        {
            bestTime = lastBenchmarkResult.avgTimeHPA;
            winner = "HPA*";
        }

        lastBenchmarkResult.winner = winner;

        UnityEngine.Debug.Log("=== BENCHMARK COMPLETE ===");
        UnityEngine.Debug.Log($"WINNER: {winner} ({bestTime:F3} ms)");
    }

    void CopyResultsToClipboard()
    {
        StringBuilder sb = new StringBuilder();
        sb.AppendLine("=== AdaptivePath v10 (OPTIMIZED) Results ===");
        sb.AppendLine($"Timestamp: {System.DateTime.Now}");
        sb.AppendLine($"Grid: {width}x{height}");
        sb.AppendLine($"obstacleChance: {obstacleChance}");
        sb.AppendLine();

        if (lastBenchmarkResult.pathCount > 0)
        {
            sb.AppendLine("--- Last Benchmark ---");
            sb.AppendLine($"Paths tested: {lastBenchmarkResult.pathCount}");
            sb.AppendLine($"A* avg: {lastBenchmarkResult.avgTimeAStar:F3} ms");
            sb.AppendLine($"BFS avg: {lastBenchmarkResult.avgTimeBFS:F3} ms");
            sb.AppendLine($"JPS avg: {lastBenchmarkResult.avgTimeJPS:F3} ms");
            sb.AppendLine($"HPA* avg: {lastBenchmarkResult.avgTimeHPA:F3} ms");
            sb.AppendLine($"WINNER: {lastBenchmarkResult.winner}");
            sb.AppendLine();
        }

        sb.AppendLine("--- v10 Optimizations ---");
        sb.AppendLine($"Spatial Hash Cells: {(spatialHash != null ? spatialHash.TotalCells.ToString() : "N/A")}");
        sb.AppendLine($"Spatial Hash Agents: {(spatialHash != null ? spatialHash.TotalAgents.ToString() : "N/A")}");
        sb.AppendLine($"Experience Costs Active: {useExperienceCosts}");

        if (hpaPathfinder != null)
        {
            sb.AppendLine($"HPA* Cached Paths Used: {hpaPathfinder.CachedPathsUsed}");
        }

        sb.AppendLine();
        sb.AppendLine("--- Performance ---");
        sb.AppendLine($"Avg Frame Time: {averageFrameTime * 1000f:F2}ms");
        sb.AppendLine($"FPS: {(averageFrameTime > 0 ? 1f / averageFrameTime : 0):F0}");
        sb.AppendLine($"GC Collections (last 30 frames): {gcCollectionCount}");

        GUIUtility.systemCopyBuffer = sb.ToString();
        UnityEngine.Debug.Log("Results copied to clipboard!");
    }

    // ===== GRID =====

    void GenerateGrid()
    {
        sharedGrid = new bool[width, height];
        int seed = Random.Range(0, 10000);

        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                float noise = Mathf.PerlinNoise(x * 0.2f + seed, y * 0.2f + seed);
                sharedGrid[x, y] = noise > obstacleChance;
            }
        }

        Vector2Int startGrid = WorldToGrid(transform.position);
        if (IsValidPosition(startGrid))
        {
            sharedGrid[startGrid.x, startGrid.y] = true;
        }

        if (pathfindingGrid != null)
        {
            pathfindingGrid.UpdateGridReference(() => sharedGrid);
            pathfindingGrid.UpdateDimensions(width, height);
        }
    }

    // ===== PATHFINDING =====

    void FindPath(Vector3 startWorld, Vector3 endWorld)
    {
        FindPathInternal(startWorld, endWorld);
    }

    void FindPathInternal(Vector3 startWorld, Vector3 endWorld)
    {
        if (sharedGrid == null) return;
        if (pathfinders == null) return;

        Vector2Int start = WorldToGrid(startWorld);
        Vector2Int end = WorldToGrid(endWorld);

        if (!IsValidPosition(start) || !IsValidPosition(end)) return;

        if (!IsWalkable(start))
        {
            start = pathfindingGrid.FindNearestWalkable(start);
            if (start.x < 0) return;
        }

        if (!IsWalkable(end))
        {
            end = pathfindingGrid.FindNearestWalkable(end);
            if (end.x < 0) return;
        }

        // v10: Extract features into cached array (no allocation)
        MapFeatureExtractor.ExtractInto(
            featuresCache,
            sharedGrid,
            start,
            end,
            enableExperienceMap ? sharedExperienceMap : null
        );
        lastFeatures = featuresCache;

        lastAlgorithm = sharedSelector.Select(featuresCache);

        if (lastAlgorithm == PathfindingAlgorithm.HPAStar && !pathfinders.ContainsKey(PathfindingAlgorithm.HPAStar))
        {
            lastAlgorithm = PathfindingAlgorithm.AStar;
        }

        IPathfinder pathfinder = pathfinders[lastAlgorithm];

        Stopwatch sw = Stopwatch.StartNew();
        List<Vector2Int> pathGrid = pathfinder.FindPath(start, end, pathfindingGrid);

        // JPS fallback
        if (lastAlgorithm == PathfindingAlgorithm.JPS && (pathGrid == null || pathGrid.Count == 0))
        {
            pathGrid = pathfinders[PathfindingAlgorithm.AStar].FindPath(start, end, pathfindingGrid);
            jpsFallbackCount++;
        }

        sw.Stop();
        lastExecutionTimeMicros = sw.ElapsedTicks * 1000000 / Stopwatch.Frequency;
        float timeMs = lastExecutionTimeMicros / 1000f;

        // Update statistics
        UpdateAlgorithmStatistics(lastAlgorithm, timeMs);

        float reward = -timeMs;
        sharedSelector.Update(lastAlgorithm, featuresCache, reward);
        totalPathsCalculated++;

        bool pathFound = pathGrid != null && pathGrid.Count > 0;
        int pathLength = pathFound ? pathGrid.Count : 0;

        // Log to AI Introspection
        if (AIIntrospection.Instance != null)
        {
            AIIntrospection.Instance.LogDecision(
                lastAlgorithm,
                featuresCache,
                sharedSelector.LastScores,
                timeMs,
                pathFound,
                pathLength,
                start,
                end,
                (AlgorithmSelector.Mode)selectorMode
            );
        }

        if (pathFound)
        {
            // v10: Use pooled lists
            var worldPath = WorldPathPool.Get();

            foreach (var p in pathGrid)
            {
                worldPath.Add(GridToWorld(p));
            }

            // Return old paths to pool
            if (originalPath != null)
            {
                WorldPathPool.Return(originalPath);
            }

            originalPath = WorldPathPool.Get();
            originalPath.AddRange(worldPath);

            totalPointsBeforeSmoothing += worldPath.Count;

            if (enablePathSmoothing && worldPath.Count > 2)
            {
                var smoothed = pathSmoother.SmoothPath(worldPath);
                WorldPathPool.Return(worldPath);
                worldPath = smoothed;
            }

            totalPointsAfterSmoothing += worldPath.Count;

            if (currentPath != null)
            {
                WorldPathPool.Return(currentPath);
            }
            currentPath = worldPath;

            // Setup replanning
            currentGoalPosition = endWorld;
            if (replanningStrategy != null)
            {
                replanningStrategy.SetCurrentPath(currentPath, endWorld);
            }
            pathStartTime = Time.time;
            expectedPathTime = pathGrid.Count * 0.15f;

            // Return grid path to pool
            PathListPool.Return(pathGrid);
        }
        else
        {
            if (currentPath != null)
            {
                WorldPathPool.Return(currentPath);
                currentPath = null;
            }

            if (originalPath != null)
            {
                WorldPathPool.Return(originalPath);
                originalPath = null;
            }

            // Update experience map on failure
            if (enableExperienceMap && sharedExperienceMap != null)
            {
                var failedPositions = PathListPool.Get();
                failedPositions.Add(start);
                failedPositions.Add(end);
                sharedExperienceMap.UpdateFromFailure(failedPositions);
                PathListPool.Return(failedPositions);
            }
        }
    }

    void UpdateAlgorithmStatistics(PathfindingAlgorithm algo, float timeMs)
    {
        switch (algo)
        {
            case PathfindingAlgorithm.AStar:
                sumTimeAStar += timeMs;
                countAStar++;
                break;
            case PathfindingAlgorithm.BFS:
                sumTimeBFS += timeMs;
                countBFS++;
                break;
            case PathfindingAlgorithm.JPS:
                sumTimeJPS += timeMs;
                countJPS++;
                break;
            case PathfindingAlgorithm.HPAStar:
                sumTimeHPA += timeMs;
                countHPA++;
                break;
        }
    }

    /// <summary>
    /// Public API for external scripts
    /// </summary>
    public void FindPathTo(Vector3 target)
    {
        FindPath(transform.position, target);
    }

    // ===== HELPERS =====

    bool IsValidPosition(Vector2Int p)
    {
        return p.x >= 0 && p.x < width && p.y >= 0 && p.y < height;
    }

    bool IsWalkable(Vector2Int p)
    {
        return IsValidPosition(p) && sharedGrid[p.x, p.y];
    }

    Vector2Int WorldToGrid(Vector3 worldPos)
    {
        return new Vector2Int(
            Mathf.Clamp(Mathf.RoundToInt(worldPos.x), 0, width - 1),
            Mathf.Clamp(Mathf.RoundToInt(worldPos.z), 0, height - 1)
        );
    }

    Vector3 GridToWorld(Vector2Int gridPos)
    {
        return new Vector3(gridPos.x, 0.5f, gridPos.y);
    }

    // ===== VISUALIZATION =====

    void OnDrawGizmos()
    {
        if (!isPrimaryAgent && gridInitialized) return;
        if (sharedGrid == null) return;

        DrawObstacles();

        if (showExperienceOverlay && sharedExperienceMap != null)
        {
            DrawExperienceMapOverlay();
        }

        if (showClusters && sharedHPAGraph != null)
        {
            DrawClusterVisualization();
        }
    }

    void DrawObstacles()
    {
        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                Vector3 pos = new Vector3(x, 0, y);

                if (!sharedGrid[x, y])
                {
                    Gizmos.color = new Color(0.8f, 0.2f, 0.2f, 0.8f);
                    Gizmos.DrawCube(pos + Vector3.up * 0.5f, new Vector3(0.9f, 1f, 0.9f));
                }
                else if (showGrid)
                {
                    Gizmos.color = new Color(1f, 1f, 1f, 0.1f);
                    Gizmos.DrawWireCube(pos, new Vector3(0.9f, 0.1f, 0.9f));
                }
            }
        }
    }

    void DrawExperienceMapOverlay()
    {
        var (minCost, maxCost) = sharedExperienceMap.GetCostRange();

        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                if (!sharedGrid[x, y]) continue;

                float cost = sharedExperienceMap.GetCost(x, y);
                float normalized = Mathf.InverseLerp(minCost, maxCost, cost);

                if (normalized > 0.1f || normalized < 0.9f)
                {
                    Color color = Color.Lerp(Color.green, Color.red, normalized);
                    color.a = 0.2f + normalized * 0.3f;

                    Gizmos.color = color;
                    Vector3 pos = new Vector3(x, 0.02f, y);
                    Gizmos.DrawCube(pos, new Vector3(0.85f, 0.01f, 0.85f));
                }
            }
        }
    }

    void DrawClusterVisualization()
    {
        if (sharedHPAGraph.Clusters == null) return;

        for (int cx = 0; cx < sharedHPAGraph.ClustersX; cx++)
        {
            for (int cy = 0; cy < sharedHPAGraph.ClustersY; cy++)
            {
                var cluster = sharedHPAGraph.Clusters[cx, cy];
                if (cluster == null) continue;

                float hue = (cluster.Id * 0.137f) % 1f;
                Color clusterColor = Color.HSVToRGB(hue, 0.6f, 0.9f);

                Gizmos.color = new Color(clusterColor.r, clusterColor.g, clusterColor.b, 0.15f);

                Vector3 center = new Vector3(
                    (cluster.MinX + cluster.MaxX) / 2f,
                    0.03f,
                    (cluster.MinY + cluster.MaxY) / 2f
                );

                Vector3 size = new Vector3(
                    cluster.MaxX - cluster.MinX + 0.9f,
                    0.01f,
                    cluster.MaxY - cluster.MinY + 0.9f
                );

                Gizmos.DrawCube(center, size);

                Gizmos.color = new Color(clusterColor.r, clusterColor.g, clusterColor.b, 0.8f);
                Gizmos.DrawWireCube(center, size);
            }
        }

        // Draw entrances
        foreach (var entrance in sharedHPAGraph.AllEntrances)
        {
            Gizmos.color = Color.yellow;
            Vector3 pos = new Vector3(entrance.Position.x, 0.3f, entrance.Position.y);
            Gizmos.DrawSphere(pos, 0.15f);
        }
    }

    void OnDrawGizmosSelected()
    {
        if (originalPath != null && originalPath.Count > 0 && enablePathSmoothing)
        {
            Gizmos.color = new Color(1f, 1f, 1f, 0.3f);
            for (int i = 0; i < originalPath.Count - 1; i++)
            {
                Gizmos.DrawLine(originalPath[i], originalPath[i + 1]);
            }
        }

        if (currentPath != null && currentPath.Count > 0)
        {
            Color pathColor = enablePathSmoothing ? smoothedPathColor : GetAlgorithmColor();

            Gizmos.color = pathColor;
            for (int i = 0; i < currentPath.Count - 1; i++)
            {
                Gizmos.DrawLine(currentPath[i], currentPath[i + 1]);
                Gizmos.DrawSphere(currentPath[i], 0.15f);
            }

            if (currentPath.Count > 0)
            {
                Gizmos.DrawSphere(currentPath[currentPath.Count - 1], 0.25f);
            }
        }

        if (showAvoidanceDebug && enableLocalAvoidance)
        {
            DrawAvoidanceDebug();
        }
    }

    void DrawAvoidanceDebug()
    {
        Gizmos.color = new Color(1f, 1f, 0f, 0.2f);
        Gizmos.DrawWireSphere(transform.position, avoidanceRadius);

        Gizmos.color = new Color(0f, 1f, 0f, 0.5f);
        Gizmos.DrawWireSphere(transform.position, agentRadius);

        Gizmos.color = Color.blue;
        Gizmos.DrawLine(transform.position, transform.position + desiredVelocity * 0.5f);

        Gizmos.color = Color.green;
        Gizmos.DrawLine(transform.position, transform.position + currentVelocity * 0.5f);
    }

    Color GetAlgorithmColor()
    {
        switch (lastAlgorithm)
        {
            case PathfindingAlgorithm.AStar: return astarColor;
            case PathfindingAlgorithm.BFS: return bfsColor;
            case PathfindingAlgorithm.JPS: return jpsColor;
            case PathfindingAlgorithm.HPAStar: return hpaColor;
            default: return Color.white;
        }
    }

    // ===== UI =====

    void OnGUI()
    {
        if (!isPrimaryAgent || !showUI) return;
        if (sharedSelector == null) return;

        if (Time.time - lastStatsUpdateTime > 0.1f)
        {
            cachedStatsText = GenerateStatsText();
            lastStatsUpdateTime = Time.time;
        }

        int x = 10;
        int y = 10;
        int w = 400;

        GUI.Box(new Rect(5, 5, w + 10, 780), "");
        GUI.Label(new Rect(x, y, w, 22), "<size=16><b>AdaptivePath v10 (OPTIMIZED)</b></size>");
        y += 30;

        GUI.Label(new Rect(x, y, w, 750), cachedStatsText);
    }

    string GenerateStatsText()
    {
        StringBuilder sb = new StringBuilder();

        sb.Append("─── CONTROLS ───\n");
        sb.Append("LMB: Path | R: New map | B: BENCHMARK\n");
        sb.Append("1/2/3: Mode | SPACE: Cycle | 4: HPA*\n");
        sb.Append("V: Avoidance | P: Smooth | G: Debug\n");
        sb.Append("E: Experience | H: Clusters | I: Intro\n");
        sb.Append("F: Perf stats | X: Exp costs | C: Copy\n\n");

        sb.Append("─── FEATURES ───\n");
        sb.Append($"Local Avoidance: {(enableLocalAvoidance ? "<color=green>ON</color>" : "<color=red>OFF</color>")}\n");
        sb.Append($"Path Smoothing: {(enablePathSmoothing ? "<color=green>ON</color>" : "<color=red>OFF</color>")}\n");
        sb.Append($"Experience Map: {(enableExperienceMap ? "<color=green>ON</color>" : "<color=red>OFF</color>")}\n");
        sb.Append($"Experience Costs: {(useExperienceCosts ? "<color=green>ON</color>" : "<color=red>OFF</color>")}\n");
        sb.Append($"Replanning: {(enableReplanning ? $"<color=green>{replanningMode}</color>" : "<color=red>OFF</color>")}\n");
        sb.Append($"HPA*: {(enableHPAStar && hpaInitialized ? "<color=green>ON</color>" : "<color=red>OFF</color>")}\n\n");

        sb.Append("─── STATUS ───\n");
        sb.Append($"Mode: <b>{selectorMode.ToString().ToUpper()}</b>\n");
        sb.Append($"obstacleChance: <b>{obstacleChance:F2}</b>\n");
        sb.Append($"Last Algorithm: <b>{lastAlgorithm}</b>\n");
        sb.Append($"Last time: <b>{lastExecutionTimeMicros} µs</b>\n");

        if (lastFeatures != null && lastFeatures.Length >= 4)
        {
            sb.Append($"Features: D={lastFeatures[0]:F2} L={lastFeatures[1]:F2} ");
            sb.Append($"O={lastFeatures[2]:F2} E={lastFeatures[3]:F2}\n");
        }
        sb.Append("\n");

        sb.Append("─── STATISTICS ───\n");
        sb.Append($"Paths calculated: <b>{totalPathsCalculated}</b>\n");

        int total = Mathf.Max(1, sharedSelector.AStarSelections + sharedSelector.BFSSelections +
                             sharedSelector.JPSSelections + sharedSelector.HPAStarSelections);
        float astarPct = 100f * sharedSelector.AStarSelections / total;
        float bfsPct = 100f * sharedSelector.BFSSelections / total;
        float jpsPct = 100f * sharedSelector.JPSSelections / total;
        float hpaPct = 100f * sharedSelector.HPAStarSelections / total;

        sb.Append($"A*: {sharedSelector.AStarSelections} ({astarPct:F1}%)\n");
        sb.Append($"BFS: {sharedSelector.BFSSelections} ({bfsPct:F1}%)\n");
        sb.Append($"JPS: {sharedSelector.JPSSelections} ({jpsPct:F1}%)\n");
        sb.Append($"HPA*: {sharedSelector.HPAStarSelections} ({hpaPct:F1}%)\n");

        if (jpsFallbackCount > 0)
            sb.Append($"<color=red>JPS fallbacks: {jpsFallbackCount}</color>\n");

        sb.Append("\n─── AVG TIMES ───\n");
        if (countAStar > 0) sb.Append($"A* avg: {(sumTimeAStar / countAStar):F3} ms ({countAStar})\n");
        if (countBFS > 0) sb.Append($"BFS avg: {(sumTimeBFS / countBFS):F3} ms ({countBFS})\n");
        if (countJPS > 0) sb.Append($"JPS avg: {(sumTimeJPS / countJPS):F3} ms ({countJPS})\n");
        if (countHPA > 0) sb.Append($"HPA* avg: {(sumTimeHPA / countHPA):F3} ms ({countHPA})\n");

        if (totalPointsBeforeSmoothing > 0)
        {
            float reduction = 100f * (1f - (float)totalPointsAfterSmoothing / totalPointsBeforeSmoothing);
            sb.Append($"\n─── PATH SMOOTHING ───\n");
            sb.Append($"Points reduced: <b>{reduction:F1}%</b>\n");
        }

        sb.Append($"\n─── AGENTS ───\n");
        sb.Append($"Active agents: <b>{allAgents.Count}</b>\n");

        // v10: Spatial Hash stats
        sb.Append("\n─── SPATIAL HASH (v10) ───\n");
        if (spatialHash != null)
        {
            sb.Append($"Cells: <b>{spatialHash.TotalCells}</b>\n");
            sb.Append($"Tracked: <b>{spatialHash.TotalAgents}</b> agents\n");
        }
        else
        {
            sb.Append("Not initialized\n");
        }

        // Experience Map stats
        sb.Append("\n─── EXPERIENCE MAP ───\n");
        if (enableExperienceMap && sharedExperienceMap != null)
        {
            sb.Append($"Updates: {sharedExperienceMap.TotalUpdates} ");
            sb.Append($"(+{sharedExperienceMap.PositiveUpdates}/-{sharedExperienceMap.NegativeUpdates})\n");
            sb.Append($"Avg Cost: <b>{sharedExperienceMap.AverageCost:F2}</b>\n");
            sb.Append($"Integrated: {(useExperienceCosts ? "<color=green>YES</color>" : "<color=yellow>NO</color>")}\n");
        }
        else
        {
            sb.Append("Disabled\n");
        }

        // HPA* stats
        sb.Append("\n─── HPA* ───\n");
        if (enableHPAStar && sharedHPAGraph != null && hpaInitialized)
        {
            sb.Append($"Clusters: {sharedHPAGraph.TotalClusters} ({hpaClusterSize}x{hpaClusterSize})\n");
            sb.Append($"Entrances: {sharedHPAGraph.TotalEntrances}\n");
            sb.Append($"Preprocess: {sharedHPAGraph.PreprocessingTimeMs:F1}ms\n");

            if (hpaPathfinder != null)
            {
                sb.Append($"Cached paths used: <b>{hpaPathfinder.CachedPathsUsed}</b>\n");
            }
        }
        else
        {
            sb.Append("Disabled\n");
        }

        // v10: Performance stats
        if (showPerformanceStats)
        {
            sb.Append("\n─── PERFORMANCE (v10) ───\n");
            float fps = averageFrameTime > 0 ? 1f / averageFrameTime : 0;
            string fpsColor = fps > 55 ? "green" : (fps > 30 ? "yellow" : "red");
            sb.Append($"FPS: <color={fpsColor}><b>{fps:F0}</b></color>\n");
            sb.Append($"Frame time: {averageFrameTime * 1000f:F2}ms\n");
            sb.Append($"GC (30 frames): {gcCollectionCount}\n");
        }

        if (showBenchmarkUI)
        {
            sb.Append("\n─── BENCHMARK ───\n");
            if (IsBenchmarkRunning)
            {
                sb.Append($"<color=yellow><b>{benchmarkStatus}</b></color>");
            }
            else if (lastBenchmarkResult.pathCount > 0)
            {
                sb.Append($"Last run ({lastBenchmarkResult.timestamp}):\n");
                sb.Append($"<color=cyan>Winner: <b>{lastBenchmarkResult.winner}</b></color>");
            }
            else
            {
                sb.Append("Press B to run benchmark");
            }
        }

        return sb.ToString();
    }
}