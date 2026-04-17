// BlockPlacementVFX.cs - Phase 5: Visual Polish
// Pooled particle effect system for block placement.
// Subscribes to SharedGrid.OnGridChanged, triggers subtle puff on Built flag.

using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Plays a subtle particle puff when blocks are placed on the tower.
    /// Manages a pre-allocated pool of ParticleSystem instances.
    /// </summary>
    public class BlockPlacementVFX : MonoBehaviour
    {
        // ===== CONFIGURATION =====

        [Header("Particle Settings")]
        [Tooltip("Number of ParticleSystem instances in the pool")]
        [Range(4, 32)]
        public int PoolSize = 16;

        [Tooltip("Particles per burst")]
        [Range(5, 30)]
        public int BurstCount = 12;

        [Tooltip("Particle lifetime in seconds")]
        [Range(0.1f, 1.0f)]
        public float ParticleLifetime = 0.4f;

        // ===== POOL =====

        private ParticleSystem[] _pool;
        private int _nextFreeIndex;

        // ===== REFERENCES =====

        private SharedGrid _grid;
        private bool _initialized;

        // ===== INITIALIZATION =====

        /// <summary>
        /// Initialize the VFX system. Creates the particle pool and subscribes to grid events.
        /// </summary>
        public void Initialize(SharedGrid grid, VisualizationConfig vizConfig)
        {
            _grid = grid;
            CreatePool();
            _grid.OnGridChanged += OnGridChanged;
            _initialized = true;
        }

        private void CreatePool()
        {
            _pool = new ParticleSystem[PoolSize];
            _nextFreeIndex = 0;

            // Find particle shader — URP-first, Built-in fallback
            Shader particleShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (particleShader == null)
                particleShader = Shader.Find("Particles/Standard Unlit");

            Material particleMat = null;
            if (particleShader != null)
            {
                particleMat = new Material(particleShader);
                particleMat.SetFloat("_Mode", 2f); // Fade mode for alpha
            }

            for (int i = 0; i < PoolSize; i++)
            {
                GameObject go = new GameObject(string.Concat("VFX_Pool_", i.ToString()));
                go.transform.SetParent(transform, false);

                ParticleSystem ps = go.AddComponent<ParticleSystem>();

                // Main module
                var main = ps.main;
                main.playOnAwake = false;
                main.loop = false;
                main.startLifetime = ParticleLifetime;
                main.startSpeed = 2.0f;
                main.startSize = 0.15f;
                main.startColor = Color.white;
                main.maxParticles = BurstCount + 4;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.gravityModifier = -0.3f;

                // Emission — disabled, we use manual Emit()
                var emission = ps.emission;
                emission.enabled = false;

                // Shape — small sphere for tight cluster
                var shape = ps.shape;
                shape.enabled = true;
                shape.shapeType = ParticleSystemShapeType.Sphere;
                shape.radius = 0.3f;

                // Color over lifetime — fade out alpha
                var colorOverLifetime = ps.colorOverLifetime;
                colorOverLifetime.enabled = true;
                Gradient gradient = new Gradient();
                gradient.SetKeys(
                    new GradientColorKey[] {
                        new GradientColorKey(Color.white, 0f),
                        new GradientColorKey(Color.white, 1f)
                    },
                    new GradientAlphaKey[] {
                        new GradientAlphaKey(0.8f, 0f),
                        new GradientAlphaKey(0.0f, 1f)
                    }
                );
                colorOverLifetime.color = new ParticleSystem.MinMaxGradient(gradient);

                // Size over lifetime — slight grow then shrink
                var sizeOverLifetime = ps.sizeOverLifetime;
                sizeOverLifetime.enabled = true;
                AnimationCurve sizeCurve = new AnimationCurve();
                sizeCurve.AddKey(0f, 0.5f);
                sizeCurve.AddKey(0.3f, 1.0f);
                sizeCurve.AddKey(1f, 0.2f);
                sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

                // Renderer — assign particle material
                var renderer = ps.GetComponent<ParticleSystemRenderer>();
                if (particleMat != null)
                    renderer.material = particleMat;
                renderer.renderMode = ParticleSystemRenderMode.Billboard;

                // Stop the system (pool starts idle)
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

                _pool[i] = ps;
            }
        }

        // ===== EVENT HANDLER =====

        private void OnGridChanged(GridCoord coord, CellState oldState, CellState newState)
        {
            // Filter: only trigger on new Built flag
            if ((newState & CellState.Built) != 0 && (oldState & CellState.Built) == 0)
            {
                PlayEffect(coord);
            }
        }

        private void PlayEffect(GridCoord coord)
        {
            // Find a free pool slot (round-robin scan)
            int startIdx = _nextFreeIndex;
            for (int attempt = 0; attempt < PoolSize; attempt++)
            {
                int idx = (startIdx + attempt) % PoolSize;
                if (!_pool[idx].isPlaying)
                {
                    // Position at block world location
                    Vector3 pos = GridToWorld.ToWorld(coord);
                    _pool[idx].transform.position = pos;

                    // Tint particles to match layer color
                    Color layerColor = (coord.Layer < TowerRenderer.LayerColors.Length)
                        ? TowerRenderer.LayerColors[coord.Layer]
                        : Color.white;
                    var main = _pool[idx].main;
                    main.startColor = layerColor;

                    // Emit burst
                    _pool[idx].Emit(BurstCount);

                    _nextFreeIndex = (idx + 1) % PoolSize;
                    return;
                }
            }
            // Pool exhausted — silently skip (no allocation, no error)
        }

        // ===== CLEANUP =====

        private void OnDestroy()
        {
            if (_grid != null)
                _grid.OnGridChanged -= OnGridChanged;
        }
    }
}
