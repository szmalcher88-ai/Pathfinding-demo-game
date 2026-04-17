// MultiAgentSpawner.cs - v10 OPTIMIZED
// Support for 100+ agents with spatial hashing

using UnityEngine;
using System.Collections.Generic;

/// <summary>
/// Multi-agent spawner optimized for large numbers of agents.
/// v10: Integrated with SpatialHashGrid for efficient neighbor queries.
/// </summary>
public class MultiAgentSpawner : MonoBehaviour
{
    [Header("=== REFERENCES ===")]
    public GameObject agentPrefab;

    [Header("=== SPAWN SETTINGS ===")]
    [Range(0, 50)]
    public int initialAgentCount = 5;
    [Range(1, 200)]
    public int maxAgents = 100;
    public float spawnAreaSize = 28f;

    [Header("=== AUTO PATHFINDING ===")]
    public bool autoPathfind = true;
    [Range(0.5f, 10f)]
    public float pathfindInterval = 2f;

    [Header("=== BATCH SPAWNING ===")]
    public bool batchSpawning = true;
    [Range(1, 20)]
    public int batchSize = 5;
    public float batchDelay = 0.1f;

    [Header("=== PERFORMANCE ===")]
    public bool staggerPathfinding = true;
    [Range(0.01f, 0.5f)]
    public float pathfindStaggerDelay = 0.05f;

    [Header("=== SYNC SETTINGS ===")]
    public bool syncAvoidanceSettings = true;

    private List<GameObject> spawnedAgents = new List<GameObject>();
    private float lastPathfindTime;
    private bool isInitialized = false;
    private int currentPathfindIndex = 0;

    private int pendingSpawns = 0;
    private float lastBatchTime;

    // v10: Performance tracking
    private float spawnStartTime;
    private int totalSpawnedEver = 0;

    void Start()
    {
        if (agentPrefab == null)
        {
            Debug.LogError("MultiAgentSpawner: Missing Agent Prefab!");
            return;
        }

        if (agentPrefab.GetComponent<PathfindingDemo>() == null)
        {
            Debug.LogError("MultiAgentSpawner: Agent Prefab must have PathfindingDemo component!");
            return;
        }

        Invoke(nameof(DelayedSpawn), 0.2f);
    }

    void DelayedSpawn()
    {
        spawnStartTime = Time.time;

        if (batchSpawning && initialAgentCount > batchSize)
        {
            pendingSpawns = initialAgentCount;
        }
        else
        {
            SpawnInitialAgents();
        }
        isInitialized = true;
    }

    void Update()
    {
        if (!isInitialized) return;

        // Handle batch spawning
        if (pendingSpawns > 0 && Time.time - lastBatchTime > batchDelay)
        {
            int toSpawn = Mathf.Min(pendingSpawns, batchSize);
            for (int i = 0; i < toSpawn; i++)
            {
                SpawnOneAgent();
            }
            pendingSpawns -= toSpawn;
            lastBatchTime = Time.time;

            if (pendingSpawns == 0)
            {
                float spawnDuration = Time.time - spawnStartTime;
                Debug.Log($"MultiAgentSpawner: Batch spawning complete. {spawnedAgents.Count} agents in {spawnDuration:F2}s");
            }
        }

        if (PathfindingDemo.IsBenchmarkRunning) return;

        // Staggered pathfinding
        if (autoPathfind && staggerPathfinding)
        {
            UpdateStaggeredPathfinding();
        }
        else if (autoPathfind && Time.time - lastPathfindTime > pathfindInterval)
        {
            TriggerAllAgentsPathfinding();
            lastPathfindTime = Time.time;
        }

        // Keyboard controls
        HandleKeyboardInput();
    }

    void HandleKeyboardInput()
    {
        if (Input.GetKeyDown(KeyCode.Equals) || Input.GetKeyDown(KeyCode.KeypadPlus))
        {
            int count = Input.GetKey(KeyCode.LeftShift) ? 10 : 1;
            for (int i = 0; i < count; i++) SpawnOneAgent();
        }

        if (Input.GetKeyDown(KeyCode.Minus) || Input.GetKeyDown(KeyCode.KeypadMinus))
        {
            int count = Input.GetKey(KeyCode.LeftShift) ? 10 : 1;
            for (int i = 0; i < count; i++) RemoveOneAgent();
        }

        // v10: Quick spawn presets
        if (Input.GetKeyDown(KeyCode.F1))
        {
            SpawnToCount(10);
        }
        if (Input.GetKeyDown(KeyCode.F2))
        {
            SpawnToCount(50);
        }
        if (Input.GetKeyDown(KeyCode.F3))
        {
            SpawnToCount(100);
        }
        if (Input.GetKeyDown(KeyCode.F4))
        {
            RemoveAllAgents();
        }
    }

