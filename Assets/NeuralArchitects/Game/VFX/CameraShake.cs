// CameraShake.cs - Sprint 2B-3: Earthquake Visual Event System
// Applies additive position offset to camera during earthquake.
// Uses [DefaultExecutionOrder(100)] to run AFTER CameraController (default 0).

using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Applies additive position shake offset to the camera.
    /// Runs after CameraController via execution order.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class CameraShake : MonoBehaviour
    {
        // ===== CONFIGURATION =====

        [Header("Defaults")]
        [Tooltip("Default shake intensity (units)")]
        [SerializeField]
        private float _defaultIntensity = 0.3f;

        // ===== STATE =====

        private bool _isShaking;
        private float _intensity;
        private float _duration;
        private float _elapsed;
        private float _seedX;
        private float _seedY;

        // ===== PUBLIC API =====

        /// <summary>
        /// Whether the camera is currently shaking.
        /// </summary>
        public bool IsShaking { get { return _isShaking; } }

        /// <summary>
        /// Start camera shake with specified intensity and duration.
        /// </summary>
        public void StartShake(float intensity, float duration)
        {
            _intensity = intensity;
            _duration = duration;
            _elapsed = 0f;
            _isShaking = true;

            // Deterministic Perlin seeds for reproducibility
            _seedX = DeterministicRNG.NextFloat01() * 100f;
            _seedY = DeterministicRNG.NextFloat01() * 100f;
        }

        /// <summary>
        /// Stop camera shake immediately.
        /// </summary>
        public void StopShake()
        {
            _isShaking = false;
        }

        // ===== LATE UPDATE =====

        private void LateUpdate()
        {
            if (!_isShaking) return;

            _elapsed += Time.deltaTime;
            if (_elapsed >= _duration)
            {
                StopShake();
                return;
            }

            // Linear decay: full intensity at start, zero at end
            float decay = 1f - (_elapsed / _duration);

            // Perlin noise for smooth, natural-looking shake (25 Hz frequency)
            float offsetX = (Mathf.PerlinNoise(_seedX + _elapsed * 25f, 0f) - 0.5f)
                * 2f * _intensity * decay;
            float offsetY = (Mathf.PerlinNoise(0f, _seedY + _elapsed * 25f) - 0.5f)
                * 2f * _intensity * decay;

            // Additive offset — CameraController already set position earlier this frame
            transform.position += new Vector3(offsetX, offsetY, 0f);
        }
    }
}
