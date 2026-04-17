// ExperienceMap.cs - Phase 2: Experience Map
// Multi-layer experience map implementing IExperienceMap.
// Per-cell ExperienceCell struct with temporal decay and spatial blur (double-buffered).

using System.Diagnostics;
using System.Runtime.CompilerServices;
using Unity.Collections;

namespace NeuralArchitects
{
    /// <summary>
    /// Per-cell experience data. Stores accumulated pathfinding statistics.
    /// </summary>
    public struct ExperienceCell
    {
        /// <summary>
        /// Accumulated weighted node expansions from paths crossing this cell.
        /// </summary>
        public float AccumulatedNodeExpansions;

        /// <summary>
        /// Number of path failures associated with this cell.
        /// </summary>
        public float PathFailureCount;

        /// <summary>
        /// Traffic density — how frequently agents traverse this cell.
        /// </summary>
        public float TrafficDensity;

        /// <summary>
        /// Total number of updates applied to this cell.
        /// </summary>
        public int UpdateCount;
    }

    /// <summary>
    /// Multi-layer experience map that learns dynamic traversal costs from pathfinding results.
    /// Uses temporal decay and spatial blur (double-buffered) for smooth cost evolution.
    /// Implements IExperienceMap for PathfindingManager integration.
    /// </summary>
    public class ExperienceMap : IExperienceMap
    {
        // ===== CONFIGURATION =====

        private readonly ExperienceMapConfig _config;
        private readonly int _width;
        private readonly int _height;
        private readonly int _layerCount;
        private readonly int _cellsPerLayer;
        private readonly int _totalCells;

        // ===== CELL DATA =====

        /// <summary>
        /// Primary experience cell buffer.
        /// </summary>
        private ExperienceCell[] _cells;

        /// <summary>
        /// Secondary buffer for double-buffered spatial blur.
        /// </summary>
        private ExperienceCell[] _blurBuffer;

        /// <summary>
        /// External costs added by obstacles (Terrain Distortion). Not affected by decay/blur.
        /// </summary>
        private float[] _externalCosts;

        // ===== TIMING =====

        private readonly Stopwatch _timer;
        private float _lastDecayTime;
        private float _lastBlurTime;

        // ===== STATS =====

        private int _totalUpdates;

        // ===== CONSTRUCTOR =====

        /// <summary>
        /// Create an experience map for the given grid dimensions.
        /// </summary>
        public ExperienceMap(SharedGrid grid, ExperienceMapConfig config)
        {
            _config = config;
            _width = grid.Width;
            _height = grid.Height;
            _layerCount = grid.LayerCount;
            _cellsPerLayer = _width * _height;
            _totalCells = _cellsPerLayer * _layerCount;

            _cells = new ExperienceCell[_totalCells];
            _blurBuffer = new ExperienceCell[_totalCells];
            _externalCosts = new float[_totalCells];
            _totalUpdates = 0;

            _timer = new Stopwatch();
            _timer.Start();
            _lastDecayTime = 0f;
            _lastBlurTime = 0f;
        }

        // ===== IExperienceMap IMPLEMENTATION =====

        /// <summary>
        /// Get the learned composite cost at a coordinate.
        /// Returns value in [MinCost, MaxCost] range.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float GetCost(GridCoord coord)
        {
            int idx = ToFlatIndex(coord);
            if (idx < 0 || idx >= _totalCells) return _config.DefaultCost;

            return ComputeCompositeCost(ref _cells[idx], idx);
        }

