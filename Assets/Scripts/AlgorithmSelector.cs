// AlgorithmSelector.cs - v10 OPTIMIZED
// LinUCB with cached feature arrays

using UnityEngine;

public enum PathfindingAlgorithm
{
    AStar,
    BFS,
    JPS,
    HPAStar
}

/// <summary>
/// Adaptive algorithm selector using LinUCB (contextual bandit).
/// v10: Cached arrays to eliminate allocations.
/// </summary>
public class AlgorithmSelector
{
    public enum Mode { Manual, RuleBased, LinUCB }

    public Mode CurrentMode { get; set; } = Mode.RuleBased;
    public PathfindingAlgorithm ManualSelection { get; set; } = PathfindingAlgorithm.AStar;

    // Statistics
    public int AStarSelections { get; private set; }
    public int BFSSelections { get; private set; }
    public int JPSSelections { get; private set; }
    public int HPAStarSelections { get; private set; }
    public float TotalReward { get; private set; }

    // LinUCB parameters
    private const int FeatureDim = 4;
    private const int NumAlgorithms = 4;

    private float[][,] A;
    private float[][] b;
    private float[][,] A_inv_cached;
    private float alpha = 1.0f;

    // v10: Cached arrays to avoid allocations
    private float[] lastScores = new float[NumAlgorithms];
    private float[] paddedFeaturesCache = new float[FeatureDim];
    private float[] thetaCache = new float[FeatureDim];
    private float[] tempVectorCache = new float[FeatureDim];
    private float[] ainvXCache = new float[FeatureDim];

    public float[] LastScores => lastScores;

    // HPA* settings
    public bool HPAStarAvailable { get; set; } = false;
    public float HPAStarDistanceThreshold { get; set; } = 0.3f;

    public AlgorithmSelector()
    {
        InitializeLinUCB();
    }

    private void InitializeLinUCB()
    {
        A = new float[NumAlgorithms][,];
        b = new float[NumAlgorithms][];
        A_inv_cached = new float[NumAlgorithms][,];

        for (int i = 0; i < NumAlgorithms; i++)
        {
            A[i] = CreateIdentity(FeatureDim);
            b[i] = new float[FeatureDim];
            A_inv_cached[i] = CreateIdentity(FeatureDim);
        }
    }

    public PathfindingAlgorithm Select(float[] features)
    {
        // v10: Use cached array for padding
        EnsureFeatureSizeInto(features, paddedFeaturesCache);

        PathfindingAlgorithm selected;

        switch (CurrentMode)
        {
            case Mode.Manual:
                selected = ManualSelection;
                ClearScores();
                break;
            case Mode.RuleBased:
                selected = SelectRuleBased(paddedFeaturesCache);
                ClearScores();
                break;
            case Mode.LinUCB:
                selected = SelectLinUCB(paddedFeaturesCache);
                break;
            default:
                selected = PathfindingAlgorithm.AStar;
                break;
        }

        TrackSelection(selected);
        return selected;
    }

    private void ClearScores()
    {
        for (int i = 0; i < NumAlgorithms; i++)
        {
            lastScores[i] = 0f;
        }
    }

    private void TrackSelection(PathfindingAlgorithm selected)
    {
        switch (selected)
        {
            case PathfindingAlgorithm.AStar: AStarSelections++; break;
            case PathfindingAlgorithm.BFS: BFSSelections++; break;
            case PathfindingAlgorithm.JPS: JPSSelections++; break;
            case PathfindingAlgorithm.HPAStar: HPAStarSelections++; break;
        }
    }

    /// <summary>
    /// v10: Fill existing array instead of allocating new one
    /// </summary>
    private void EnsureFeatureSizeInto(float[] features, float[] output)
    {
        // Clear output
        for (int i = 0; i < FeatureDim; i++)
        {
            output[i] = 0.5f; // Default value
        }

        // Copy available features
        if (features != null)
        {
            int copyCount = Mathf.Min(features.Length, FeatureDim);
            for (int i = 0; i < copyCount; i++)
            {
                output[i] = features[i];
            }
        }
    }

