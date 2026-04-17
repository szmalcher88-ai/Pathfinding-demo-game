// EnergyBeamController.cs — Sci-Fi Reactor: dual-layer energy beam
// Two LineRenderers: outer wide glow + inner bright core beam.
// Width driven by a normalized metric (RPM or tower progress).

using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Controls a dual-layer energy beam connecting the AI core to a strategy sphere.
    /// Outer LineRenderer: wide, transparent glow. Inner: thin, bright core.
    /// Width scales with a metric value. Positions update every frame.
    /// </summary>
    public class EnergyBeamController : MonoBehaviour
    {
        // ===== CONFIGURATION =====

        [Header("Beam")]
        [SerializeField] [Tooltip("Minimum outer beam width at zero metric")]
        private float minWidth = 0.06f;

        [SerializeField] [Tooltip("Maximum outer beam width at full metric")]
        private float maxWidth = 0.15f;

        [Header("Smoothing")]
        [SerializeField] [Tooltip("Lerp speed for width changes")]
        private float lerpSpeed = 2f;

        // ===== CHILD REFERENCES =====

        [Header("References")]
        [Tooltip("Inner core beam LineRenderer (child)")]
        public LineRenderer InnerBeam;

        // ===== STATE =====

        private float _currentWidth;
        private float _targetWidth;
        private bool _initialized;

        // ===== CACHED REFERENCES =====

        private LineRenderer _outerBeam;
        private Transform _coreTransform;
        private Transform _sphereTransform;

        // ===== INITIALIZATION =====

        /// <summary>
        /// Initialize beam with core and sphere transforms.
        /// </summary>
        public void Initialize(Transform core, Transform sphere)
        {
            _coreTransform = core;
            _sphereTransform = sphere;

            _outerBeam = GetComponent<LineRenderer>();
            if (_outerBeam == null)
            {
                Debug.LogError("[EnergyBeam] No outer LineRenderer on " + gameObject.name);
                return;
            }

            _outerBeam.positionCount = 2;
            _currentWidth = minWidth;
            _targetWidth = minWidth;
            _outerBeam.startWidth = minWidth;
            _outerBeam.endWidth = minWidth * 0.6f;

            if (InnerBeam != null)
            {
                InnerBeam.positionCount = 2;
                InnerBeam.startWidth = minWidth * 0.3f;
                InnerBeam.endWidth = minWidth * 0.15f;
            }

            _initialized = true;
        }

        // ===== PUBLIC API =====

        /// <summary>
        /// Set beam intensity from a normalized metric value (0-1).
        /// </summary>
        public void SetIntensity(float normalizedMetric)
        {
            if (normalizedMetric < 0f) normalizedMetric = 0f;
            if (normalizedMetric > 1f) normalizedMetric = 1f;

            _targetWidth = Mathf.Lerp(minWidth, maxWidth, normalizedMetric);
        }

        // ===== UPDATE =====

        private void Update()
        {
            if (!_initialized) return;

            float dt = Time.deltaTime;

            // Smooth width transition
            _currentWidth = Mathf.Lerp(_currentWidth, _targetWidth, dt * lerpSpeed);

            // Outer glow beam (wide, transparent)
            _outerBeam.startWidth = _currentWidth;
            _outerBeam.endWidth = _currentWidth * 0.6f;

            // Inner core beam (thin, bright)
            if (InnerBeam != null)
            {
                InnerBeam.startWidth = _currentWidth * 0.3f;
                InnerBeam.endWidth = _currentWidth * 0.15f;
            }

            // Update positions every frame (spheres orbit)
            if (_coreTransform != null && _sphereTransform != null)
            {
                Vector3 corePos = _coreTransform.position;
                Vector3 spherePos = _sphereTransform.position;

                _outerBeam.SetPosition(0, corePos);
                _outerBeam.SetPosition(1, spherePos);

                if (InnerBeam != null)
                {
                    InnerBeam.SetPosition(0, corePos);
                    InnerBeam.SetPosition(1, spherePos);
                }
            }
        }
    }
}