    void SpawnToCount(int targetCount)
    {
        int toSpawn = targetCount - spawnedAgents.Count;
        if (toSpawn > 0)
        {
            if (batchSpawning)
            {
                pendingSpawns = toSpawn;
                spawnStartTime = Time.time;
            }
            else
            {
                for (int i = 0; i < toSpawn; i++)
                {
                    SpawnOneAgent();
                }
            }
            Debug.Log($"Spawning to {targetCount} agents...");
        }
    }

    void RemoveAllAgents()
    {
        int count = spawnedAgents.Count;
        while (spawnedAgents.Count > 0)
        {
            RemoveOneAgent();
        }
        Debug.Log($"Removed {count} agents");
    }

    void UpdateStaggeredPathfinding()
    {
        if (spawnedAgents.Count == 0) return;

        float agentsPerSecond = spawnedAgents.Count / pathfindInterval;
        int agentsThisFrame = Mathf.Max(1, Mathf.CeilToInt(agentsPerSecond * Time.deltaTime));

        for (int i = 0; i < agentsThisFrame; i++)
        {
            if (currentPathfindIndex >= spawnedAgents.Count)
            {
                currentPathfindIndex = 0;
            }

            var agentObj = spawnedAgents[currentPathfindIndex];
            if (agentObj != null)
            {
                var pathfinding = agentObj.GetComponent<PathfindingDemo>();
                if (pathfinding != null && !pathfinding.HasPath)
                {
                    float x = Random.Range(2f, spawnAreaSize);
                    float z = Random.Range(2f, spawnAreaSize);
                    pathfinding.FindPathTo(new Vector3(x, 0f, z));
                }
            }

            currentPathfindIndex++;
        }
    }

    void SpawnInitialAgents()
    {
        for (int i = 0; i < initialAgentCount; i++)
        {
            SpawnOneAgent();
        }
        Debug.Log($"MultiAgentSpawner: Spawned {spawnedAgents.Count} agents");
    }

    void SpawnOneAgent()
    {
        if (spawnedAgents.Count >= maxAgents) return;
        if (agentPrefab == null) return;

        // Find valid spawn position
        Vector3 pos = FindValidSpawnPosition();

        GameObject newAgent = Instantiate(agentPrefab, pos, Quaternion.identity);
        newAgent.name = $"Agent_{totalSpawnedEver + 1}";
        totalSpawnedEver++;

        // Remove duplicate spawner
        var spawnerCopy = newAgent.GetComponent<MultiAgentSpawner>();
        if (spawnerCopy != null)
        {
            Destroy(spawnerCopy);
        }

        // Unique color
        var renderer = newAgent.GetComponent<Renderer>();
        if (renderer != null)
        {
            renderer.material = new Material(renderer.material);
            renderer.material.color = Random.ColorHSV(0f, 1f, 0.6f, 1f, 0.8f, 1f);
        }

        // Sync settings
        if (syncAvoidanceSettings)
        {
            SyncAgentSettings(newAgent);
        }

        spawnedAgents.Add(newAgent);
    }

    Vector3 FindValidSpawnPosition()
    {
        // Try to find position not too close to other agents
        int maxAttempts = 10;
        float minDistance = 1.5f;

        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            float x = Random.Range(2f, spawnAreaSize);
            float z = Random.Range(2f, spawnAreaSize);
            Vector3 pos = new Vector3(x, 0.5f, z);

            bool validPosition = true;

            // v10: Use spatial hash if available for efficient check
            var spatialHash = PathfindingDemo.SharedSpatialHash;
            if (spatialHash != null)
            {
                var nearby = spatialHash.GetNearby(pos, minDistance);
                validPosition = nearby.Count == 0;
            }
            else
            {
                // Fallback to checking spawned agents
                foreach (var agent in spawnedAgents)
                {
                    if (agent != null && Vector3.Distance(pos, agent.transform.position) < minDistance)
                    {
                        validPosition = false;
                        break;
                    }
                }
            }

            if (validPosition)
            {
                return pos;
            }
        }

