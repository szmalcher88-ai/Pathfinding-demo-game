// AIIntrospection.cs - FAZA 3: SKALA
// AI decision logging and visualization system
// Updated: Added HPAStar support

using UnityEngine;
using System.Collections.Generic;
using System.Text;

/// <summary>
/// AI Introspection - logs and explains AI decisions for debugging and analysis.
/// FAZA 3: Added HPA* algorithm support
/// </summary>
public class AIIntrospection : MonoBehaviour
{
    [Header("=== LOGGING SETTINGS ===")]
    public bool enableLogging = true;
    public bool logToConsole = false;
    public int maxHistorySize = 100;

    [Header("=== GUI SETTINGS ===")]
    public bool showIntrospectionGUI = true;
    public KeyCode toggleKey = KeyCode.I;

    // Decision history
    private List<DecisionRecord> decisionHistory = new List<DecisionRecord>();
    private static AIIntrospection instance;

    // Statistics
    private Dictionary<PathfindingAlgorithm, int> algorithmCounts = new Dictionary<PathfindingAlgorithm, int>();
    private Dictionary<PathfindingAlgorithm, float> algorithmTotalTime = new Dictionary<PathfindingAlgorithm, float>();
    private Dictionary<string, int> reasonCounts = new Dictionary<string, int>();

    /// <summary>
    /// Record of a single AI decision
    /// </summary>
    public struct DecisionRecord
    {
        public float timestamp;
        public PathfindingAlgorithm chosenAlgorithm;
        public float[] features;
        public float[] scores;
        public float executionTimeMs;
        public string reason;
        public bool pathFound;
        public int pathLength;
        public Vector2Int start;
        public Vector2Int goal;
    }

    // Singleton access
    public static AIIntrospection Instance
    {
        get
        {
            if (instance == null)
            {
                instance = FindObjectOfType<AIIntrospection>();
            }
            return instance;
        }
    }

    void Awake()
    {
        if (instance == null)
        {
            instance = this;
        }
        else if (instance != this)
        {
            Destroy(this);
            return;
        }

        InitializeStatistics();
    }

    void Update()
    {
        if (Input.GetKeyDown(toggleKey))
        {
            showIntrospectionGUI = !showIntrospectionGUI;
            Debug.Log($"AI Introspection GUI: {(showIntrospectionGUI ? "ON" : "OFF")}");
        }
    }

    void InitializeStatistics()
    {
        // Clear existing
        algorithmCounts.Clear();
        algorithmTotalTime.Clear();

        // Initialize all algorithms including HPA* (FAZA 3)
        algorithmCounts[PathfindingAlgorithm.AStar] = 0;
        algorithmCounts[PathfindingAlgorithm.BFS] = 0;
        algorithmCounts[PathfindingAlgorithm.JPS] = 0;
        algorithmCounts[PathfindingAlgorithm.HPAStar] = 0;

        algorithmTotalTime[PathfindingAlgorithm.AStar] = 0f;
        algorithmTotalTime[PathfindingAlgorithm.BFS] = 0f;
        algorithmTotalTime[PathfindingAlgorithm.JPS] = 0f;
        algorithmTotalTime[PathfindingAlgorithm.HPAStar] = 0f;
    }

    /// <summary>
    /// Log a pathfinding decision
    /// </summary>
    public void LogDecision(
        PathfindingAlgorithm chosen,
        float[] features,
        float[] scores,
        float executionTimeMs,
        bool pathFound,
        int pathLength,
        Vector2Int start,
        Vector2Int goal,
        AlgorithmSelector.Mode mode)
    {
        if (!enableLogging) return;

        string reason = GenerateReason(chosen, features, scores, mode);

        var record = new DecisionRecord
        {
            timestamp = Time.time,
            chosenAlgorithm = chosen,
            features = (float[])features.Clone(),
            scores = scores != null ? (float[])scores.Clone() : null,
            executionTimeMs = executionTimeMs,
            reason = reason,
            pathFound = pathFound,
            pathLength = pathLength,
            start = start,
            goal = goal
        };

        decisionHistory.Add(record);

        // Trim history if too large
        while (decisionHistory.Count > maxHistorySize)
        {
            decisionHistory.RemoveAt(0);
        }

        // Update statistics - ensure key exists
        if (!algorithmCounts.ContainsKey(chosen))
        {
            algorithmCounts[chosen] = 0;
            algorithmTotalTime[chosen] = 0f;
        }

        algorithmCounts[chosen]++;
        algorithmTotalTime[chosen] += executionTimeMs;

        if (!reasonCounts.ContainsKey(reason))
        {
            reasonCounts[reason] = 0;
        }
        reasonCounts[reason]++;

        // Console log if enabled
        if (logToConsole)
        {
            Debug.Log($"[AI] {chosen} selected: {reason} ({executionTimeMs:F3}ms, path={pathLength})");
        }
    }