        /// <summary>
        /// Get normalized average cost between two coordinates (0-1 range).
        /// Samples along the Manhattan path for efficiency.
        /// </summary>
        public float GetNormalizedCost(GridCoord start, GridCoord goal)
        {
            // Sample a few points along the Manhattan path
            float totalCost = 0f;
            int samples = 0;

            // Sample start, midpoint, and goal
            totalCost += GetCost(start);
            samples++;

            totalCost += GetCost(goal);
            samples++;

            // Midpoint
            int midX = (start.X + goal.X) / 2;
            int midY = (start.Y + goal.Y) / 2;
            int midLayer = (start.Layer + goal.Layer) / 2;
            GridCoord mid = new GridCoord(midX, midY, midLayer);
            totalCost += GetCost(mid);
            samples++;

            // Quarter points for longer paths
            int manhattan = GridCoord.Manhattan(start, goal);
            if (manhattan > 20)
            {
                int q1X = (start.X * 3 + goal.X) / 4;
                int q1Y = (start.Y * 3 + goal.Y) / 4;
                int q1L = (start.Layer * 3 + goal.Layer) / 4;
                totalCost += GetCost(new GridCoord(q1X, q1Y, q1L));
                samples++;

                int q3X = (start.X + goal.X * 3) / 4;
                int q3Y = (start.Y + goal.Y * 3) / 4;
                int q3L = (start.Layer + goal.Layer * 3) / 4;
                totalCost += GetCost(new GridCoord(q3X, q3Y, q3L));
                samples++;
            }

            float avgCost = samples > 0 ? totalCost / samples : _config.DefaultCost;

            // Normalize to 0-1
            float range = _config.MaxCost - _config.MinCost;
            if (range <= 0f) return 0.5f;
            float normalized = (avgCost - _config.MinCost) / range;
            if (normalized < 0f) normalized = 0f;
            if (normalized > 1f) normalized = 1f;

            return normalized;
        }

        /// <summary>
        /// Update costs after a successful path traversal.
        /// Records node expansion cost and traffic density along the path.
        /// </summary>
        public void UpdateFromSuccess(NativeArray<GridCoord> path, int pathLength,
            float actualTimeMs, float expectedTimeMs)
        {
            if (pathLength <= 0) return;

            float nodesPerCell = pathLength > 0 ? actualTimeMs / pathLength : 0f;

            for (int i = 0; i < pathLength; i++)
            {
                GridCoord coord = path[i];
                int idx = ToFlatIndex(coord);
                if (idx < 0 || idx >= _totalCells) continue;

                // Update node expansion cost
                _cells[idx].AccumulatedNodeExpansions +=
                    nodesPerCell * _config.SuccessLearningRate;

                // Update traffic density
                _cells[idx].TrafficDensity += _config.TrafficIncrement;

                _cells[idx].UpdateCount++;
                _totalUpdates++;
            }
        }

        /// <summary>
        /// Update costs after a failed pathfinding attempt.
        /// Penalizes cells near start and goal.
        /// </summary>
        public void UpdateFromFailure(GridCoord start, GridCoord goal)
        {
            // Penalize start area
            UpdateFailureRadius(start, 3);

            // Penalize goal area
            UpdateFailureRadius(goal, 3);
        }

        /// <summary>
        /// Update a single cell's cost when it becomes blocked.
        /// </summary>
        public void UpdateFromBlocked(GridCoord coord)
        {
            int idx = ToFlatIndex(coord);
            if (idx < 0 || idx >= _totalCells) return;

            _cells[idx].PathFailureCount += _config.BlockedPenalty;
            _cells[idx].UpdateCount++;
            _totalUpdates++;
        }

        /// <summary>
        /// Get visit count for a coordinate.
        /// </summary>
        public int GetVisitCount(GridCoord coord)
        {
            int idx = ToFlatIndex(coord);
            if (idx < 0 || idx >= _totalCells) return 0;
            return _cells[idx].UpdateCount;
        }

        /// <summary>
        /// Total updates performed.
        /// </summary>
        public int TotalUpdates
        {
            get { return _totalUpdates; }
        }

        /// <summary>
        /// Reset all learned data.
        /// </summary>
        public void ResetLearning()
        {
            for (int i = 0; i < _totalCells; i++)
            {
                _cells[i] = default;
                _blurBuffer[i] = default;
                _externalCosts[i] = 0f;
            }
            _totalUpdates = 0;
        }

        // ===== EXTERNAL COSTS (Obstacle Terrain Distortion) =====

