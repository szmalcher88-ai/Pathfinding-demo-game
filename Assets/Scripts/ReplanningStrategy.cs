// ReplanningStrategy.cs - FAZA 2: UCZENIE
// Intelligent path replanning system

using UnityEngine;
using System.Collections.Generic;

/// <summary>
/// Replanning Strategy - determines when and how to recalculate paths.
/// Supports periodic, event-driven, and hybrid replanning.
/// </summary>
public class ReplanningStrategy
{
    public enum Mode
    {
        None,           // Never replan automatically
        Periodic,       // Replan at fixed intervals
        EventDriven,    // Replan only when path is blocked
        Hybrid,         // Combination of periodic + event-driven
        Adaptive        // Smart replanning based on conditions
    }

    public enum ReplanReason
    {
        Periodic,
        PathBlocked,
        GoalChanged,
        AgentStuck,
        HighTrafficArea,
        ExperienceCostChanged
    }

    // Configuration
    public Mode CurrentMode { get; set; } = Mode.Hybrid;
    public float PeriodicInterval { get; set; } = 3.0f;
    public float MinReplanInterval { get; set; } = 0.5f;
    public int MaxReplanAttemptsPerSecond { get; set; } = 5;

    // State
    private float lastReplanTime;
    private float lastPeriodicCheck;
    private int replanAttemptsThisSecond;
    private float secondStartTime;

    // Path state
    private List<Vector3> currentPath;
    private Vector3 currentGoal;
    private int currentPathIndex;
    private bool pathBlocked;

    // Statistics
    public int TotalReplans { get; private set; }
    public int BlockedReplans { get; private set; }
    public int PeriodicReplans { get; private set; }
    public int AdaptiveReplans { get; private set; }

    // Events
    public System.Action<ReplanReason> OnReplanRequested;

    public ReplanningStrategy()
    {
        Reset();
    }

    /// <summary>
    /// Reset replanning state and statistics
    /// </summary>
    public void Reset()
    {
        lastReplanTime = 0f;
        lastPeriodicCheck = 0f;
        replanAttemptsThisSecond = 0;
        secondStartTime = 0f;
        currentPath = null;
        currentGoal = Vector3.zero;
        currentPathIndex = 0;
        pathBlocked = false;

        // Reset all statistics
        TotalReplans = 0;
        BlockedReplans = 0;
        PeriodicReplans = 0;
        AdaptiveReplans = 0;
    }

    /// <summary>
    /// Set the current path being followed
    /// </summary>
    public void SetCurrentPath(List<Vector3> path, Vector3 goal)
    {
        currentPath = path;
        currentGoal = goal;
        currentPathIndex = 0;
        pathBlocked = false;
    }

    /// <summary>
    /// Update path progress (call when reaching waypoint)
    /// </summary>
    public void UpdateProgress(int waypointIndex)
    {
        currentPathIndex = waypointIndex;
    }

