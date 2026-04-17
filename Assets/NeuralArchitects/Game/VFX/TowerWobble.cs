// TowerWobble.cs - Sprint 2B-4: Earthquake Visual Polish
// Calculates a damped sine oscillation offset applied to all tower blocks
// during an earthquake. Plain C# class — NOT a MonoBehaviour.

using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Computes a damped sinusoidal offset for tower wobble during earthquakes.
    /// Output is a Vector3 applied to TowerRenderer's instanced matrices.
    /// </summary>
    public class TowerWobble
    {
        // ===== CONFIGURATION =====

        private const float AMPLITUDE = 0.15f;      // Max displacement (units)
        private const float FREQUENCY = 8f;          // Oscillation frequency (Hz)
        private const float DAMPING = 5f;            // Exponential decay rate
        private const float DURATION = 0.80f;        // Wobble duration (matches shake)

        // ===== STATE =====

        private bool _isActive;
        private float _elapsed;
        private Vector3 _currentOffset;

        // ===== PUBLIC API =====

        /// <summary>
        /// Whether the wobble is currently active.
        /// </summary>
        public bool IsActive { get { return _isActive; } }

        /// <summary>
        /// Current wobble offset to apply to tower rendering.
        /// </summary>
        public Vector3 CurrentOffset { get { return _currentOffset; } }

        /// <summary>
        /// Start the wobble effect.
        /// </summary>
        public void Start()
        {
            _isActive = true;
            _elapsed = 0f;
            _currentOffset = Vector3.zero;
        }

        /// <summary>
        /// Advance the wobble animation.
        /// </summary>
        public void Tick(float dt)
        {
            if (!_isActive) return;

            _elapsed += dt;

            if (_elapsed >= DURATION)
            {
                _isActive = false;
                _currentOffset = Vector3.zero;
                return;
            }

            // Damped sine: A * sin(2π * f * t) * e^(-d * t)
            float decay = Mathf.Exp(-DAMPING * _elapsed);
            float sine = Mathf.Sin(2f * Mathf.PI * FREQUENCY * _elapsed);
            float offsetY = AMPLITUDE * sine * decay;

            // Slight horizontal sway (half amplitude, offset phase)
            float sway = AMPLITUDE * 0.3f * Mathf.Sin(2f * Mathf.PI * FREQUENCY * 0.7f * _elapsed) * decay;

            _currentOffset = new Vector3(sway, offsetY, 0f);
        }

        /// <summary>
        /// Stop the wobble immediately.
        /// </summary>
        public void Stop()
        {
            _isActive = false;
            _currentOffset = Vector3.zero;
        }
    }
}