        /// <summary>
        /// Add external cost to a cell. Not affected by decay or blur.
        /// Used by Terrain Distortion obstacles.
        /// </summary>
        public void AddExternalCost(GridCoord coord, float cost)
        {
            int idx = ToFlatIndex(coord);
            if (idx < 0 || idx >= _totalCells) return;
            _externalCosts[idx] += cost;
        }

        /// <summary>
        /// Remove external cost from a cell. Clamped to zero.
        /// Called when Terrain Distortion obstacle expires.
        /// </summary>
        public void RemoveExternalCost(GridCoord coord, float cost)
        {
            int idx = ToFlatIndex(coord);
            if (idx < 0 || idx >= _totalCells) return;
            _externalCosts[idx] -= cost;
            if (_externalCosts[idx] < 0f) _externalCosts[idx] = 0f;
        }

        // ===== TICK (call per frame or periodically) =====

        /// <summary>
        /// Tick the experience map. Performs decay and blur at configured intervals.
        /// Call this once per frame.
        /// </summary>
        public void Tick()
        {
            float currentTime = (float)_timer.Elapsed.TotalSeconds;

            // Temporal decay
            if (currentTime - _lastDecayTime >= _config.DecayIntervalSeconds)
            {
                ApplyDecay();
                _lastDecayTime = currentTime;
            }

            // Spatial blur
            if (currentTime - _lastBlurTime >= _config.BlurIntervalSeconds)
            {
                ApplyBlur();
                _lastBlurTime = currentTime;
            }
        }

        // ===== TEMPORAL DECAY =====

        /// <summary>
        /// Apply temporal decay to all cells. Multiplicative decay toward zero.
        /// </summary>
        private void ApplyDecay()
        {
            float factor = _config.DecayFactor;

            for (int i = 0; i < _totalCells; i++)
            {
                _cells[i].AccumulatedNodeExpansions *= factor;
                _cells[i].PathFailureCount *= factor;
                _cells[i].TrafficDensity *= factor;
            }
        }

        // ===== SPATIAL BLUR (DOUBLE-BUFFERED) =====

        /// <summary>
        /// Apply 3x3 spatial blur using double-buffering.
        /// Spreads cost information to neighboring cells within each layer.
        /// </summary>
        private void ApplyBlur()
        {
            float centerW = _config.BlurCenterWeight;
            float neighborW = _config.BlurNeighborWeight;

            for (int layer = 0; layer < _layerCount; layer++)
            {
                int layerOffset = layer * _cellsPerLayer;

                for (int y = 0; y < _height; y++)
                {
                    for (int x = 0; x < _width; x++)
                    {
                        int idx = layerOffset + y * _width + x;

                        float blurredNodeExp = _cells[idx].AccumulatedNodeExpansions * centerW;
                        float blurredFailure = _cells[idx].PathFailureCount * centerW;
                        float blurredTraffic = _cells[idx].TrafficDensity * centerW;
                        float remainingWeight = centerW;

                        // Cardinal neighbors
                        if (x > 0)
                        {
                            int nIdx = layerOffset + y * _width + (x - 1);
                            blurredNodeExp += _cells[nIdx].AccumulatedNodeExpansions * neighborW;
                            blurredFailure += _cells[nIdx].PathFailureCount * neighborW;
                            blurredTraffic += _cells[nIdx].TrafficDensity * neighborW;
                            remainingWeight += neighborW;
                        }
                        if (x < _width - 1)
                        {
                            int nIdx = layerOffset + y * _width + (x + 1);
                            blurredNodeExp += _cells[nIdx].AccumulatedNodeExpansions * neighborW;
                            blurredFailure += _cells[nIdx].PathFailureCount * neighborW;
                            blurredTraffic += _cells[nIdx].TrafficDensity * neighborW;
                            remainingWeight += neighborW;
                        }
                        if (y > 0)
                        {
                            int nIdx = layerOffset + (y - 1) * _width + x;
                            blurredNodeExp += _cells[nIdx].AccumulatedNodeExpansions * neighborW;
                            blurredFailure += _cells[nIdx].PathFailureCount * neighborW;
                            blurredTraffic += _cells[nIdx].TrafficDensity * neighborW;
                            remainingWeight += neighborW;
                        }
                        if (y < _height - 1)
                        {
                            int nIdx = layerOffset + (y + 1) * _width + x;
                            blurredNodeExp += _cells[nIdx].AccumulatedNodeExpansions * neighborW;
                            blurredFailure += _cells[nIdx].PathFailureCount * neighborW;
                            blurredTraffic += _cells[nIdx].TrafficDensity * neighborW;
                            remainingWeight += neighborW;
                        }

                        // Normalize to total weight
                        if (remainingWeight > 0f)
                        {
                            float invWeight = 1f / remainingWeight;
                            blurredNodeExp *= invWeight;
                            blurredFailure *= invWeight;
                            blurredTraffic *= invWeight;
                        }

                        _blurBuffer[idx].AccumulatedNodeExpansions = blurredNodeExp;
                        _blurBuffer[idx].PathFailureCount = blurredFailure;
                        _blurBuffer[idx].TrafficDensity = blurredTraffic;
                        _blurBuffer[idx].UpdateCount = _cells[idx].UpdateCount;
                    }
                }
            }

            // Swap buffers
            ExperienceCell[] temp = _cells;
            _cells = _blurBuffer;
            _blurBuffer = temp;
        }

