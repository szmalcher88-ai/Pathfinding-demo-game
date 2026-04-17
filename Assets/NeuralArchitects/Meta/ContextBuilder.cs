// ContextBuilder.cs - Phase 2: LinUCB Meta-Controller
// Builds the 6D context vector from grid state, metrics, and experience map.
// Zero-allocation after construction — all arrays are pre-allocated.

using System.Runtime.CompilerServices;

namespace NeuralArchitects
{
    /// <summary>
    /// Builds context feature vectors for the LinUCB meta-controller.
    /// Extracts 6 features: obstacleDensity, normalizedDistance, openSpaceRatio,
    /// verticalDistance, experienceCost, congestionIndex.
    /// All computation is zero-allocation (uses pre-allocated arrays).
    /// </summary>
    public class ContextBuilder
    {
        // ===== REFERENCES =====

        private SharedGrid _grid;
        private MetricsCollector _metrics;
        private IExperienceMap _experienceMap;

        // ===== CACHED VALUES =====

        private float _maxDistance;
        private int _maxLayers;

        // ===== CONSTRUCTOR =====

        /// <summary>
        /// Create a context builder for the given grid.
        /// Metrics and experience map can be set later.
        /// </summary>
        public ContextBuilder(SharedGrid grid)
        {
            _grid = grid;
            _maxDistance = grid.Width + grid.Height;
            _maxLayers = grid.LayerCount > 1 ? grid.LayerCount - 1 : 1;
        }

        /// <summary>
        /// Set the metrics collector reference.
        /// </summary>
        public void SetMetrics(MetricsCollector metrics)
        {
            _metrics = metrics;
        }

        /// <summary>
        /// Set the experience map reference.
        /// </summary>
        public void SetExperienceMap(IExperienceMap experienceMap)
        {
            _experienceMap = experienceMap;
        }

        /// <summary>
        /// Update grid reference (e.g. after grid regeneration).
        /// </summary>
        public void SetGrid(SharedGrid grid)
        {
            _grid = grid;
            _maxDistance = grid.Width + grid.Height;
            _maxLayers = grid.LayerCount > 1 ? grid.LayerCount - 1 : 1;
        }

        // ===== FEATURE EXTRACTION =====

        /// <summary>
        /// Build the 6D context vector for a path request. Fills the provided array.
        /// features[0] = obstacleDensity (0-1)
        /// features[1] = normalizedDistance (0-1)
        /// features[2] = openSpaceRatio (0-1)
        /// features[3] = verticalDistance (0-1)
        /// features[4] = experienceCost (0-1, normalized)
        /// features[5] = congestionIndex (0-1)
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void BuildContext(GridCoord start, GridCoord goal, float[] features)
        {
            // Feature 0: Local obstacle density around start (radius 5)
            features[0] = _grid.GetLocalObstacleDensity(start, 5);

            // Feature 1: Normalized Manhattan distance
            int manhattan = GridCoord.Manhattan(start, goal);
            features[1] = _maxDistance > 0f ? (float)manhattan / _maxDistance : 0f;

            // Feature 2: Open space ratio (1 - obstacle density)
            // Sample both start and goal areas, take average
            float goalDensity = _grid.GetLocalObstacleDensity(goal, 5);
            features[2] = 1f - (features[0] + goalDensity) * 0.5f;

            // Feature 3: Vertical distance (normalized by max layers)
            int layerDist = GridCoord.LayerDistance(start, goal);
            features[3] = (float)layerDist / _maxLayers;

            // Feature 4: Experience cost (normalized)
            if (_experienceMap != null)
            {
                features[4] = _experienceMap.GetNormalizedCost(start, goal);
            }
            else
            {
                features[4] = 0.5f; // Default when no experience map
            }

            // Feature 5: Congestion index from metrics
            if (_metrics != null)
            {
                features[5] = ComputeCongestionIndex();
            }
            else
            {
                features[5] = 0f; // Default when no metrics
            }
        }

        // ===== CONGESTION =====

        /// <summary>
        /// Compute congestion index from metrics: ratio of pending requests to budget.
        /// Returns 0-1 where 1 = maximum congestion.
        /// </summary>
        private float ComputeCongestionIndex()
        {
            PathfindingMetrics latest = _metrics.GetLatest();

            // Congestion based on pending requests relative to typical throughput
            float avgPaths = _metrics.AvgPathsPerFrame;
            if (avgPaths < 1f) avgPaths = 1f;

            float congestion = (float)latest.PendingRequests / (avgPaths * 10f);
            if (congestion > 1f) congestion = 1f;

            return congestion;
        }
    }
}
