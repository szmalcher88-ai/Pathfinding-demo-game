// MetaArchitectVisualizer.cs — Sci-Fi Reactor: AI brain visualization
// Main controller. Polls MetaArchitect every 15s, drives spheres,
// aura billboard, and decision pulse wave.
// READ-ONLY access to all AI systems.

using UnityEngine;
using Debug = UnityEngine.Debug;

namespace NeuralArchitects
{
    /// <summary>
    /// Visualization snapshot of MetaArchitect state at decision time.
    /// </summary>
    public struct VisualizationSnapshot
    {
        public float[] ExploitScores;
        public float[] ExploreScores;
        public int SelectedArm;
        public float DeliveryRate;
        public float TowerProgress;
        public float LastReward;
    }

    /// <summary>
    /// Main controller for the MetaArchitect sci-fi reactor visualization.
    /// </summary>
    public class MetaArchitectVisualizer : MonoBehaviour
    {
        // ===== CONSTANTS =====

        private const int NUM_ARMS = 3;
        private const float MIN_CORE_HEIGHT = 3f;
        private const float CORE_OFFSET_LAYERS = 6f;

        // ===== CONFIGURATION =====

        [Header("Positioning")]
        [SerializeField] private float positionLerpSpeed = 2f;

        [Header("Transition")]
        [SerializeField] private float transitionDuration = 5f;

        // ===== REFERENCES =====

        [Header("Child References")]
        public MeshRenderer CoreRenderer;
        public MeshRenderer CoreInnerRenderer;
        public StrategySphereController[] Spheres;

        [Tooltip("Aura billboard quad transform")]
        public Transform AuraTransform;
        public MeshRenderer AuraRenderer;

        [Tooltip("Decision pulse ring transform")]
        public Transform PulseRingTransform;
        public MeshRenderer PulseRingRenderer;

        // ===== SYSTEM REFERENCES =====

        private MetaArchitectController _metaArchitect;
        private MetricsCollector _metrics;
        private TowerBuilder _towerBuilder;
        private BuildingConfig _buildingConfig;
        private VisualizationConfig _vizConfig;

        // ===== STATE =====

        private VisualizationSnapshot _current;
        private VisualizationSnapshot _target;
        private float _transitionProgress;
        private int _lastKnownDecisionCount;
        private bool _initialized;
        private bool _disabled;

        // Core positioning
        private float _currentCoreY;
        private float _targetCoreY;
        private float _towerCenterX;
        private float _towerCenterZ;

        // Core material
        private MaterialPropertyBlock _corePropBlock;
        private MaterialPropertyBlock _coreInnerPropBlock;
        private Color _coreBaseColor;
        private float _coreEmission;

        // Arm tracking
        private int _lastLoggedArm = -1;
        private static readonly string[] ARM_NAMES = { "Conservative", "Balanced", "Aggressive" };

        // Core flash
        private float _coreFlashTimer;
        private const float CORE_FLASH_DURATION = 1.0f;
        private const float CORE_FLASH_PEAK = 6f;
        private const float CORE_NORMAL_EMISSION = 2f;

        // Aura billboard
        private Transform _cachedCamera;

        // Decision pulse
        private float _pulseTimer;
        private const float PULSE_DURATION = 0.8f;
        private const float PULSE_MAX_SCALE = 5f;
        private MaterialPropertyBlock _pulsePropBlock;
        private Color _pulseColor;

        // Cached transform
        private Transform _transform;

        // ===== INITIALIZATION =====

