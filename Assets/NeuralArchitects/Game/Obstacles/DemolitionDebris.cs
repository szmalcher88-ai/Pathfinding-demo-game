// DemolitionDebris.cs — Visual debris from demolished obstacles
// Pooled small cube fragments at destroyed obstacle positions.
// Visual only, non-blocking. Plain C# class. Zero per-frame allocations.

using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Visual debris pool for demolished obstacles. Small cube fragments
    /// that appear at obstacle destruction sites and fade after 5-10s.
    /// </summary>
    public class DemolitionDebris
    {
        // ===== CONSTANTS =====

        private const int MAX_INSTANCES = 10;
        private const int MAX_CUBES_PER_INSTANCE = 5;
        private const int MAX_RENDER_CUBES = MAX_INSTANCES * MAX_CUBES_PER_INSTANCE;
        private const float BLINK_THRESHOLD = 2f;
        private const float SCATTER_RADIUS = 0.5f;
        private const float BURST_DURATION = 0.3f;
        private const float BURST_SPEED = 3.0f;
        private const float BURST_DECAY = 0.85f;

        // Colors matching ObstacleManager types
        private static readonly Color CLUSTER_DEBRIS_COLOR = new Color(0.4f, 0.1f, 0.07f);
        private static readonly Color BARRIER_DEBRIS_COLOR = new Color(0.2f, 0.2f, 0.23f);
        private static readonly Color TERRAIN_DEBRIS_COLOR = new Color(0.35f, 0.14f, 0.42f);

        // ===== INSTANCE DATA =====

        private readonly bool[] _isActive;
        private readonly Vector3[] _positions;
        private readonly float[] _spawnTimes;
        private readonly float[] _lifetimes;
        private readonly ObstacleType[] _sourceTypes;
        private readonly int[] _cubeCounts;

        // Per-instance cube offsets and rotations (pre-computed)
        private readonly Vector3[][] _cubeOffsets;
        private readonly Quaternion[][] _cubeRotations;

        // Per-instance burst velocity data
        private readonly Vector3[][] _cubeVelocities;
        private readonly float[] _burstTimers;

        // ===== RENDER DATA =====

        private readonly Matrix4x4[] _matrices;
        private readonly Color[] _colors;
        private int _renderCount;

        // ===== CONSTRUCTOR =====

        /// <summary>Create debris pool with pre-allocated arrays.</summary>
        public DemolitionDebris()
        {
            _isActive = new bool[MAX_INSTANCES];
            _positions = new Vector3[MAX_INSTANCES];
            _spawnTimes = new float[MAX_INSTANCES];
            _lifetimes = new float[MAX_INSTANCES];
            _sourceTypes = new ObstacleType[MAX_INSTANCES];
            _cubeCounts = new int[MAX_INSTANCES];

            _cubeOffsets = new Vector3[MAX_INSTANCES][];
            _cubeRotations = new Quaternion[MAX_INSTANCES][];
            _cubeVelocities = new Vector3[MAX_INSTANCES][];
            _burstTimers = new float[MAX_INSTANCES];

            for (int i = 0; i < MAX_INSTANCES; i++)
            {
                _cubeOffsets[i] = new Vector3[MAX_CUBES_PER_INSTANCE];
                _cubeRotations[i] = new Quaternion[MAX_CUBES_PER_INSTANCE];
                _cubeVelocities[i] = new Vector3[MAX_CUBES_PER_INSTANCE];

                // Pre-compute deterministic offsets and rotations per slot
                for (int c = 0; c < MAX_CUBES_PER_INSTANCE; c++)
                {
                    uint seed = (uint)(i * 73856093 + c * 19349669 + 83492791);
                    float ox = ((seed % 1000) / 1000f - 0.5f) * SCATTER_RADIUS * 2f;
                    seed *= 2654435761;
                    float oz = ((seed % 1000) / 1000f - 0.5f) * SCATTER_RADIUS * 2f;
                    seed *= 2654435761;
                    float oy = ((seed % 300) / 1000f);

                    _cubeOffsets[i][c] = new Vector3(ox, oy, oz);

                    seed *= 2654435761;
                    float rx = ((seed % 360000) / 1000f);
                    seed *= 2654435761;
                    float ry = ((seed % 360000) / 1000f);
                    seed *= 2654435761;
                    float rz = ((seed % 360000) / 1000f);

                    _cubeRotations[i][c] = Quaternion.Euler(rx, ry, rz);
                }
            }

            _matrices = new Matrix4x4[MAX_RENDER_CUBES];
            _colors = new Color[MAX_RENDER_CUBES];
            _renderCount = 0;
        }

        // ===== PUBLIC ACCESSORS =====

        /// <summary>Number of cubes to render this frame.</summary>
        public int RenderCount { get { return _renderCount; } }

        /// <summary>Render matrices (valid up to RenderCount).</summary>
        public Matrix4x4[] Matrices { get { return _matrices; } }

        /// <summary>Render colors (valid up to RenderCount).</summary>
        public Color[] Colors { get { return _colors; } }

        // ===== SPAWN =====

        /// <summary>
        /// Spawn visual debris at a world position from a destroyed obstacle.
        /// </summary>
        public void SpawnDebris(Vector3 worldPosition, ObstacleType type)
        {
            int slot = -1;
            for (int i = 0; i < MAX_INSTANCES; i++)
            {
                if (!_isActive[i])
                {
                    slot = i;
                    break;
                }
            }
            if (slot < 0) return; // Pool full

            _isActive[slot] = true;
            _positions[slot] = worldPosition;
            _spawnTimes[slot] = Time.time;
            _lifetimes[slot] = DeterministicRNG.NextFloat(5f, 10f);
            _sourceTypes[slot] = type;
            _cubeCounts[slot] = 3 + (int)(DeterministicRNG.NextFloat01() * 3f);
            if (_cubeCounts[slot] > MAX_CUBES_PER_INSTANCE)
                _cubeCounts[slot] = MAX_CUBES_PER_INSTANCE;

            // Initialize burst velocities from pre-computed offsets
            _burstTimers[slot] = 0f;
            int cubeCount = _cubeCounts[slot];
            for (int c = 0; c < cubeCount; c++)
            {
                Vector3 dir = _cubeOffsets[slot][c];
                float mag = dir.magnitude;
                if (mag > 0.001f)
                {
                    _cubeVelocities[slot][c] = (dir / mag) * BURST_SPEED;
                }
                else
                {
                    _cubeVelocities[slot][c] = new Vector3(0f, BURST_SPEED, 0f);
                }
            }
        }

        // ===== TICK =====

        /// <summary>Expire old debris instances. Apply burst velocity in first 0.3s.</summary>
        public void Tick(float dt, float currentTime)
        {
            for (int i = 0; i < MAX_INSTANCES; i++)
            {
                if (!_isActive[i]) continue;

                if (currentTime - _spawnTimes[i] >= _lifetimes[i])
                {
                    _isActive[i] = false;
                    continue;
                }

                // Apply burst velocity during initial burst phase
                if (_burstTimers[i] < BURST_DURATION)
                {
                    _burstTimers[i] += dt;
                    int cubeCount = _cubeCounts[i];
                    for (int c = 0; c < cubeCount; c++)
                    {
                        _cubeOffsets[i][c] += _cubeVelocities[i][c] * dt;
                        _cubeVelocities[i][c] *= BURST_DECAY;
                    }
                }
            }
        }

        // ===== RENDER DATA =====

        /// <summary>
        /// Rebuild render arrays. Call once per frame before Render.
        /// </summary>
        public void UpdateRenderData(float currentTime, Vector3 blockScale)
        {
            _renderCount = 0;
            float cubeScale = blockScale.x * 0.3f;
            Vector3 scale = new Vector3(cubeScale, cubeScale, cubeScale);

            for (int i = 0; i < MAX_INSTANCES; i++)
            {
                if (!_isActive[i]) continue;

                float elapsed = currentTime - _spawnTimes[i];
                float remaining = _lifetimes[i] - elapsed;

                // Blink in last 2 seconds
                if (remaining < BLINK_THRESHOLD)
                {
                    float blink = Mathf.Sin(currentTime * 12f * Mathf.PI);
                    if (blink < 0f) continue;
                }

                Color color = GetDebrisColor(_sourceTypes[i]);
                int cubeCount = _cubeCounts[i];

                for (int c = 0; c < cubeCount; c++)
                {
                    if (_renderCount >= MAX_RENDER_CUBES) return;

                    Vector3 pos = _positions[i] + _cubeOffsets[i][c];

                    _matrices[_renderCount] = Matrix4x4.TRS(pos, _cubeRotations[i][c], scale);
                    _colors[_renderCount] = color;
                    _renderCount++;
                }
            }
        }

        private static Color GetDebrisColor(ObstacleType type)
        {
            if (type == ObstacleType.Cluster) return CLUSTER_DEBRIS_COLOR;
            if (type == ObstacleType.Barrier) return BARRIER_DEBRIS_COLOR;
            return TERRAIN_DEBRIS_COLOR;
        }
    }
}