    /// <summary>
    /// Generate human-readable reason for algorithm selection
    /// </summary>
    private string GenerateReason(
        PathfindingAlgorithm chosen,
        float[] features,
        float[] scores,
        AlgorithmSelector.Mode mode)
    {
        if (features == null || features.Length < 3)
        {
            return "Unknown (no features)";
        }

        float density = features[0];
        float distance = features[1];
        float openness = features[2];
        float experience = features.Length > 3 ? features[3] : 0.5f;

        if (mode == AlgorithmSelector.Mode.Manual)
        {
            return "Manual selection";
        }

        if (mode == AlgorithmSelector.Mode.LinUCB)
        {
            if (scores != null && scores.Length >= 3)
            {
                float maxScore = Mathf.Max(scores[0], Mathf.Max(scores[1], scores[2]));
                if (scores.Length >= 4)
                {
                    maxScore = Mathf.Max(maxScore, scores[3]);
                }
                float minScore = Mathf.Min(scores[0], Mathf.Min(scores[1], scores[2]));
                if (scores.Length >= 4)
                {
                    minScore = Mathf.Min(minScore, scores[3]);
                }
                float margin = maxScore - minScore;

                if (margin < 0.1f)
                {
                    return $"LinUCB: Exploring (scores similar)";
                }
                else
                {
                    return $"LinUCB: Exploiting (score={maxScore:F2})";
                }
            }
            return "LinUCB selection";
        }

        // Rule-based explanations
        switch (chosen)
        {
            case PathfindingAlgorithm.HPAStar:
                if (distance > 0.3f)
                    return $"HPA*: Long distance ({distance:F2}) benefits from hierarchy";
                return $"HPA*: Selected for multi-cluster path";

            case PathfindingAlgorithm.JPS:
                if (openness > 0.6f && density < 0.2f)
                    return $"JPS: Very open map (open={openness:F2}, dense={density:F2})";
                if (openness > 0.5f)
                    return $"JPS: Open space favors jumps (open={openness:F2})";
                return $"JPS: Default for open areas";

            case PathfindingAlgorithm.AStar:
                if (density > 0.3f)
                    return $"A*: Dense obstacles need heuristic (dense={density:F2})";
                if (density >= 0.2f)
                    return $"A*: Medium density (dense={density:F2})";
                if (experience > 0.6f)
                    return $"A*: High experience cost (exp={experience:F2})";
                return $"A*: Balanced choice";

            case PathfindingAlgorithm.BFS:
                if (distance < 0.15f)
                    return $"BFS: Short path (dist={distance:F2})";
                return $"BFS: Low overhead path";

            default:
                return "Unknown reason";
        }
    }

    /// <summary>
    /// Get the last N decisions
    /// </summary>
    public List<DecisionRecord> GetRecentDecisions(int count)
    {
        int startIndex = Mathf.Max(0, decisionHistory.Count - count);
        return decisionHistory.GetRange(startIndex, decisionHistory.Count - startIndex);
    }

    /// <summary>
    /// Get statistics summary
    /// </summary>
    public string GetStatisticsSummary()
    {
        StringBuilder sb = new StringBuilder();

        int total = 0;
        foreach (var count in algorithmCounts.Values)
        {
            total += count;
        }

        if (total == 0)
        {
            return "No decisions recorded yet.";
        }

        sb.AppendLine($"Total Decisions: {total}");
        sb.AppendLine();

        foreach (var algo in algorithmCounts.Keys)
        {
            int count = algorithmCounts[algo];
            if (count == 0) continue;

            float pct = 100f * count / total;
            float avgTime = algorithmTotalTime.ContainsKey(algo) && count > 0
                ? algorithmTotalTime[algo] / count
                : 0f;
            sb.AppendLine($"{algo}: {count} ({pct:F1}%) avg={avgTime:F3}ms");
        }

        return sb.ToString();
    }