        public void Initialize(
            MetaArchitectController metaArchitect,
            MetricsCollector metrics,
            TowerBuilder towerBuilder,
            BuildingConfig buildingConfig,
            VisualizationConfig vizConfig)
        {
            _metaArchitect = metaArchitect;
            _metrics = metrics;
            _towerBuilder = towerBuilder;
            _buildingConfig = buildingConfig;
            _vizConfig = vizConfig;
            _transform = transform;

            if (_metaArchitect == null)
            {
                _disabled = true;
                gameObject.SetActive(false);
                Debug.Log("[MetaArchitectViz] MetaArchitect is null — visualization disabled");
                return;
            }

            // Cache camera
            Camera mainCam = Camera.main;
            if (mainCam != null)
                _cachedCamera = mainCam.transform;

            _towerCenterX = _buildingConfig.TowerCenterX * _vizConfig.CellSize;
            _towerCenterZ = _buildingConfig.TowerCenterY * _vizConfig.CellSize;

            _current.ExploitScores = new float[NUM_ARMS];
            _current.ExploreScores = new float[NUM_ARMS];
            _target.ExploitScores = new float[NUM_ARMS];
            _target.ExploreScores = new float[NUM_ARMS];

            _transitionProgress = 1f;
            _lastKnownDecisionCount = 0;

            // Core material setup
            _corePropBlock = new MaterialPropertyBlock();
            _coreInnerPropBlock = new MaterialPropertyBlock();
            _coreBaseColor = new Color(1f, 0.95f, 0.7f); // White-gold
            _coreEmission = CORE_NORMAL_EMISSION;

            if (CoreRenderer != null)
            {
                CoreRenderer.material.EnableKeyword("_EMISSION");
                CoreRenderer.GetPropertyBlock(_corePropBlock);
                _corePropBlock.SetColor("_EmissionColor", _coreBaseColor * _coreEmission);
                CoreRenderer.SetPropertyBlock(_corePropBlock);
            }

            if (CoreInnerRenderer != null)
            {
                CoreInnerRenderer.material.EnableKeyword("_EMISSION");
                CoreInnerRenderer.GetPropertyBlock(_coreInnerPropBlock);
                _coreInnerPropBlock.SetColor("_EmissionColor", _coreBaseColor * 3f);
                CoreInnerRenderer.SetPropertyBlock(_coreInnerPropBlock);
            }

            // Set initial position
            float initialHeight = MIN_CORE_HEIGHT * _vizConfig.LayerHeight;
            _currentCoreY = initialHeight;
            _targetCoreY = initialHeight;
            _transform.position = new Vector3(_towerCenterX, initialHeight, _towerCenterZ);

            // Pulse ring setup
            _pulsePropBlock = new MaterialPropertyBlock();
            _pulseTimer = -1f;
            _pulseColor = _coreBaseColor;
            if (PulseRingTransform != null)
                PulseRingTransform.gameObject.SetActive(false);

            _initialized = true;

            Debug.Log(string.Concat("[MetaArchitectViz] Reactor initialized — core at (",
                _towerCenterX.ToString("F1"), ", ", initialHeight.ToString("F1"),
                ", ", _towerCenterZ.ToString("F1"), ")"));
        }

        // ===== UPDATE =====

        private void Update()
        {
            if (!_initialized || _disabled) return;

            float dt = Time.deltaTime;

            // Check for new MetaArchitect decision
            int currentDecisions = _metaArchitect.DecisionCount;
            if (currentDecisions > _lastKnownDecisionCount)
            {
                _lastKnownDecisionCount = currentDecisions;
                CaptureSnapshot();

                _coreFlashTimer = CORE_FLASH_DURATION;

                // Trigger pulse wave
                TriggerPulseWave();

                int newArm = _target.SelectedArm;
                if (newArm != _lastLoggedArm)
                {
                    string armName = (newArm >= 0 && newArm < ARM_NAMES.Length)
                        ? ARM_NAMES[newArm] : "Unknown";
                    Debug.Log(string.Concat("[Viz] Active arm changed to ",
                        newArm.ToString(), " (", armName, ")"));
                    _lastLoggedArm = newArm;
                }
            }

            // Advance interpolation
            if (_transitionProgress < 1f)
            {
                _transitionProgress += dt / transitionDuration;
                if (_transitionProgress > 1f) _transitionProgress = 1f;
                InterpolateSnapshots();
            }

            // Core position
            float towerHeight = (_towerBuilder.HighestBuiltLayer + CORE_OFFSET_LAYERS)
                * _vizConfig.LayerHeight;
            if (towerHeight < MIN_CORE_HEIGHT * _vizConfig.LayerHeight)
                towerHeight = MIN_CORE_HEIGHT * _vizConfig.LayerHeight;

            _targetCoreY = towerHeight;
            _currentCoreY = Mathf.Lerp(_currentCoreY, _targetCoreY, dt * positionLerpSpeed);
            _transform.position = new Vector3(_towerCenterX, _currentCoreY, _towerCenterZ);

            UpdateCoreGlow(dt);
            UpdatePulseWave(dt);
        }

