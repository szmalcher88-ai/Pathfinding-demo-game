// DeterministicRNG.cs - Phase 1: Grid Architecture
// Static deterministic RNG wrapper — ALL randomization in the project uses this

using System.Runtime.CompilerServices;
using Unity.Mathematics;

namespace NeuralArchitects
{
    /// <summary>
    /// Static deterministic RNG. All randomization must go through this class.
    /// Critical for Phase 4 split-screen deterministic replay.
    /// </summary>
    public static class DeterministicRNG
    {
        // ===== STATE =====

        private static Random _main;
        private static bool _initialized;

        // ===== INITIALIZATION =====

        /// <summary>
        /// Initialize the master RNG with a seed. Must be called before any other method.
        /// </summary>
        public static void Init(uint seed)
        {
            // Random(0) is invalid in Unity.Mathematics.Random, ensure non-zero
            _main = new Random(seed == 0 ? 1u : seed);
            _initialized = true;
        }

        /// <summary>
        /// Re-initialize with a new seed. Resets all state.
        /// </summary>
        public static void Reset(uint seed)
        {
            Init(seed);
        }

        // ===== ACCESS =====

        /// <summary>
        /// Reference to the master RNG instance.
        /// </summary>
        public static ref Random Main
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
#if UNITY_EDITOR
                if (!_initialized)
                {
                    UnityEngine.Debug.LogError("DeterministicRNG.Main accessed before Init()!");
                    Init(12345);
                }
#endif
                return ref _main;
            }
        }

        /// <summary>
        /// Whether Init() has been called.
        /// </summary>
        public static bool IsInitialized
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get { return _initialized; }
        }

        // ===== CHILD RNG =====

        /// <summary>
        /// Create a deterministic child RNG from the master seed and an ID.
        /// Same master seed + same ID always produces the same child sequence.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Random CreateChildRNG(int id)
        {
            uint childSeed = _main.NextUInt() ^ (uint)id;
            return new Random(childSeed == 0 ? 1u : childSeed);
        }

        // ===== CONVENIENCE WRAPPERS =====

        /// <summary>
        /// Random int in range [min, max).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int NextInt(int min, int max)
        {
            return _main.NextInt(min, max);
        }

        /// <summary>
        /// Random float in range [min, max).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float NextFloat(float min, float max)
        {
            return _main.NextFloat(min, max);
        }

        /// <summary>
        /// Random float in range [0, 1).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float NextFloat01()
        {
            return _main.NextFloat();
        }

        /// <summary>
        /// Random uint.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static uint NextUInt()
        {
            return _main.NextUInt();
        }
    }
}