        // Fallback to random position
        return new Vector3(Random.Range(2f, spawnAreaSize), 0.5f, Random.Range(2f, spawnAreaSize));
    }

    void SyncAgentSettings(GameObject newAgent)
    {
        var primaryAgent = agentPrefab.GetComponent<PathfindingDemo>();
        var newPathfinding = newAgent.GetComponent<PathfindingDemo>();

        if (primaryAgent != null && newPathfinding != null)
        {
            newPathfinding.enableLocalAvoidance = primaryAgent.enableLocalAvoidance;
            newPathfinding.avoidanceRadius = primaryAgent.avoidanceRadius;
            newPathfinding.avoidanceStrength = primaryAgent.avoidanceStrength;
            newPathfinding.enablePathSmoothing = primaryAgent.enablePathSmoothing;
            newPathfinding.enableExperienceMap = primaryAgent.enableExperienceMap;
            newPathfinding.enableReplanning = primaryAgent.enableReplanning;
        }
    }

    void RemoveOneAgent()
    {
        if (spawnedAgents.Count == 0) return;

        int lastIndex = spawnedAgents.Count - 1;
        GameObject agent = spawnedAgents[lastIndex];
        spawnedAgents.RemoveAt(lastIndex);

        if (agent != null)
        {
            Destroy(agent);
        }
    }

    void TriggerAllAgentsPathfinding()
    {
        foreach (var agentObj in spawnedAgents)
        {
            if (agentObj == null) continue;

            var pathfinding = agentObj.GetComponent<PathfindingDemo>();
            if (pathfinding == null) continue;

            float x = Random.Range(2f, spawnAreaSize);
            float z = Random.Range(2f, spawnAreaSize);
            pathfinding.FindPathTo(new Vector3(x, 0f, z));
        }
    }

    void LateUpdate()
    {
        // Clean up null references
        spawnedAgents.RemoveAll(a => a == null);
    }

    void OnGUI()
    {
        int y = 400;
        int x = 10;
        int w = 280;

        GUI.Box(new Rect(5, y, w + 10, 220), "");
        GUI.Label(new Rect(x, y + 5, w, 20), "<b>─── MULTI-AGENT (v10) ───</b>");
        GUI.Label(new Rect(x, y + 25, w, 20), $"Agents: <b>{spawnedAgents.Count}</b> / {maxAgents}");

        if (pendingSpawns > 0)
        {
            GUI.Label(new Rect(x, y + 45, w, 20), $"<color=yellow>Spawning: {pendingSpawns} pending</color>");
        }
        else
        {
            GUI.Label(new Rect(x, y + 45, w, 20), $"Auto pathfind: {(autoPathfind ? "<color=green>ON</color>" : "<color=red>OFF</color>")}");
        }

        GUI.Label(new Rect(x, y + 65, w, 20), $"Staggered: {(staggerPathfinding ? "<color=green>ON</color>" : "<color=red>OFF</color>")}");

        // v10: Spatial hash info
        var spatialHash = PathfindingDemo.SharedSpatialHash;
        if (spatialHash != null)
        {
            GUI.Label(new Rect(x, y + 85, w, 20), $"Spatial cells: <b>{spatialHash.TotalCells}</b>");
            GUI.Label(new Rect(x, y + 105, w, 20), $"Tracked agents: <b>{spatialHash.TotalAgents}</b>");
        }
        else
        {
            GUI.Label(new Rect(x, y + 85, w, 20), "Spatial hash: <color=red>N/A</color>");
        }

        GUI.Label(new Rect(x, y + 130, w, 20), "<size=10>─── CONTROLS ───</size>");
        GUI.Label(new Rect(x, y + 145, w, 20), "<size=10>+/- : Add/remove 1 agent</size>");
        GUI.Label(new Rect(x, y + 160, w, 20), "<size=10>Shift++/- : Add/remove 10</size>");
        GUI.Label(new Rect(x, y + 175, w, 20), "<size=10>F1/F2/F3 : Spawn 10/50/100</size>");
        GUI.Label(new Rect(x, y + 190, w, 20), "<size=10>F4 : Remove all agents</size>");

        // Performance indicator
        float fps = 1f / Time.deltaTime;
        string fpsColor = fps > 55 ? "green" : (fps > 30 ? "yellow" : "red");
        GUI.Label(new Rect(x, y + 205, w, 20), $"FPS: <color={fpsColor}><b>{fps:F0}</b></color>");
    }
}