        private void LateUpdate()
        {
            if (!_initialized || _disabled) return;

            // Aura billboard: face camera
            if (AuraTransform != null && _cachedCamera != null)
            {
                AuraTransform.LookAt(_cachedCamera);
            }
        }

        // ===== SNAPSHOT =====

        private void CaptureSnapshot()
        {
            for (int i = 0; i < NUM_ARMS; i++)
            {
                _current.ExploitScores[i] = Mathf.Lerp(
                    _current.ExploitScores[i], _target.ExploitScores[i], _transitionProgress);
                _current.ExploreScores[i] = Mathf.Lerp(
                    _current.ExploreScores[i], _target.ExploreScores[i], _transitionProgress);
            }
            _current.SelectedArm = _target.SelectedArm;
            _current.DeliveryRate = Mathf.Lerp(
                _current.DeliveryRate, _target.DeliveryRate, _transitionProgress);
            _current.TowerProgress = Mathf.Lerp(
                _current.TowerProgress, _target.TowerProgress, _transitionProgress);

            _target.SelectedArm = _metaArchitect.LastSelectedArm;
            _target.LastReward = _metaArchitect.GetLastReward();

            for (int i = 0; i < NUM_ARMS; i++)
            {
                _target.ExploitScores[i] = _metaArchitect.GetExploitScore(i);
                _target.ExploreScores[i] = _metaArchitect.GetExploreScore(i);
            }

            _target.DeliveryRate = _metrics.CurrentRPM;

            int highestLayer = _towerBuilder.HighestBuiltLayer;
            float fillOnHighest = _towerBuilder.GetLayerFillRatio(highestLayer);
            int maxLayers = _buildingConfig.MaxLayers;
            _target.TowerProgress = maxLayers > 0
                ? (highestLayer + fillOnHighest) / maxLayers
                : 0f;

            _transitionProgress = 0f;

            // Set pulse color to selected arm's color
            int arm = _target.SelectedArm;
            Color[] armColors = {
                new Color(0.2f, 1f, 0.6f),  // Conservative → lime-teal
                new Color(0f, 0.8f, 1f),     // Balanced → cyan
                new Color(0.9f, 0.1f, 0.2f)  // Aggressive → crimson
            };
            _pulseColor = (arm >= 0 && arm < armColors.Length) ? armColors[arm] : _coreBaseColor;
        }

        // ===== INTERPOLATION =====

        private void InterpolateSnapshots()
        {
            float t = _transitionProgress;
            if (Spheres == null) return;

            int[] armToSphere = { 2, 0, 1 };

            for (int arm = 0; arm < NUM_ARMS; arm++)
            {
                int sphereIdx = armToSphere[arm];
                if (sphereIdx >= Spheres.Length || Spheres[sphereIdx] == null) continue;

                float exploit = Mathf.Lerp(
                    _current.ExploitScores[arm], _target.ExploitScores[arm], t);
                float explore = Mathf.Lerp(
                    _current.ExploreScores[arm], _target.ExploreScores[arm], t);

                float normalizedExploit = exploit > 0f
                    ? exploit / (exploit + 1f)
                    : 0f;

                bool isSelected = _target.SelectedArm == arm;
                Spheres[sphereIdx].SetTargetState(normalizedExploit, explore, isSelected);
            }
        }

        // ===== CORE GLOW =====

