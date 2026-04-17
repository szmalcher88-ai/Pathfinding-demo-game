// EarthquakeParticles.cs - Sprint 2B-4: Earthquake Visual Polish
// Two particle effects for earthquake impact: dust ring + debris fragments.
// Pre-created, reused via Play(). MonoBehaviour on its own GameObject.

using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Manages dust ring and debris fragment particle effects for earthquake impacts.
    /// Two ParticleSystems created at init, triggered per earthquake.
    /// </summary>
    public class EarthquakeParticles : MonoBehaviour
    {
        // ===== CONFIGURATION =====

        private const int DUST_PARTICLE_COUNT = 30;
        private const float DUST_LIFETIME = 0.5f;
        private const float DUST_RING_RADIUS = 3f;
        private const float DUST_SPEED = 4f;

        private const int FRAGMENT_PARTICLE_COUNT = 20;
        private const float FRAGMENT_LIFETIME = 0.4f;
        private const float FRAGMENT_SPEED = 5f;
        private const float FRAGMENT_GRAVITY = 2f;

        // ===== POOL =====

        private ParticleSystem _dustRing;
        private ParticleSystem _fragments;
        private bool _initialized;

        // ===== INITIALIZATION =====

        /// <summary>
        /// Create the particle systems. Called by SimulationManager after systems are created.
        /// </summary>
        public void Initialize()
        {
            if (_initialized) return;

            // Find particle shader — URP-first, Built-in fallback
            Shader particleShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (particleShader == null)
                particleShader = Shader.Find("Particles/Standard Unlit");

            Material particleMat = null;
            if (particleShader != null)
            {
                particleMat = new Material(particleShader);
                particleMat.SetFloat("_Mode", 2f); // Fade mode
            }

            _dustRing = CreateDustRing(particleMat);
            _fragments = CreateFragments(particleMat);

            _initialized = true;
        }

        // ===== PUBLIC API =====

        /// <summary>
        /// Play the dust ring effect at the specified world position.
        /// </summary>
        public void PlayDustRing(Vector3 worldPosition)
        {
            if (!_initialized || _dustRing == null) return;

            _dustRing.transform.position = worldPosition;
            _dustRing.Emit(DUST_PARTICLE_COUNT);
        }

        /// <summary>
        /// Play the debris fragment effect at the specified world position.
        /// </summary>
        public void PlayFragments(Vector3 worldPosition)
        {
            if (!_initialized || _fragments == null) return;

            _fragments.transform.position = worldPosition;
            _fragments.Emit(FRAGMENT_PARTICLE_COUNT);
        }

        // ===== CREATION =====

        private ParticleSystem CreateDustRing(Material mat)
        {
            GameObject go = new GameObject("EQ_DustRing");
            go.transform.SetParent(transform, false);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();

            // Main module
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.startLifetime = DUST_LIFETIME;
            main.startSpeed = DUST_SPEED;
            main.startSize = new ParticleSystem.MinMaxCurve(0.3f, 0.6f);
            main.startColor = new Color(0.7f, 0.6f, 0.45f, 0.7f); // Dusty tan
            main.maxParticles = DUST_PARTICLE_COUNT + 4;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = -0.1f; // Slight upward drift

            // Emission — disabled, we use manual Emit()
            var emission = ps.emission;
            emission.enabled = false;

            // Shape — circle edge (ring shape) for outward dust spread
            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = DUST_RING_RADIUS;
            shape.radiusThickness = 0.1f; // Emit from edge only (ring)
            shape.arc = 360f;

            // Color over lifetime — fade out
            var colorOverLifetime = ps.colorOverLifetime;
            colorOverLifetime.enabled = true;
            Gradient dustGradient = new Gradient();
            dustGradient.SetKeys(
                new GradientColorKey[] {
                    new GradientColorKey(new Color(0.7f, 0.6f, 0.45f), 0f),
                    new GradientColorKey(new Color(0.5f, 0.45f, 0.35f), 1f)
                },
                new GradientAlphaKey[] {
                    new GradientAlphaKey(0.7f, 0f),
                    new GradientAlphaKey(0.0f, 1f)
                }
            );
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(dustGradient);

            // Size over lifetime — expand then fade
            var sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            AnimationCurve sizeCurve = new AnimationCurve();
            sizeCurve.AddKey(0f, 0.5f);
            sizeCurve.AddKey(0.2f, 1.0f);
            sizeCurve.AddKey(1f, 1.5f);
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            // Renderer
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            if (mat != null) renderer.material = mat;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;

            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            return ps;
        }

        private ParticleSystem CreateFragments(Material mat)
        {
            GameObject go = new GameObject("EQ_Fragments");
            go.transform.SetParent(transform, false);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();

            // Main module
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.startLifetime = FRAGMENT_LIFETIME;
            main.startSpeed = new ParticleSystem.MinMaxCurve(FRAGMENT_SPEED * 0.5f, FRAGMENT_SPEED);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.2f);
            main.startColor = new Color(0.6f, 0.6f, 0.65f, 0.9f); // Stone grey
            main.maxParticles = FRAGMENT_PARTICLE_COUNT + 4;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = FRAGMENT_GRAVITY;
            main.startRotation3D = true;

            // Emission — disabled, we use manual Emit()
            var emission = ps.emission;
            emission.enabled = false;

            // Shape — hemisphere burst upward
            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = 1.5f;

            // Color over lifetime — darken and fade
            var colorOverLifetime = ps.colorOverLifetime;
            colorOverLifetime.enabled = true;
            Gradient fragGradient = new Gradient();
            fragGradient.SetKeys(
                new GradientColorKey[] {
                    new GradientColorKey(new Color(0.7f, 0.7f, 0.75f), 0f),
                    new GradientColorKey(new Color(0.4f, 0.4f, 0.42f), 1f)
                },
                new GradientAlphaKey[] {
                    new GradientAlphaKey(0.9f, 0f),
                    new GradientAlphaKey(0.0f, 1f)
                }
            );
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(fragGradient);

            // Size over lifetime — shrink
            var sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            AnimationCurve sizeCurve = new AnimationCurve();
            sizeCurve.AddKey(0f, 1.0f);
            sizeCurve.AddKey(1f, 0.3f);
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            // Rotation over lifetime — tumbling fragments
            var rotOverLifetime = ps.rotationOverLifetime;
            rotOverLifetime.enabled = true;
            rotOverLifetime.z = new ParticleSystem.MinMaxCurve(-5f, 5f);

            // Renderer
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            if (mat != null) renderer.material = mat;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;

            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            return ps;
        }
    }
}
