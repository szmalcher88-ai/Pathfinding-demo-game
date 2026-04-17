// EnergyStreamController.cs - Sprint 4: MetaArchitect Decision Visualization
// Controls a single particle stream flowing into the AI core.
// Two instances: Delivery Rate (blue-white) and Tower Progress (orange-gold).

using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Controls one energy stream particle system that feeds into the AI core.
    /// Emission rate driven by a metric value (RPM or tower progress).
    /// Polls intensity periodically (not every frame) and smoothly transitions.
    /// </summary>
    public class EnergyStreamController : MonoBehaviour
    {
        // ===== CONFIGURATION =====

        [Header("Stream")]
        [SerializeField] [Tooltip("Base emission rate (particles/sec) at zero metric")]
        private float baseRate = 5f;

        [SerializeField] [Tooltip("Scale factor applied to normalized metric (0-1) for emission")]
        private float metricScale = 45f;

        [SerializeField] [Tooltip("Maximum emission rate (particles/sec)")]
        private float maxRate = 50f;

        [Header("Smoothing")]
        [SerializeField] [Tooltip("Lerp speed for emission changes")]
        private float lerpSpeed = 2f;

        // ===== STATE =====

        private float _currentRate;
        private float _targetRate;
        private bool _initialized;

        // ===== CACHED REFERENCES =====

        private ParticleSystem _particleSystem;
        private ParticleSystem.EmissionModule _emission;

        // ===== INITIALIZATION =====

        /// <summary>
        /// Editor-time Initialize (called from SceneSetup).
        /// At runtime, Awake handles caching.
        /// </summary>
        public void Initialize()
        {
            CacheReferences();
        }

        private void Awake()
        {
            CacheReferences();
        }

        private void CacheReferences()
        {
            _particleSystem = GetComponent<ParticleSystem>();
            if (_particleSystem == null)
            {
                Debug.LogError("[EnergyStream] No ParticleSystem on " + gameObject.name);
                return;
            }

            _emission = _particleSystem.emission;
            _currentRate = baseRate;
            _targetRate = baseRate;
            _emission.rateOverTime = baseRate;
            _initialized = true;

            Debug.Log(string.Concat("[EnergyStream] ", gameObject.name,
                " initialized: active=", gameObject.activeInHierarchy.ToString(),
                " particles=", (_particleSystem != null).ToString()));
        }

        // ===== PUBLIC API =====

        /// <summary>
        /// Set the target intensity from a metric value (0-1 normalized).
        /// Called by MetaArchitectVisualizer on its poll interval.
        /// </summary>
        public void SetIntensity(float normalizedMetric)
        {
            if (normalizedMetric < 0f) normalizedMetric = 0f;
            if (normalizedMetric > 1f) normalizedMetric = 1f;

            _targetRate = baseRate + normalizedMetric * metricScale;
            if (_targetRate > maxRate) _targetRate = maxRate;
        }

        /// <summary>
        /// Update the stream target position to aim particles at the core.
        /// Called when core position changes.
        /// </summary>
        public void SetCorePosition(Vector3 coreWorldPos)
        {
            if (_particleSystem == null) return;

            Vector3 dir = coreWorldPos - transform.position;
            if (dir.sqrMagnitude > 0.01f)
            {
                transform.rotation = Quaternion.LookRotation(dir);
            }
        }

        // ===== UPDATE =====

        private void Update()
        {
            if (!_initialized) return;

            float dt = Time.deltaTime;

            // Smooth emission rate transition
            _currentRate = Mathf.Lerp(_currentRate, _targetRate, dt * lerpSpeed);
            _emission.rateOverTime = _currentRate;
        }
    }
}