        private void UpdateCoreGlow(float dt)
        {
            float targetEmission = CORE_NORMAL_EMISSION;
            if (_coreFlashTimer > 0f)
            {
                _coreFlashTimer -= dt;
                float flashT = _coreFlashTimer / CORE_FLASH_DURATION;
                targetEmission = Mathf.Lerp(CORE_NORMAL_EMISSION, CORE_FLASH_PEAK, flashT);
            }

            _coreEmission = Mathf.Lerp(_coreEmission, targetEmission, dt * 4f);

            // Breathing pulse
            float pulse = 1f + 0.15f * Mathf.Sin(Time.time * 2f);

            // Outer core (transparent shell)
            if (CoreRenderer != null)
            {
                CoreRenderer.GetPropertyBlock(_corePropBlock);
                _corePropBlock.SetColor("_EmissionColor", _coreBaseColor * _coreEmission * pulse * 0.5f);
                CoreRenderer.SetPropertyBlock(_corePropBlock);
            }

            // Inner core (bright emissive)
            if (CoreInnerRenderer != null)
            {
                CoreInnerRenderer.GetPropertyBlock(_coreInnerPropBlock);
                _coreInnerPropBlock.SetColor("_EmissionColor", _coreBaseColor * _coreEmission * pulse * 1.5f);
                CoreInnerRenderer.SetPropertyBlock(_coreInnerPropBlock);
            }

            // Aura intensity
            if (AuraRenderer != null)
            {
                float auraAlpha = 0.06f + 0.02f * Mathf.Sin(Time.time * 1.5f);
                if (_coreFlashTimer > 0f)
                    auraAlpha = 0.15f;

                // Use SetColor for aura since it's a transparent material
                Color auraColor = new Color(_coreBaseColor.r, _coreBaseColor.g, _coreBaseColor.b, auraAlpha);
                AuraRenderer.GetPropertyBlock(_corePropBlock);
                _corePropBlock.SetColor("_BaseColor", auraColor);
                AuraRenderer.SetPropertyBlock(_corePropBlock);
            }
        }

        // ===== DECISION PULSE WAVE =====

        private void TriggerPulseWave()
        {
            _pulseTimer = PULSE_DURATION;
            if (PulseRingTransform != null)
            {
                PulseRingTransform.gameObject.SetActive(true);
                PulseRingTransform.localScale = Vector3.zero;
            }
        }

        private void UpdatePulseWave(float dt)
        {
            if (_pulseTimer <= 0f) return;
            if (PulseRingTransform == null) return;

            _pulseTimer -= dt;
            float t = 1f - (_pulseTimer / PULSE_DURATION); // 0→1

            // Expand ring
            float scale = t * PULSE_MAX_SCALE;
            PulseRingTransform.localScale = new Vector3(scale, 0.02f, scale);

            // Fade out alpha
            float alpha = (1f - t) * 0.3f;

            if (PulseRingRenderer != null)
            {
                PulseRingRenderer.GetPropertyBlock(_pulsePropBlock);
                Color c = new Color(_pulseColor.r, _pulseColor.g, _pulseColor.b, alpha);
                _pulsePropBlock.SetColor("_BaseColor", c);
                _pulsePropBlock.SetColor("_EmissionColor", _pulseColor * alpha * 3f);
                PulseRingRenderer.SetPropertyBlock(_pulsePropBlock);
            }

            if (_pulseTimer <= 0f)
            {
                PulseRingTransform.gameObject.SetActive(false);
            }
        }

        // ===== STATIC HELPERS =====

        /// <summary>
        /// Generate a soft radial gradient texture for the aura billboard.
        /// </summary>
        public static Texture2D GenerateAuraTexture(int size, Color color)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            float center = size * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - center) / center;
                    float dy = (y - center) / center;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);

                    float a = 1f - Mathf.Clamp01(dist);
                    a *= a; // Squared falloff for softness

                    tex.SetPixel(x, y, new Color(color.r, color.g, color.b, a * 0.15f));
                }
            }

            tex.Apply();
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            return tex;
        }
    }
}