        // ===== HELPERS =====

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private int ToFlatIndex(GridCoord coord)
        {
            return coord.X + coord.Y * _width + coord.Layer * _cellsPerLayer;
        }

        /// <summary>
        /// Compute composite cost from cell data using configured weights.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private float ComputeCompositeCost(ref ExperienceCell cell, int idx)
        {
            float cost = cell.AccumulatedNodeExpansions * _config.NodeExpansionWeight
                       + cell.PathFailureCount * _config.PathFailureWeight
                       + cell.TrafficDensity * _config.TrafficDensityWeight
                       + _externalCosts[idx];

            // Clamp to configured range
            if (cost < _config.MinCost) cost = _config.MinCost;
            if (cost > _config.MaxCost) cost = _config.MaxCost;

            return cost;
        }

        private void UpdateFailureRadius(GridCoord center, int radius)
        {
            int minX = center.X - radius;
            if (minX < 0) minX = 0;
            int maxX = center.X + radius;
            if (maxX >= _width) maxX = _width - 1;
            int minY = center.Y - radius;
            if (minY < 0) minY = 0;
            int maxY = center.Y + radius;
            if (maxY >= _height) maxY = _height - 1;

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    int idx = x + y * _width + center.Layer * _cellsPerLayer;
                    if (idx < 0 || idx >= _totalCells) continue;

                    // Distance-weighted penalty (closer = stronger)
                    int dx = x - center.X;
                    if (dx < 0) dx = -dx;
                    int dy = y - center.Y;
                    if (dy < 0) dy = -dy;
                    int dist = dx + dy;

                    float weight = 1.0f / (1.0f + dist);
                    _cells[idx].PathFailureCount += _config.FailurePenalty * weight;
                    _cells[idx].UpdateCount++;
                    _totalUpdates++;
                }
            }
        }

        // ===== DIAGNOSTICS =====

        /// <summary>
        /// Get raw cell data at a coordinate (for debug visualization).
        /// </summary>
        public ExperienceCell GetCellData(GridCoord coord)
        {
            int idx = ToFlatIndex(coord);
            if (idx < 0 || idx >= _totalCells) return default;
            return _cells[idx];
        }

        /// <summary>
        /// Get the maximum composite cost across all cells (for normalization).
        /// </summary>
        public float GetMaxCompositeCost()
        {
            float maxCost = 0f;
            for (int i = 0; i < _totalCells; i++)
            {
                float cost = ComputeCompositeCost(ref _cells[i], i);
                if (cost > maxCost) maxCost = cost;
            }
            return maxCost;
        }

        /// <summary>
        /// Grid dimensions for debug visualization.
        /// </summary>
        public int Width { get { return _width; } }
        public int Height { get { return _height; } }
        public int LayerCount { get { return _layerCount; } }
    }
}
