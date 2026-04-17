// EarthquakeEvent.cs - Sprint 2B-3/2B-4: Earthquake Visual Event System
// Timeline-driven sequencer that orchestrates camera shake, tower wobble,
// particles, ghost blocks, and delayed debris spawning over ~0.9 seconds.
// Plain C# class — NOT a MonoBehaviour.

using Unity.Collections;
using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Orchestrates the earthquake visual event sequence.
    /// Grid destruction is immediate; this manages cosmetic effects and delayed debris.
    /// </summary>
    public class EarthquakeEvent
    {
        // ===== TIMELINE CONSTANTS =====

        private const float TIME_SHAKE_START = 0.00f;
        private const float TIME_DUST_RING = 0.02f;        // Sprint 2B-4
        private const float TIME_GHOSTS_FALL = 0.05f;
        private const float TIME_WOBBLE_START = 0.05f;      // Sprint 2B-4
        private const float TIME_FRAGMENTS = 0.05f;         // Sprint 2B-4
        private const float TIME_DEBRIS_SPAWN = 0.30f;
        private const float TIME_DEBRIS_COLLECTIBLE = 0.65f;
        private const float TIME_SHAKE_END = 0.80f;
        private const float TIME_EVENT_END = 0.90f;

        private const float SHAKE_INTENSITY = 0.3f;
        private const float SHAKE_DURATION = 0.80f;

        private const float DEBRIS_LIFETIME = 10f;

        // ===== STATE =====

        private bool _isActive;
        private float _elapsedTime;

        // Phase flags (fire-once per event)
        private bool _shakeStarted;
        private bool _dustRingPlayed;        // Sprint 2B-4
        private bool _ghostsFalling;
        private bool _wobbleStarted;         // Sprint 2B-4
        private bool _fragmentsPlayed;       // Sprint 2B-4
        private bool _debrisSpawned;
        private bool _debrisActivated;
        private bool _shakeEnded;

        // ===== REFERENCES =====

        private CameraShake _cameraShake;
        private GhostBlockPool _ghostBlockPool;

        // Sprint 2B-4: Visual polish
        private TowerWobble _towerWobble;
        private TowerRenderer _towerRenderer;
        private EarthquakeParticles _earthquakeParticles;

        // Impact position for particles (world-space center of destruction)
        private Vector3 _impactWorldPos;

        // ===== STORED DEBRIS DATA (for delayed spawn) =====

        private const int MAX_DEBRIS = 16;
        private GridCoord[] _debrisPositions;
        private int _debrisCount;
        private ResourceManager _resourceManager;

        // Slot indices returned by ActivateDebrisAtPosition (for collectible activation)
        private int[] _debrisSlotIndices;
        private int _debrisSlotCount;

        // ===== PUBLIC API =====

        /// <summary>
        /// Whether an earthquake event is currently in progress.
        /// </summary>
        public bool IsActive { get { return _isActive; } }

        // ===== CONSTRUCTOR =====

        /// <summary>
        /// Create an earthquake event sequencer.
        /// </summary>
        public EarthquakeEvent(CameraShake cameraShake, GhostBlockPool ghostBlockPool,
            TowerRenderer towerRenderer, EarthquakeParticles earthquakeParticles)
        {
            _cameraShake = cameraShake;
            _ghostBlockPool = ghostBlockPool;
            _towerRenderer = towerRenderer;
            _earthquakeParticles = earthquakeParticles;

            _towerWobble = new TowerWobble();
            _debrisPositions = new GridCoord[MAX_DEBRIS];
            _debrisSlotIndices = new int[MAX_DEBRIS];
        }

        // ===== START =====

        /// <summary>
        /// Begin a new earthquake event.
        /// Destroyed blocks are already removed from the grid. This handles visual effects
        /// and delayed debris spawning.
        /// </summary>
        /// <param name="destroyedBlocks">Coords of destroyed blocks (for ghost block visuals)</param>
        /// <param name="debrisPositions">Pre-calculated ground-level debris spawn positions</param>
        /// <param name="debrisCount">Number of valid debris positions</param>
        /// <param name="resourceManager">For debris activation</param>
        /// <param name="impactWorldPos">World-space center of earthquake impact (for particles)</param>
        public void Start(NativeList<GridCoord> destroyedBlocks,
            GridCoord[] debrisPositions, int debrisCount,
            ResourceManager resourceManager, Vector3 impactWorldPos)
        {
            // Reset all phase flags
            _elapsedTime = 0f;
            _shakeStarted = false;
            _dustRingPlayed = false;
            _ghostsFalling = false;
            _wobbleStarted = false;
            _fragmentsPlayed = false;
            _debrisSpawned = false;
            _debrisActivated = false;
            _shakeEnded = false;
            _isActive = true;

            // Store impact position for particles
            _impactWorldPos = impactWorldPos;

            // Store debris data for delayed spawn
            _debrisCount = debrisCount;
            if (_debrisCount > MAX_DEBRIS) _debrisCount = MAX_DEBRIS;
            for (int i = 0; i < _debrisCount; i++)
            {
                _debrisPositions[i] = debrisPositions[i];
            }
            _resourceManager = resourceManager;
            _debrisSlotCount = 0;

            // Spawn ghost blocks at destroyed positions (visual only)
            if (_ghostBlockPool != null)
            {
                _ghostBlockPool.SpawnGhosts(destroyedBlocks);
            }

        }

        // ===== TICK =====

        /// <summary>
        /// Advance the earthquake event timeline. Called every frame by ChaosManager.
        /// </summary>
        public void Tick(float dt)
        {
            if (!_isActive) return;

            _elapsedTime += dt;

            // ===== T+0.00: Camera shake =====
            if (_elapsedTime >= TIME_SHAKE_START && !_shakeStarted)
            {
                _shakeStarted = true;
                if (_cameraShake != null)
                {
                    _cameraShake.StartShake(SHAKE_INTENSITY, SHAKE_DURATION);
                }
            }

            // ===== T+0.02: Dust ring (Sprint 2B-4) =====
            if (_elapsedTime >= TIME_DUST_RING && !_dustRingPlayed)
            {
                _dustRingPlayed = true;
                if (_earthquakeParticles != null)
                {
                    _earthquakeParticles.PlayDustRing(_impactWorldPos);
                }
            }

            // ===== T+0.05: Ghost blocks start falling =====
            if (_elapsedTime >= TIME_GHOSTS_FALL && !_ghostsFalling)
            {
                _ghostsFalling = true;
                if (_ghostBlockPool != null)
                {
                    _ghostBlockPool.StartFalling();
                }
            }

            // ===== T+0.05: Tower wobble start (Sprint 2B-4) =====
            if (_elapsedTime >= TIME_WOBBLE_START && !_wobbleStarted)
            {
                _wobbleStarted = true;
                _towerWobble.Start();
            }

            // ===== T+0.05: Debris fragments (Sprint 2B-4) =====
            if (_elapsedTime >= TIME_FRAGMENTS && !_fragmentsPlayed)
            {
                _fragmentsPlayed = true;
                if (_earthquakeParticles != null)
                {
                    _earthquakeParticles.PlayFragments(_impactWorldPos);
                }
            }

            // ===== T+0.30: Debris spawned (visible but NOT collectible) =====
            if (_elapsedTime >= TIME_DEBRIS_SPAWN && !_debrisSpawned)
            {
                _debrisSpawned = true;
                _debrisSlotCount = 0;

                for (int i = 0; i < _debrisCount; i++)
                {
                    if (_debrisPositions[i] == GridCoord.Invalid) continue;
                    int slot = _resourceManager.ActivateDebrisAtPosition(
                        _debrisPositions[i], DEBRIS_LIFETIME);
                    if (slot >= 0 && _debrisSlotCount < MAX_DEBRIS)
                    {
                        _debrisSlotIndices[_debrisSlotCount] = slot;
                        _debrisSlotCount++;
                    }
                }

            }

            // ===== T+0.65: Debris becomes collectible =====
            if (_elapsedTime >= TIME_DEBRIS_COLLECTIBLE && !_debrisActivated)
            {
                _debrisActivated = true;

                for (int i = 0; i < _debrisSlotCount; i++)
                {
                    _resourceManager.MakeDebrisCollectible(_debrisSlotIndices[i]);
                }

            }

            // ===== T+0.80: Camera shake ends =====
            if (_elapsedTime >= TIME_SHAKE_END && !_shakeEnded)
            {
                _shakeEnded = true;
                // CameraShake handles its own duration, but force-stop if needed
                if (_cameraShake != null && _cameraShake.IsShaking)
                {
                    _cameraShake.StopShake();
                }
            }

            // ===== Tick ghost blocks every frame =====
            if (_ghostBlockPool != null && _ghostsFalling)
            {
                _ghostBlockPool.Tick(dt);
            }

            // ===== Tick tower wobble every frame (Sprint 2B-4) =====
            if (_towerWobble.IsActive)
            {
                _towerWobble.Tick(dt);
                if (_towerRenderer != null)
                {
                    _towerRenderer.SetWobbleOffset(_towerWobble.CurrentOffset);
                }
            }
            else if (_wobbleStarted && _towerRenderer != null)
            {
                // Wobble just ended — clear offset
                _towerRenderer.SetWobbleOffset(Vector3.zero);
            }

            // ===== T+0.90: Event complete =====
            if (_elapsedTime >= TIME_EVENT_END)
            {
                if (_ghostBlockPool != null)
                {
                    _ghostBlockPool.ReturnAll();
                }

                // Ensure wobble offset is cleared
                if (_towerWobble.IsActive)
                {
                    _towerWobble.Stop();
                }
                if (_towerRenderer != null)
                {
                    _towerRenderer.SetWobbleOffset(Vector3.zero);
                }

                _isActive = false;
            }
        }

        // ===== ABORT =====

        /// <summary>
        /// Force-end the event. Cleans up ghosts, shake, and wobble.
        /// Called if a new earthquake somehow fires during an active event.
        /// </summary>
        public void Abort()
        {
            if (!_isActive) return;

            if (_ghostBlockPool != null)
                _ghostBlockPool.ReturnAll();
            if (_cameraShake != null && _cameraShake.IsShaking)
                _cameraShake.StopShake();
            if (_towerWobble.IsActive)
                _towerWobble.Stop();
            if (_towerRenderer != null)
                _towerRenderer.SetWobbleOffset(Vector3.zero);

            _isActive = false;
        }
    }
}