    /// <summary>
    /// Check if replanning should occur
    /// </summary>
    public bool ShouldReplan(Vector3 agentPosition, IPathfindingGrid grid, ExperienceMap experienceMap = null)
    {
        // Rate limiting
        if (Time.time - secondStartTime >= 1f)
        {
            secondStartTime = Time.time;
            replanAttemptsThisSecond = 0;
        }

        if (replanAttemptsThisSecond >= MaxReplanAttemptsPerSecond)
        {
            return false;
        }

        // Minimum interval check
        if (Time.time - lastReplanTime < MinReplanInterval)
        {
            return false;
        }

        ReplanReason? reason = null;

        switch (CurrentMode)
        {
            case Mode.None:
                return false;

            case Mode.Periodic:
                reason = CheckPeriodic();
                break;

            case Mode.EventDriven:
                reason = CheckEventDriven(agentPosition, grid);
                break;

            case Mode.Hybrid:
                reason = CheckHybrid(agentPosition, grid);
                break;

            case Mode.Adaptive:
                reason = CheckAdaptive(agentPosition, grid, experienceMap);
                break;
        }

        if (reason.HasValue)
        {
            TriggerReplan(reason.Value);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Notify that path is blocked at specific position
    /// </summary>
    public void NotifyPathBlocked(Vector3 blockedPosition)
    {
        pathBlocked = true;
    }

    /// <summary>
    /// Notify that goal has changed
    /// </summary>
    public bool NotifyGoalChanged(Vector3 newGoal)
    {
        if (Vector3.Distance(currentGoal, newGoal) > 0.5f)
        {
            currentGoal = newGoal;
            TriggerReplan(ReplanReason.GoalChanged);
            return true;
        }
        return false;
    }

    /// <summary>
    /// Check if agent appears stuck
    /// </summary>
    public bool CheckIfStuck(Vector3 currentPosition, Vector3 previousPosition, float deltaTime)
    {
        if (currentPath == null || currentPath.Count == 0)
            return false;

        float expectedSpeed = 5f;
        float actualDistance = Vector3.Distance(currentPosition, previousPosition);
        float expectedDistance = expectedSpeed * deltaTime * 0.5f;

        if (actualDistance < expectedDistance && deltaTime > 0.5f)
        {
            TriggerReplan(ReplanReason.AgentStuck);
            return true;
        }

        return false;
    }

    // ===== PRIVATE CHECK METHODS =====

    private ReplanReason? CheckPeriodic()
    {
        if (Time.time - lastPeriodicCheck >= PeriodicInterval)
        {
            lastPeriodicCheck = Time.time;
            return ReplanReason.Periodic;
        }
        return null;
    }

    private ReplanReason? CheckEventDriven(Vector3 agentPosition, IPathfindingGrid grid)
    {
        if (pathBlocked)
        {
            pathBlocked = false;
            return ReplanReason.PathBlocked;
        }

        if (currentPath != null && currentPathIndex < currentPath.Count)
        {
            Vector3 nextWaypoint = currentPath[currentPathIndex];
            if (IsPathSegmentBlocked(agentPosition, nextWaypoint, grid))
            {
                return ReplanReason.PathBlocked;
            }
        }

        return null;
    }

    private ReplanReason? CheckHybrid(Vector3 agentPosition, IPathfindingGrid grid)
    {
        var eventReason = CheckEventDriven(agentPosition, grid);
        if (eventReason.HasValue)
            return eventReason;

        return CheckPeriodic();
    }

    private ReplanReason? CheckAdaptive(Vector3 agentPosition, IPathfindingGrid grid, ExperienceMap experienceMap)
    {
        var eventReason = CheckEventDriven(agentPosition, grid);
        if (eventReason.HasValue)
            return eventReason;

        if (experienceMap != null && currentPath != null && currentPathIndex < currentPath.Count - 1)
        {
            float averageCostAhead = 0f;
            int samplesAhead = Mathf.Min(5, currentPath.Count - currentPathIndex - 1);

            for (int i = 0; i < samplesAhead; i++)
            {
                Vector3 waypoint = currentPath[currentPathIndex + i + 1];
                Vector2Int gridPos = new Vector2Int(
                    Mathf.RoundToInt(waypoint.x),
                    Mathf.RoundToInt(waypoint.z)
                );
                averageCostAhead += experienceMap.GetCost(gridPos);
            }

            averageCostAhead /= samplesAhead;

            if (averageCostAhead > 2.5f)
            {
                return ReplanReason.HighTrafficArea;
            }
        }

        float adaptiveInterval = PeriodicInterval;
        if (currentPath != null && currentPathIndex > currentPath.Count / 2)
        {
            adaptiveInterval *= 1.5f;
        }

        if (Time.time - lastPeriodicCheck >= adaptiveInterval)
        {
            lastPeriodicCheck = Time.time;
            return ReplanReason.Periodic;
        }

        return null;
    }

    private bool IsPathSegmentBlocked(Vector3 from, Vector3 to, IPathfindingGrid grid)
    {
        Vector2Int fromGrid = new Vector2Int(Mathf.RoundToInt(from.x), Mathf.RoundToInt(from.z));
        Vector2Int toGrid = new Vector2Int(Mathf.RoundToInt(to.x), Mathf.RoundToInt(to.z));

        int steps = Mathf.Max(Mathf.Abs(toGrid.x - fromGrid.x), Mathf.Abs(toGrid.y - fromGrid.y));

        for (int i = 1; i <= steps; i++)
        {
            float t = (float)i / steps;
            int x = Mathf.RoundToInt(Mathf.Lerp(fromGrid.x, toGrid.x, t));
            int y = Mathf.RoundToInt(Mathf.Lerp(fromGrid.y, toGrid.y, t));

            if (!grid.IsWalkable(new Vector2Int(x, y)))
            {
                return true;
            }
        }

        return false;
    }

    private void TriggerReplan(ReplanReason reason)
    {
        lastReplanTime = Time.time;
        replanAttemptsThisSecond++;
        TotalReplans++;

        switch (reason)
        {
            case ReplanReason.PathBlocked:
                BlockedReplans++;
                break;
            case ReplanReason.Periodic:
                PeriodicReplans++;
                break;
            case ReplanReason.GoalChanged:
                // Only TotalReplans is incremented
                break;
            case ReplanReason.HighTrafficArea:
            case ReplanReason.AgentStuck:
            case ReplanReason.ExperienceCostChanged:
                AdaptiveReplans++;
                break;
        }

        OnReplanRequested?.Invoke(reason);
    }

    /// <summary>
    /// Get statistics string
    /// </summary>
    public string GetStatistics()
    {
        return $"Replans: {TotalReplans} (Blocked: {BlockedReplans}, Periodic: {PeriodicReplans}, Adaptive: {AdaptiveReplans})";
    }
}