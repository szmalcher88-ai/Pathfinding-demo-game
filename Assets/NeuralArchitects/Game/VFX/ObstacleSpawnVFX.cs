// ObstacleSpawnVFX.cs — Obstacle Spawn Visual Effects
// Manages pooled spawn effects: falling blocks (cluster), rising blocks (barrier + terrain).
// Plain C# class. Zero per-frame allocations. All pools pre-allocated.

using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Manages all obstacle spawn visual effects: falling blocks and rising blocks.
    /// Pools are pre-allocated, effects are cosmetic only.
    /// </summary>
    public class ObstacleSpawnVFX
    {
        // ===== CONSTANTS =====

        private const int MAX_FALLING = 30;
        private const int MAX_RISING = 50;

        private static readonly Color CLUSTER_COLOR = new Color(0.6f, 0.15f, 0.1f);
        private static readonly Color BARRIER_COLOR = new Color(0.3f, 0.3f, 0.35f);
        private static readonly Color TERRAIN_RISING_COLOR = new Color(0.5f, 0.2f, 0.6f);

        // ===== FALLING BLOCK DATA =====

        private readonly bool[] _fallingActive;
        private readonly Vector3[] _fallingStart;
        private readonly Vector3[] _fallingTarget;
        private readonly float[] _fallingDuration;
        private readonly float[] _fallingElapsed;
        private readonly float[] _fallingDelay;
        private readonly Color[] _fallingColor;

        // ===== RISING BLOCK DATA =====

        private readonly bool[] _risingActive;
        private readonly Vector3[] _risingTarget;
        private readonly float[] _risingStartY;
        private readonly float[] _risingDuration;
        private readonly float[] _risingElapsed;
        private readonly float[] _risingDelay;
        private readonly Color[] _risingColor;
        private readonly float[] _risingScaleY;

        // ===== RENDER DATA (pre-allocated) =====

        private readonly Matrix4x4[] _fallingMatrices;
        private readonly Color[] _fallingRenderColors;
        private int _fallingRenderCount;

        private readonly Matrix4x4[] _risingMatrices;
        private readonly Color[] _risingRenderColors;
        private int _risingRenderCount;

        // ===== CONSTRUCTOR =====

        /// <summary>Create spawn VFX manager with pre-allocated pools.</summary>
        public ObstacleSpawnVFX()
        {
            // Falling blocks
            _fallingActive = new bool[MAX_FALLING];
            _fallingStart = new Vector3[MAX_FALLING];
            _fallingTarget = new Vector3[MAX_FALLING];
            _fallingDuration = new float[MAX_FALLING];
            _fallingElapsed = new float[MAX_FALLING];
            _fallingDelay = new float[MAX_FALLING];
            _fallingColor = new Color[MAX_FALLING];

            _fallingMatrices = new Matrix4x4[MAX_FALLING];
            _fallingRenderColors = new Color[MAX_FALLING];
            _fallingRenderCount = 0;

            // Rising blocks
            _risingActive = new bool[MAX_RISING];
            _risingTarget = new Vector3[MAX_RISING];
            _risingStartY = new float[MAX_RISING];
            _risingDuration = new float[MAX_RISING];
            _risingElapsed = new float[MAX_RISING];
            _risingDelay = new float[MAX_RISING];
            _risingColor = new Color[MAX_RISING];
            _risingScaleY = new float[MAX_RISING];

            _risingMatrices = new Matrix4x4[MAX_RISING];
            _risingRenderColors = new Color[MAX_RISING];
            _risingRenderCount = 0;
        }

        // ===== PUBLIC ACCESSORS =====

        /// <summary>Number of falling blocks to render this frame.</summary>
        public int FallingRenderCount { get { return _fallingRenderCount; } }

        /// <summary>Number of rising blocks to render this frame.</summary>
        public int RisingRenderCount { get { return _risingRenderCount; } }

        // ===== SPAWN EFFECTS =====

        /// <summary>
        /// Trigger falling block effect for cluster obstacle placement.
        /// Blocks fall from 8-12 units above with stagger.
        /// Writes per-cell land times (delay+duration) into cellLandTimes starting at cellStart.
        /// </summary>
        public void SpawnClusterEffect(GridCoord[] cellPool, int cellStart, int cellCount,
            VisualizationConfig viz, float[] cellLandTimes)
        {
            Vector3 blockScale = viz.BlockScale;

            for (int i = 0; i < cellCount; i++)
            {
                int slot = FindFreeSlot(_fallingActive, MAX_FALLING);
                float delay = i * 0.05f;
                float duration = DeterministicRNG.NextFloat(0.4f, 0.6f);

                // Always record land time even if VFX pool is full
                cellLandTimes[cellStart + i] = delay + duration;

                if (slot < 0) continue;

                GridCoord cell = cellPool[cellStart + i];
                Vector3 targetPos = GridToWorld.ToWorld(cell);
                targetPos.y += blockScale.y * 0.5f;

                // Randomize start position above target
                float offsetX = (DeterministicRNG.NextFloat01() - 0.5f) * 2f;
                float offsetZ = (DeterministicRNG.NextFloat01() - 0.5f) * 2f;
                float height = DeterministicRNG.NextFloat(8f, 12f);

                Vector3 startPos = targetPos + new Vector3(offsetX, height, offsetZ);

                _fallingActive[slot] = true;
                _fallingStart[slot] = startPos;
                _fallingTarget[slot] = targetPos;
                _fallingDuration[slot] = duration;
                _fallingElapsed[slot] = 0f;
                _fallingDelay[slot] = delay;
                _fallingColor[slot] = CLUSTER_COLOR;
            }
        }

        /// <summary>
        /// Trigger rising block effect for barrier obstacle placement.
        /// Blocks rise from below ground in wave pattern.
        /// Writes per-cell land times (delay+duration) into cellLandTimes starting at cellStart.
        /// </summary>
        public void SpawnBarrierEffect(GridCoord[] cellPool, int cellStart, int cellCount,
            VisualizationConfig viz, float[] cellLandTimes)
        {
            Vector3 blockScale = viz.BlockScale;

            for (int i = 0; i < cellCount; i++)
            {
                int slot = FindFreeSlot(_risingActive, MAX_RISING);
                float delay = i * 0.08f;
                float duration = DeterministicRNG.NextFloat(0.3f, 0.5f);

                cellLandTimes[cellStart + i] = delay + duration;

                if (slot < 0) continue;

                GridCoord cell = cellPool[cellStart + i];
                Vector3 targetPos = GridToWorld.ToWorld(cell);
                targetPos.y += blockScale.y * 0.75f; // Barrier is 1.5x height

                _risingActive[slot] = true;
                _risingTarget[slot] = targetPos;
                _risingStartY[slot] = targetPos.y - 1.5f;
                _risingDuration[slot] = duration;
                _risingElapsed[slot] = 0f;
                _risingDelay[slot] = delay;
                _risingColor[slot] = BARRIER_COLOR;
                _risingScaleY[slot] = 0.5f * 1.5f; // Barrier: 1.5x height
            }
        }

        /// <summary>
        /// Trigger rising block effect for terrain distortion placement.
        /// Purple blocks rise from below in a ripple pattern from center outward.
        /// Writes per-cell land times (delay+duration) into cellLandTimes starting at cellStart.
        /// </summary>
        public void SpawnTerrainRisingEffect(GridCoord[] cellPool, int cellStart, int cellCount,
            GridCoord origin, VisualizationConfig viz, float[] cellLandTimes)
        {
            Vector3 blockScale = viz.BlockScale;

            for (int i = 0; i < cellCount; i++)
            {
                int slot = FindFreeSlot(_risingActive, MAX_RISING);

                GridCoord cell = cellPool[cellStart + i];

                // Calculate Chebyshev distance from center for ripple delay
                int dx = cell.X - origin.X;
                int dy = cell.Y - origin.Y;
                if (dx < 0) dx = -dx;
                if (dy < 0) dy = -dy;
                int chebyshev = dx > dy ? dx : dy;

                float delay = chebyshev * 0.1f;
                float duration = DeterministicRNG.NextFloat(0.3f, 0.4f);

                cellLandTimes[cellStart + i] = delay + duration;

                if (slot < 0) continue;

                Vector3 targetPos = GridToWorld.ToWorld(cell);
                targetPos.y += blockScale.y * 0.4f; // Terrain blocks are 0.8x height

                _risingActive[slot] = true;
                _risingTarget[slot] = targetPos;
                _risingStartY[slot] = targetPos.y - 1.0f;
                _risingDuration[slot] = duration;
                _risingElapsed[slot] = 0f;
                _risingDelay[slot] = delay;
                _risingColor[slot] = TERRAIN_RISING_COLOR;
                _risingScaleY[slot] = 0.5f * 0.8f; // Terrain: 0.8x height
            }
        }

        // ===== TICK =====

        /// <summary>Update all active effects.</summary>
        public void Tick(float dt)
        {
            TickFalling(dt);
            TickRising(dt);
        }

        private void TickFalling(float dt)
        {
            _fallingRenderCount = 0;

            for (int i = 0; i < MAX_FALLING; i++)
            {
                if (!_fallingActive[i]) continue;

                _fallingElapsed[i] += dt;

                // Wait for stagger delay
                if (_fallingElapsed[i] < _fallingDelay[i])
                    continue;

                float animTime = _fallingElapsed[i] - _fallingDelay[i];
                float t = animTime / _fallingDuration[i];

                if (t >= 1f)
                {
                    _fallingActive[i] = false;
                    continue;
                }

                // Ease-in (accelerating fall like gravity)
                float eased = t * t;
                Vector3 pos = Vector3.Lerp(_fallingStart[i], _fallingTarget[i], eased);

                _fallingMatrices[_fallingRenderCount] = Matrix4x4.TRS(
                    pos, Quaternion.identity,
                    new Vector3(0.9f, 0.5f, 0.9f));
                _fallingRenderColors[_fallingRenderCount] = _fallingColor[i];
                _fallingRenderCount++;
            }
        }

        private void TickRising(float dt)
        {
            _risingRenderCount = 0;

            for (int i = 0; i < MAX_RISING; i++)
            {
                if (!_risingActive[i]) continue;

                _risingElapsed[i] += dt;

                if (_risingElapsed[i] < _risingDelay[i])
                    continue;

                float animTime = _risingElapsed[i] - _risingDelay[i];
                float t = animTime / _risingDuration[i];

                if (t >= 1f)
                {
                    _risingActive[i] = false;
                    continue;
                }

                // Ease-out (decelerating rise)
                float eased = 1f - (1f - t) * (1f - t);
                float currentY = Mathf.Lerp(_risingStartY[i], _risingTarget[i].y, eased);
                float scaleY = Mathf.Lerp(0f, 1f, eased);

                Vector3 pos = _risingTarget[i];
                pos.y = currentY;

                _risingMatrices[_risingRenderCount] = Matrix4x4.TRS(
                    pos, Quaternion.identity,
                    new Vector3(0.9f, _risingScaleY[i] * scaleY, 0.9f));
                _risingRenderColors[_risingRenderCount] = _risingColor[i];
                _risingRenderCount++;
            }
        }

        // ===== RENDER DATA =====

        /// <summary>Get falling block render data. Returns count.</summary>
        public int GetFallingRenderData(Matrix4x4[] matrices, Color[] colors)
        {
            for (int i = 0; i < _fallingRenderCount; i++)
            {
                matrices[i] = _fallingMatrices[i];
                colors[i] = _fallingRenderColors[i];
            }
            return _fallingRenderCount;
        }

        /// <summary>Get rising block render data. Returns count.</summary>
        public int GetRisingRenderData(Matrix4x4[] matrices, Color[] colors)
        {
            for (int i = 0; i < _risingRenderCount; i++)
            {
                matrices[i] = _risingMatrices[i];
                colors[i] = _risingRenderColors[i];
            }
            return _risingRenderCount;
        }

        // ===== HELPERS =====

        private static int FindFreeSlot(bool[] active, int maxSize)
        {
            for (int i = 0; i < maxSize; i++)
            {
                if (!active[i]) return i;
            }
            return -1;
        }

        /// <summary>Deactivate all effects.</summary>
        public void Reset()
        {
            for (int i = 0; i < MAX_FALLING; i++) _fallingActive[i] = false;
            for (int i = 0; i < MAX_RISING; i++) _risingActive[i] = false;
            _fallingRenderCount = 0;
            _risingRenderCount = 0;
        }
    }
}
