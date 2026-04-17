// MetricsCollector.cs - Phase 1+2+3: Metrics Foundation + Sprint 2A: Throughput & Stability
// Ring buffer metrics collection for 300 frames of pathfinding history
// Phase 2: Added CongestionIndex, rolling averages for ContextBuilder integration
// Phase 3: Added ActiveAgentCount tracking for congestion calculation
// Sprint 2A: Added RPM (blocks/min) circular buffer and StabilityIndex

using System.Diagnostics;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Collects and stores pathfinding metrics in a ring buffer.
    /// Provides rolling averages and min/max over the buffer window.
    /// </summary>
    public class MetricsCollector
    {
        // ===== RING BUFFER =====

        private readonly PathfindingMetrics[] _buffer;
        private readonly int _bufferSize;
        private int _writeIndex;
        private int _count;

        // ===== FRAME ACCUMULATION =====

        private PathfindingMetrics _currentFrame;
        private readonly Stopwatch _frameStopwatch;
        private int _framePathCount;
        private int _frameFailCount;
        private int _frameTotalNodes;
        private float _frameTotalTimeMs;
        private float _frameTotalPathLength;
        private int _frameStaleCount;

        // ===== ROLLING STATS =====

        /// <summary>
        /// Rolling average paths per frame over the buffer window.
        /// </summary>
        public float AvgPathsPerFrame { get; private set; }

        /// <summary>
        /// Rolling average time per path in ms.
        /// </summary>
        public float AvgTimePerPath { get; private set; }

        /// <summary>
        /// Rolling average nodes expanded per path.
        /// </summary>
        public float AvgNodesPerPath { get; private set; }

        /// <summary>
        /// Peak paths in a single frame within the buffer window.
        /// </summary>
        public int PeakPathsPerFrame { get; private set; }

        /// <summary>
        /// Peak frame time in ms within the buffer window.
        /// </summary>
        public float PeakFrameTimeMs { get; private set; }

        /// <summary>
        /// Total frames recorded.
        /// </summary>
        public int TotalFrames { get; private set; }

        // ===== PHASE 2: EXTENDED STATS =====

        /// <summary>
        /// Congestion index: ratio of pending requests to average throughput.
        /// Range [0, 1] where 1 = maximum congestion.
        /// </summary>
        public float CongestionIndex { get; private set; }

        /// <summary>
        /// Rolling average node expansions over the last ~5 seconds of frames.
        /// </summary>
        public float AverageNodeExpansionsLast5s { get; private set; }

        /// <summary>
        /// Rolling average path cost (timeMs) over the last ~30 seconds of frames.
        /// </summary>
        public float AveragePathCostLast30s { get; private set; }

        /// <summary>
        /// Total deliveries (successful paths) in the current meso window.
        /// </summary>
        public int DeliveriesThisWindow { get; private set; }

        /// <summary>
        /// Rolling failure rate (0-1) over the buffer window.
        /// </summary>
        public float FailureRate { get; private set; }

        // ===== PHASE 3: AGENT TRACKING =====

        /// <summary>
        /// Current active agent count. Used for congestion calculation.
        /// </summary>
        public int ActiveAgentCount { get; private set; }

        /// <summary>
        /// Set the current active agent count for congestion calculation.
        /// </summary>
        public void SetActiveAgentCount(int count)
        {
            ActiveAgentCount = count;
        }

        // ===== SPRINT 2A: THROUGHPUT METRICS =====

        private NativeArray<float> _buildTimestamps; // Circular buffer, size 256
        private int _buildHead;
        private int _buildValidSamples;
        private float _throughputWindow = 15f; // Rolling window in seconds

        /// <summary>
        /// Blocks built per minute over the last 15 seconds.
        /// </summary>
        public float CurrentRPM { get; private set; }

        /// <summary>
        /// Ratio of productive agents to total agents (0-1).
        /// Productive = SeekingResource, CollectingResource, CarryingToSite, PlacingBlock, Exploring, Returning.
        /// </summary>
        public float StabilityIndex { get; private set; }

        private AgentSpawner _agentSpawner;

        // ===== PHASE 2: WINDOW TRACKING =====

        private int _deliveryWindowCount;
        private float _assumedFrameRate;

        // ===== CONSTRUCTOR =====

        /// <summary>
        /// Create a metrics collector with the specified ring buffer size.
        /// </summary>
        public MetricsCollector(int bufferSize = 300)
        {
            _bufferSize = bufferSize;
            _buffer = new PathfindingMetrics[bufferSize];
            _frameStopwatch = new Stopwatch();
            _assumedFrameRate = 60f;

            // Sprint 2A: build timestamp circular buffer
            _buildTimestamps = new NativeArray<float>(256, Allocator.Persistent);
            _buildHead = 0;
            _buildValidSamples = 0;
            StabilityIndex = 1f;

            ResetFrame();
        }

        /// <summary>
        /// Create from GridConfig.
        /// </summary>
        public MetricsCollector(GridConfig config) : this(config.MetricsRingBufferSize)
        {
        }

        // ===== FRAME LIFECYCLE =====

        /// <summary>
        /// Call at the start of each frame before processing paths.
        /// </summary>
        public void BeginFrame(int frameNumber)
        {
            ResetFrame();
            _currentFrame.FrameNumber = frameNumber;
            _frameStopwatch.Restart();
        }

        /// <summary>
        /// Record a completed path result for the current frame.
        /// </summary>
        public void RecordPath(PathResult result)
        {
            if (result.Status == PathStatus.Success)
            {
                _framePathCount++;
                _frameTotalNodes += result.NodesExpanded;
                _frameTotalTimeMs += result.TimeMs;
                _frameTotalPathLength += result.PathLength;
            }
            else if (result.Status == PathStatus.Stale)
            {
                _frameStaleCount++;
            }
            else
            {
                _frameFailCount++;
                _frameTotalNodes += result.NodesExpanded;
                _frameTotalTimeMs += result.TimeMs;
            }
        }

        /// <summary>
        /// Call at the end of each frame after all paths are processed.
        /// </summary>
        public void EndFrame(int pendingRequests)
        {
            _frameStopwatch.Stop();

            _currentFrame.PathsComputed = _framePathCount;
            _currentFrame.PathsFailed = _frameFailCount;
            _currentFrame.TotalNodesExpanded = _frameTotalNodes;
            _currentFrame.TotalTimeMs = _frameTotalTimeMs;
            _currentFrame.PendingRequests = pendingRequests;
            _currentFrame.StaleRequestsDiscarded = _frameStaleCount;

            if (_framePathCount > 0)
            {
                _currentFrame.AvgNodesPerPath = (float)_frameTotalNodes / _framePathCount;
                _currentFrame.AvgTimePerPathMs = _frameTotalTimeMs / _framePathCount;
                _currentFrame.AvgPathLength = _frameTotalPathLength / _framePathCount;
            }

            // Write to ring buffer
            _buffer[_writeIndex] = _currentFrame;
            _writeIndex = (_writeIndex + 1) % _bufferSize;
            if (_count < _bufferSize) _count++;
            TotalFrames++;

            // Update rolling stats
            UpdateRollingStats();
        }

        // ===== ROLLING STATS =====

        private void UpdateRollingStats()
        {
            float totalPaths = 0f;
            float totalTime = 0f;
            float totalNodes = 0f;
            int totalFails = 0;
            int pathFrames = 0;
            int peakPaths = 0;
            float peakTime = 0f;

            // Phase 2: windowed stats
            int frames5s = (int)(_assumedFrameRate * 5f);
            if (frames5s > _count) frames5s = _count;
            int frames30s = (int)(_assumedFrameRate * 30f);
            if (frames30s > _count) frames30s = _count;

            float nodes5s = 0f;
            int paths5s = 0;
            float cost30s = 0f;
            int paths30s = 0;

            for (int i = 0; i < _count; i++)
            {
                PathfindingMetrics m = _buffer[i];
                totalPaths += m.PathsComputed;
                totalFails += m.PathsFailed;

                if (m.PathsComputed > 0)
                {
                    totalTime += m.TotalTimeMs;
                    totalNodes += m.TotalNodesExpanded;
                    pathFrames++;
                }

                if (m.PathsComputed > peakPaths) peakPaths = m.PathsComputed;
                if (m.TotalTimeMs > peakTime) peakTime = m.TotalTimeMs;

                // Phase 2: windowed calculations (most recent frames)
                // The buffer is a ring, so we need to check recency
                int framesAgo = _count - 1 - i;
                if (framesAgo < frames5s)
                {
                    nodes5s += m.TotalNodesExpanded;
                    paths5s += m.PathsComputed;
                }
                if (framesAgo < frames30s)
                {
                    cost30s += m.TotalTimeMs;
                    paths30s += m.PathsComputed;
                }
            }

            AvgPathsPerFrame = _count > 0 ? totalPaths / _count : 0f;
            AvgTimePerPath = pathFrames > 0 ? totalTime / totalPaths : 0f;
            AvgNodesPerPath = pathFrames > 0 ? totalNodes / totalPaths : 0f;
            PeakPathsPerFrame = peakPaths;
            PeakFrameTimeMs = peakTime;

            // Phase 2: Extended stats
            float totalProcessed = totalPaths + totalFails;
            FailureRate = totalProcessed > 0 ? totalFails / totalProcessed : 0f;

            AverageNodeExpansionsLast5s = paths5s > 0 ? nodes5s / paths5s : 0f;
            AveragePathCostLast30s = paths30s > 0 ? cost30s / paths30s : 0f;

            // Congestion: pending requests relative to throughput
            PathfindingMetrics latest = GetLatest();
            float avgThroughput = AvgPathsPerFrame;
            if (avgThroughput < 1f) avgThroughput = 1f;
            CongestionIndex = (float)latest.PendingRequests / (avgThroughput * 10f);
            if (CongestionIndex > 1f) CongestionIndex = 1f;
        }

        // ===== ACCESS =====

        /// <summary>
        /// Get the most recent frame metrics.
        /// </summary>
        public PathfindingMetrics GetLatest()
        {
            if (_count == 0) return default;
            int idx = (_writeIndex - 1 + _bufferSize) % _bufferSize;
            return _buffer[idx];
        }

        /// <summary>
        /// Get metrics from N frames ago (0 = latest).
        /// </summary>
        public PathfindingMetrics GetFrameAgo(int framesAgo)
        {
            if (framesAgo >= _count) return default;
            int idx = (_writeIndex - 1 - framesAgo + _bufferSize * 2) % _bufferSize;
            return _buffer[idx];
        }

        /// <summary>
        /// Get the number of frames currently stored.
        /// </summary>
        public int StoredFrames { get { return _count; } }

        // ===== PHASE 2: DELIVERY WINDOW =====

        /// <summary>
        /// Increment delivery count for the current meso window.
        /// Call from PathfindingManager or RewardPipeline when a path completes successfully.
        /// </summary>
        public void RecordDelivery()
        {
            _deliveryWindowCount++;
            DeliveriesThisWindow = _deliveryWindowCount;
        }

        /// <summary>
        /// Reset the delivery window counter (call at meso window boundary).
        /// </summary>
        public void ResetDeliveryWindow()
        {
            _deliveryWindowCount = 0;
            DeliveriesThisWindow = 0;
        }

        /// <summary>
        /// Set the assumed frame rate for windowed calculations.
        /// </summary>
        public void SetAssumedFrameRate(float fps)
        {
            _assumedFrameRate = fps > 1f ? fps : 1f;
        }

        // ===== SPRINT 2A: THROUGHPUT & STABILITY =====

        /// <summary>
        /// Set the agent spawner reference for Stability Index calculation.
        /// </summary>
        public void SetAgentSpawner(AgentSpawner spawner)
        {
            _agentSpawner = spawner;
        }

        /// <summary>
        /// Record a successful block placement. Called by TowerBuilder.
        /// Stores the current time in the circular buffer for RPM calculation.
        /// </summary>
        public void RegisterBuild()
        {
            _buildTimestamps[_buildHead] = Time.time;
            _buildHead = (_buildHead + 1) & 255; // mod 256
            _buildValidSamples = math.min(_buildValidSamples + 1, 256);
        }

        /// <summary>
        /// Calculate game-level metrics (RPM, StabilityIndex).
        /// Call once per frame after building and pathfinding settle.
        /// </summary>
        public void CalculateGameMetrics()
        {
            // ===== RPM (rolling 15s window) =====
            float now = Time.time;
            float windowStart = now - _throughputWindow;
            int count = 0;

            // Iterate backward from most recent entry
            for (int i = 0; i < _buildValidSamples; i++)
            {
                int idx = (_buildHead - 1 - i + 256) & 255;
                float ts = _buildTimestamps[idx];
                if (ts < windowStart) break; // timestamps are in order, early exit
                count++;
            }

            CurrentRPM = (count / _throughputWindow) * 60f;

            // ===== STABILITY INDEX =====
            if (_agentSpawner != null && _agentSpawner.SpawnedCount > 0)
            {
                int idle, seeking, collecting, carrying, placing, exploring, returning, stuck;
                _agentSpawner.GetStateCounts(out idle, out seeking, out collecting,
                    out carrying, out placing, out exploring, out returning, out stuck);

                int productive = seeking + collecting + carrying + placing + exploring + returning;
                int total = idle + productive + stuck;
                StabilityIndex = total > 0 ? (float)productive / total : 1f;
            }
            else
            {
                StabilityIndex = 1f;
            }
        }

        // ===== DISPOSE =====

        /// <summary>
        /// Dispose NativeArray resources. Call from SimulationManager.OnDestroy.
        /// </summary>
        public void Dispose()
        {
            if (_buildTimestamps.IsCreated)
                _buildTimestamps.Dispose();
        }

        // ===== HELPERS =====

        private void ResetFrame()
        {
            _currentFrame = default;
            _framePathCount = 0;
            _frameFailCount = 0;
            _frameTotalNodes = 0;
            _frameTotalTimeMs = 0f;
            _frameTotalPathLength = 0f;
            _frameStaleCount = 0;
        }
    }
}
