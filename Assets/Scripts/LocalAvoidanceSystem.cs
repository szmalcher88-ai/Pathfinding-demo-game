// LocalAvoidanceSystem.cs - v10 OPTIMIZED
// RVO with zero per-frame allocations

using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Wrapper using struct to avoid allocations
/// </summary>
public struct AvoidanceAgentData : IAvoidanceAgent
{
    public Vector3 Position { get; set; }
    public Vector3 Velocity { get; set; }
    public float Radius { get; set; }

    public AvoidanceAgentData(Vector3 pos, Vector3 vel, float radius)
    {
        Position = pos;
        Velocity = vel;
        Radius = radius;
    }
}

/// <summary>
/// Wrapper class (for backward compatibility)
/// </summary>
public class AvoidanceAgentWrapper : IAvoidanceAgent
{
    private PathfindingDemo agent;

    public AvoidanceAgentWrapper(PathfindingDemo agent)
    {
        this.agent = agent;
    }

    public Vector3 Position => agent.Position;
    public Vector3 Velocity => agent.CurrentVelocity;
    public float Radius => agent.AgentRadius;
}

/// <summary>
/// Local Avoidance System - v10 OPTIMIZED
/// Zero allocations using cached lists and spatial hashing.
/// </summary>
public class LocalAvoidanceSystem
{
    private float detectionRadius;
    private float avoidanceStrength;
    private float agentRadius;

    private const float TIME_HORIZON = 2f;
    private const float MIN_DISTANCE = 0.1f;
    private const float RESPONSIBILITY = 0.5f;

    // v10: Cached data to avoid allocations
    private List<AvoidanceAgentData> cachedAgentData;
    private static readonly Vector3[] CachedDirections = new Vector3[]
    {
        Vector3.forward,
        Vector3.back,
        Vector3.left,
        Vector3.right,
        (Vector3.forward + Vector3.right).normalized,
        (Vector3.forward + Vector3.left).normalized,
        (Vector3.back + Vector3.right).normalized,
        (Vector3.back + Vector3.left).normalized
    };

    public LocalAvoidanceSystem(float detectionRadius, float avoidanceStrength, float agentRadius)
    {
        this.detectionRadius = detectionRadius;
        this.avoidanceStrength = avoidanceStrength;
        this.agentRadius = agentRadius;
        cachedAgentData = new List<AvoidanceAgentData>(32);
    }

    public void UpdateParameters(float newDetectionRadius, float newAvoidanceStrength, float newAgentRadius)
    {
        this.detectionRadius = newDetectionRadius;
        this.avoidanceStrength = newAvoidanceStrength;
        this.agentRadius = newAgentRadius;
    }

    /// <summary>
    /// v10: Calculate safe velocity using cached neighbor list from SpatialHashGrid
    /// </summary>
    public Vector3 CalculateSafeVelocity(
        Vector3 position,
        Vector3 desiredVelocity,
        List<PathfindingDemo> neighbors,
        PathfindingDemo self)
    {
        if (neighbors == null || neighbors.Count == 0)
        {
            return desiredVelocity;
        }

        // Convert to agent data (no allocations - reuse list)
        cachedAgentData.Clear();
        for (int i = 0; i < neighbors.Count; i++)
        {
            var neighbor = neighbors[i];
            if (neighbor == null || neighbor == self) continue;

            cachedAgentData.Add(new AvoidanceAgentData(
                neighbor.Position,
                neighbor.CurrentVelocity,
                neighbor.AgentRadius
            ));
        }

        return CalculateSafeVelocityInternal(position, desiredVelocity, cachedAgentData);
    }

    /// <summary>
    /// Original interface for backward compatibility
    /// </summary>
    public Vector3 CalculateSafeVelocity(Vector3 position, Vector3 desiredVelocity, List<IAvoidanceAgent> neighbors)
    {
        if (neighbors == null || neighbors.Count == 0)
        {
            return desiredVelocity;
        }

        cachedAgentData.Clear();
        for (int i = 0; i < neighbors.Count; i++)
        {
            var neighbor = neighbors[i];
            if (neighbor == null) continue;

            cachedAgentData.Add(new AvoidanceAgentData(
                neighbor.Position,
                neighbor.Velocity,
                neighbor.Radius
            ));
        }

        return CalculateSafeVelocityInternal(position, desiredVelocity, cachedAgentData);
    }