    /// <summary>
    /// Get top reasons
    /// </summary>
    public List<KeyValuePair<string, int>> GetTopReasons(int count)
    {
        var sorted = new List<KeyValuePair<string, int>>(reasonCounts);
        sorted.Sort((a, b) => b.Value.CompareTo(a.Value));
        return sorted.GetRange(0, Mathf.Min(count, sorted.Count));
    }

    /// <summary>
    /// Export decision history to CSV format
    /// </summary>
    public string ExportToCSV()
    {
        StringBuilder csv = new StringBuilder();
        csv.AppendLine("Timestamp,Algorithm,Density,Distance,Openness,Experience,TimeMs,PathFound,PathLength,Reason");

        foreach (var record in decisionHistory)
        {
            string features = record.features != null && record.features.Length >= 3
                ? $"{record.features[0]:F3},{record.features[1]:F3},{record.features[2]:F3}"
                : ",,";

            string experience = record.features != null && record.features.Length > 3
                ? $"{record.features[3]:F3}"
                : "";

            csv.AppendLine($"{record.timestamp:F2},{record.chosenAlgorithm},{features},{experience}," +
                          $"{record.executionTimeMs:F3},{record.pathFound},{record.pathLength},\"{record.reason}\"");
        }

        return csv.ToString();
    }

    /// <summary>
    /// Clear all history and statistics
    /// </summary>
    public void ClearHistory()
    {
        decisionHistory.Clear();
        reasonCounts.Clear();
        InitializeStatistics();
        Debug.Log("[AI Introspection] History cleared");
    }

    // ===== GUI =====

    void OnGUI()
    {
        if (!showIntrospectionGUI) return;

        int x = Screen.width - 380;
        int y = 10;
        int w = 370;
        int h = 450;

        GUI.Box(new Rect(x - 5, y - 5, w + 10, h + 10), "");

        GUILayout.BeginArea(new Rect(x, y, w, h));

        GUILayout.Label("<size=14><b>AI INTROSPECTION</b></size> (I to toggle)");
        GUILayout.Space(5);

        // Statistics
        GUILayout.Label("<b>─── STATISTICS ───</b>");
        GUILayout.Label(GetStatisticsSummary());

        GUILayout.Space(10);

        // Recent decisions
        GUILayout.Label("<b>─── RECENT DECISIONS ───</b>");

        var recent = GetRecentDecisions(5);
        foreach (var record in recent)
        {
            string status = record.pathFound ? "<color=green>✓</color>" : "<color=red>✗</color>";
            string algoName = record.chosenAlgorithm.ToString();
            if (record.chosenAlgorithm == PathfindingAlgorithm.HPAStar)
            {
                algoName = "<color=magenta>HPA*</color>";
            }
            GUILayout.Label($"{status} {algoName}: {record.reason}");
        }

        GUILayout.Space(10);

        // Top reasons
        GUILayout.Label("<b>─── TOP REASONS ───</b>");
        var topReasons = GetTopReasons(3);
        foreach (var reason in topReasons)
        {
            GUILayout.Label($"  {reason.Value}x: {reason.Key}");
        }

        GUILayout.Space(10);

        // Controls
        GUILayout.Label("<b>─── CONTROLS ───</b>");

        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Clear History"))
        {
            ClearHistory();
        }
        if (GUILayout.Button("Copy CSV"))
        {
            GUIUtility.systemCopyBuffer = ExportToCSV();
            Debug.Log("[AI Introspection] CSV copied to clipboard");
        }
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        enableLogging = GUILayout.Toggle(enableLogging, "Enable Logging");
        logToConsole = GUILayout.Toggle(logToConsole, "Log to Console");
        GUILayout.EndHorizontal();

        GUILayout.EndArea();
    }
}