    private PathfindingAlgorithm SelectRuleBased(float[] features)
    {
        float obstacleDensity = features[0];
        float normalizedDistance = features[1];
        float openSpaceRatio = features[2];
        float experienceCost = features[3];

        // HPA* for long distances
        if (HPAStarAvailable && normalizedDistance > HPAStarDistanceThreshold)
        {
            if (obstacleDensity < 0.4f)
            {
                return PathfindingAlgorithm.HPAStar;
            }
        }

        // High experience cost - use A* for reliability
        if (experienceCost > 0.7f)
        {
            return PathfindingAlgorithm.AStar;
        }

        // Open map with long distance
        if (openSpaceRatio > 0.5f && obstacleDensity < 0.2f && normalizedDistance > 0.3f)
        {
            if (HPAStarAvailable && normalizedDistance > HPAStarDistanceThreshold)
            {
                return PathfindingAlgorithm.HPAStar;
            }
            return PathfindingAlgorithm.JPS;
        }

        // Medium density
        if (obstacleDensity >= 0.2f && obstacleDensity < 0.4f)
        {
            return PathfindingAlgorithm.AStar;
        }

        // Short distance
        if (normalizedDistance < 0.15f)
        {
            return PathfindingAlgorithm.BFS;
        }

        // Very open
        if (openSpaceRatio > 0.6f)
        {
            return PathfindingAlgorithm.JPS;
        }

        // Dense
        if (obstacleDensity > 0.3f)
        {
            return PathfindingAlgorithm.AStar;
        }

        // Low experience cost + open
        if (experienceCost < 0.3f && openSpaceRatio > 0.4f)
        {
            return PathfindingAlgorithm.JPS;
        }

        return PathfindingAlgorithm.JPS;
    }

    private PathfindingAlgorithm SelectLinUCB(float[] x)
    {
        float bestScore = float.MinValue;
        PathfindingAlgorithm bestAlgo = PathfindingAlgorithm.AStar;

        int algorithmsToConsider = HPAStarAvailable ? NumAlgorithms : NumAlgorithms - 1;

        for (int algoIdx = 0; algoIdx < algorithmsToConsider; algoIdx++)
        {
            float score = CalculateUCB_Optimized(algoIdx, x);
            lastScores[algoIdx] = score;

            if (score > bestScore)
            {
                bestScore = score;
                bestAlgo = (PathfindingAlgorithm)algoIdx;
            }
        }

        if (!HPAStarAvailable)
        {
            lastScores[NumAlgorithms - 1] = 0f;
        }

        return bestAlgo;
    }

    /// <summary>
    /// v10: Optimized UCB calculation with cached arrays
    /// </summary>
    private float CalculateUCB_Optimized(int algoIdx, float[] x)
    {
        float[,] A_inv = A_inv_cached[algoIdx];
        float[] b_vector = b[algoIdx];

        // theta = A_inv * b (use cached arrays)
        MultiplyMatrixVectorInto(A_inv, b_vector, thetaCache);

        // exploitation = theta · x
        float exploitation = DotProduct(thetaCache, x);

        // temp = A_inv * x
        MultiplyMatrixVectorInto(A_inv, x, tempVectorCache);

        // exploration = alpha * sqrt(x · temp)
        float xTAinvX = DotProduct(x, tempVectorCache);
        float exploration = alpha * Mathf.Sqrt(Mathf.Max(0, xTAinvX));

        return exploitation + exploration;
    }

    public void Update(PathfindingAlgorithm algo, float[] features, float reward)
    {
        TotalReward += reward;

        if (CurrentMode != Mode.LinUCB) return;

        EnsureFeatureSizeInto(features, paddedFeaturesCache);
        int algoIdx = (int)algo;

        if (algoIdx >= NumAlgorithms) return;

        // A_inv * x
        MultiplyMatrixVectorInto(A_inv_cached[algoIdx], paddedFeaturesCache, ainvXCache);

        // denom = 1 + x^T * A_inv * x
        float denom = 1f + DotProduct(paddedFeaturesCache, ainvXCache);

        if (Mathf.Abs(denom) < 1e-8f) return;

        // Sherman-Morrison update for A_inv
        for (int i = 0; i < FeatureDim; i++)
        {
            for (int j = 0; j < FeatureDim; j++)
            {
                A_inv_cached[algoIdx][i, j] -= (ainvXCache[i] * ainvXCache[j]) / denom;
                A[algoIdx][i, j] += paddedFeaturesCache[i] * paddedFeaturesCache[j];
            }
        }

        // Update b
        for (int i = 0; i < FeatureDim; i++)
        {
            b[algoIdx][i] += reward * paddedFeaturesCache[i];
        }
    }

    public void ResetStatistics()
    {
        AStarSelections = 0;
        BFSSelections = 0;
        JPSSelections = 0;
        HPAStarSelections = 0;
        TotalReward = 0;
        InitializeLinUCB();
    }

    private float[,] CreateIdentity(int size)
    {
        float[,] m = new float[size, size];
        for (int i = 0; i < size; i++) m[i, i] = 1f;
        return m;
    }

    private float DotProduct(float[] a, float[] b)
    {
        float sum = 0;
        for (int i = 0; i < FeatureDim; i++)
        {
            sum += a[i] * b[i];
        }
        return sum;
    }

    /// <summary>
    /// v10: Multiply matrix by vector into existing array
    /// </summary>
    private void MultiplyMatrixVectorInto(float[,] m, float[] v, float[] result)
    {
        for (int i = 0; i < FeatureDim; i++)
        {
            result[i] = 0f;
            for (int j = 0; j < FeatureDim; j++)
            {
                result[i] += m[i, j] * v[j];
            }
        }
    }
}