    private Vector3 CalculateSafeVelocityInternal(Vector3 position, Vector3 desiredVelocity, List<AvoidanceAgentData> neighbors)
    {
        Vector3 avoidanceForce = Vector3.zero;
        int activeAvoidances = 0;

        for (int i = 0; i < neighbors.Count; i++)
        {
            Vector3 avoidance = CalculateAvoidanceForce(position, desiredVelocity, neighbors[i]);

            if (avoidance.sqrMagnitude > MIN_DISTANCE * MIN_DISTANCE)
            {
                avoidanceForce += avoidance;
                activeAvoidances++;
            }
        }

        if (activeAvoidances > 1)
        {
            avoidanceForce /= Mathf.Sqrt(activeAvoidances);
        }

        Vector3 safeVelocity = desiredVelocity + avoidanceForce * avoidanceStrength;

        float originalSpeed = desiredVelocity.magnitude;
        if (safeVelocity.magnitude > originalSpeed && originalSpeed > MIN_DISTANCE)
        {
            safeVelocity = safeVelocity.normalized * originalSpeed;
        }

        if (originalSpeed > MIN_DISTANCE && safeVelocity.magnitude < MIN_DISTANCE)
        {
            safeVelocity = FindAlternativeDirection(position, desiredVelocity, neighbors) * originalSpeed * 0.5f;
        }

        return safeVelocity;
    }

    private Vector3 CalculateAvoidanceForce(Vector3 position, Vector3 velocity, AvoidanceAgentData neighbor)
    {
        Vector3 relativePosition = neighbor.Position - position;
        relativePosition.y = 0;

        float distance = relativePosition.magnitude;

        if (distance < MIN_DISTANCE)
        {
            return new Vector3(
                Random.Range(-1f, 1f),
                0,
                Random.Range(-1f, 1f)
            ).normalized * avoidanceStrength * 3f;
        }

        float combinedRadius = agentRadius + neighbor.Radius;

        if (distance < combinedRadius)
        {
            float overlap = combinedRadius - distance;
            Vector3 pushDir = -relativePosition.normalized;
            return pushDir * overlap * avoidanceStrength * 2f;
        }

        Vector3 relativeVelocity = velocity - neighbor.Velocity;
        float ttc = TimeToCollision(relativePosition, relativeVelocity, combinedRadius);

        if (ttc < 0 || ttc > TIME_HORIZON)
        {
            return Vector3.zero;
        }

        Vector3 avoidanceDir = Vector3.Cross(relativePosition, Vector3.up).normalized;

        if (velocity.sqrMagnitude > MIN_DISTANCE)
        {
            float dotRight = Vector3.Dot(velocity.normalized, avoidanceDir);
            if (dotRight < 0)
            {
                avoidanceDir = -avoidanceDir;
            }
        }

        float urgency = 1f - (ttc / TIME_HORIZON);
        urgency = Mathf.Clamp01(urgency);
        urgency = urgency * urgency;

        float distanceFactor = 1f - Mathf.Clamp01((distance - combinedRadius) / detectionRadius);
        float forceMagnitude = urgency * distanceFactor * RESPONSIBILITY;

        return avoidanceDir * forceMagnitude;
    }

    private float TimeToCollision(Vector3 relativePosition, Vector3 relativeVelocity, float combinedRadius)
    {
        float a = Vector3.Dot(relativeVelocity, relativeVelocity);

        if (a < MIN_DISTANCE * MIN_DISTANCE)
        {
            if (relativePosition.magnitude < combinedRadius)
            {
                return 0f;
            }
            return -1f;
        }

        float b = 2f * Vector3.Dot(relativePosition, relativeVelocity);
        float c = Vector3.Dot(relativePosition, relativePosition) - combinedRadius * combinedRadius;

        float discriminant = b * b - 4f * a * c;

        if (discriminant < 0)
        {
            return -1f;
        }

        float sqrtDiscriminant = Mathf.Sqrt(discriminant);
        float t1 = (-b - sqrtDiscriminant) / (2f * a);
        float t2 = (-b + sqrtDiscriminant) / (2f * a);

        if (t1 > 0) return t1;
        if (t2 > 0) return t2;

        return -1f;
    }

    private Vector3 FindAlternativeDirection(Vector3 position, Vector3 desiredVelocity, List<AvoidanceAgentData> neighbors)
    {
        Vector3 bestDir = desiredVelocity.normalized;
        float bestScore = float.MinValue;

        for (int d = 0; d < CachedDirections.Length; d++)
        {
            Vector3 dir = CachedDirections[d];
            float score = 0f;

            score += Vector3.Dot(dir, desiredVelocity.normalized) * 2f;

            for (int i = 0; i < neighbors.Count; i++)
            {
                Vector3 toNeighbor = (neighbors[i].Position - position).normalized;
                float alignment = Vector3.Dot(dir, toNeighbor);
                score -= alignment * 3f;
            }

            if (score > bestScore)
            {
                bestScore = score;
                bestDir = dir;
            }
        }

        return bestDir;
    }
}