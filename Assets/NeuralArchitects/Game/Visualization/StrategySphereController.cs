// StrategySphereController.cs — Sci-Fi Reactor: multi-layer energy orb
// Controls orbit, scale, glow, inner emissive core, and transparent outer shell.

using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Controls one strategy energy orb orbiting the AI reactor core.
    /// Each orb consists of an outer transparent shell (this object)
    /// and an inner bright emissive sphere.
    /// </summary>
    public class StrategySphereController : MonoBehaviour
    {
        // ===== CONFIGURATION =====

        [Header("Orbit")]
        [SerializeField] [Tooltip("Radius of orbit around core")]
        private float orbitRadius = 4f;

        [SerializeField] [Tooltip("Base rotation speed (radians/sec)")]
        private float baseOrbitSpeed = 0.5f;

        [SerializeField] [Tooltip("Exploration score multiplier on orbit speed")]
        private float exploreFactor = 0.5f;

        [SerializeField] [Tooltip("Maximum orbit speed (caps explore-driven acceleration)")]
        private float maxOrbitSpeed = 2.0f;

        [SerializeField] [Tooltip("Vertical bob amplitude")]
        private float verticalBob = 0.5f;

        [Header("Scale")]
        [SerializeField] [Tooltip("Minimum sphere scale (low confidence)")]
        private float minScale = 0.8f;

        [SerializeField] [Tooltip("Maximum sphere scale (high confidence)")]
        private float maxScale = 2.0f;

        [Header("Glow")]
        [SerializeField] [Tooltip("Emission intensity when inactive")]
        private float minEmission = 1.5f;

        [SerializeField] [Tooltip("Emission intensity when active")]
        private float maxEmission = 3.5f;

        [Header("Smoothing")]
        [SerializeField] [Tooltip("Lerp speed for scale and emission changes")]
        private float lerpSpeed = 2f;

        // ===== IDENTITY (serialized — survives editor→play transition) =====

        [Header("Identity (set by SceneSetup)")]
        [SerializeField] private Color baseColor = Color.white;
        [SerializeField] private float phaseOffset;

        // ===== CHILD REFERENCES (set by SceneSetup) =====

        [Header("Child References")]
        [Tooltip("Inner emissive sphere")]
        public MeshRenderer InnerRenderer;

        // ===== STATE =====

        private float _currentEmission;
        private float _targetEmission;
        private float _currentScale;
        private float _targetScale;
        private float _currentOrbitSpeed;
        private float _targetOrbitSpeed;
        private float _accumulatedAngle;
        private bool _isSelected;

        // ===== CACHED REFERENCES =====

        private MeshRenderer _renderer;
        private MaterialPropertyBlock _propBlock;
        private MaterialPropertyBlock _innerPropBlock;
        private Transform _transform;
        private bool _initialized;

        // ===== INITIALIZATION =====

        /// <summary>
        /// Set sphere identity at editor time (SceneSetup).
        /// Values are serialized and survive into Play Mode.
        /// </summary>
        public void Initialize(Color color, float phase)
        {
            baseColor = color;
            phaseOffset = phase;
        }

        private void Awake()
        {
            _transform = transform;
            _renderer = GetComponent<MeshRenderer>();
            if (_renderer == null)
            {
                Debug.LogError("[StrategySphere] No MeshRenderer on " + gameObject.name);
                return;
            }

            _propBlock = new MaterialPropertyBlock();
            _innerPropBlock = new MaterialPropertyBlock();

            // Ensure emission keyword
            _renderer.material.EnableKeyword("_EMISSION");
            if (InnerRenderer != null)
                InnerRenderer.material.EnableKeyword("_EMISSION");

            _currentEmission = minEmission;
            _targetEmission = minEmission;
            _currentScale = minScale;
            _targetScale = minScale;
            _currentOrbitSpeed = baseOrbitSpeed;
            _targetOrbitSpeed = baseOrbitSpeed;
            _accumulatedAngle = phaseOffset;
            _isSelected = false;

            // Set initial emission on outer shell
            _renderer.GetPropertyBlock(_propBlock);
            _propBlock.SetColor("_EmissionColor", baseColor * minEmission * 0.3f);
            _renderer.SetPropertyBlock(_propBlock);

            // Set initial emission on inner core (brighter)
            if (InnerRenderer != null)
            {
                InnerRenderer.GetPropertyBlock(_innerPropBlock);
                _innerPropBlock.SetColor("_EmissionColor", baseColor * minEmission);
                InnerRenderer.SetPropertyBlock(_innerPropBlock);
            }

            _initialized = true;
        }

        // ===== PUBLIC API =====

        /// <summary>
        /// Update target visual state from interpolated visualization snapshot.
        /// </summary>
        public void SetTargetState(float normalizedExploitScore, float exploreScore, bool isSelectedArm)
        {
            _targetScale = Mathf.Lerp(minScale, maxScale, normalizedExploitScore);
            float rawSpeed = baseOrbitSpeed + exploreScore * exploreFactor;
            _targetOrbitSpeed = rawSpeed > maxOrbitSpeed ? maxOrbitSpeed : rawSpeed;
            _targetEmission = isSelectedArm ? maxEmission : minEmission;
            _isSelected = isSelectedArm;
        }

        // ===== UPDATE =====

        private void Update()
        {
            if (!_initialized) return;

            float dt = Time.deltaTime;

            // Smooth interpolation toward targets
            _currentScale = Mathf.Lerp(_currentScale, _targetScale, dt * lerpSpeed);
            _currentOrbitSpeed = Mathf.Lerp(_currentOrbitSpeed, _targetOrbitSpeed, dt * lerpSpeed);
            _currentEmission = Mathf.Lerp(_currentEmission, _targetEmission, dt * lerpSpeed);

            // Scale — active sphere has breathing pulse
            float s = _currentScale;
            if (_isSelected)
            {
                s *= 1.0f + 0.1f * Mathf.Sin(Time.time * 3f);
            }
            _transform.localScale = new Vector3(s, s, s);

            // Cap orbit speed after lerp
            if (_currentOrbitSpeed > maxOrbitSpeed) _currentOrbitSpeed = maxOrbitSpeed;

            // Accumulate angle incrementally
            _accumulatedAngle += _currentOrbitSpeed * dt;

            // Orbit position in local space (parent is AI Core root)
            float x = Mathf.Cos(_accumulatedAngle) * orbitRadius;
            float y = Mathf.Sin(_accumulatedAngle * 0.3f) * verticalBob;
            float z = Mathf.Sin(_accumulatedAngle) * orbitRadius;
            _transform.localPosition = new Vector3(x, y, z);

            // Emission glow — outer shell (transparent, subtle)
            float outerEmission = _currentEmission * 0.3f;
            if (_isSelected)
            {
                outerEmission *= 1.0f + 0.3f * Mathf.Sin(Time.time * 3f);
            }

            _renderer.GetPropertyBlock(_propBlock);
            _propBlock.SetColor("_EmissionColor", baseColor * outerEmission);
            _renderer.SetPropertyBlock(_propBlock);

            // Inner core — brighter but color-preserving emission
            if (InnerRenderer != null)
            {
                float innerEmission = _currentEmission * 0.7f;
                if (_isSelected)
                {
                    innerEmission *= 1.0f + 0.3f * Mathf.Sin(Time.time * 3f);
                }

                InnerRenderer.GetPropertyBlock(_innerPropBlock);
                _innerPropBlock.SetColor("_EmissionColor", baseColor * innerEmission);
                InnerRenderer.SetPropertyBlock(_innerPropBlock);
            }
        }
    }
}
