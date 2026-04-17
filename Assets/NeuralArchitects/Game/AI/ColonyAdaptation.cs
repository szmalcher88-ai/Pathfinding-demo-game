// ColonyAdaptation.cs - Sprint 3: Adaptive AI
// Tracks earthquake count and provides modifier values for colony adaptation.
// Plain C# class — NOT MonoBehaviour. Stateless calculator, other systems poll it.

using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Tracks earthquake usage and provides adaptation modifiers.
    /// Phase 0 (0-2 quakes): Normal — no adaptation.
    /// Phase 1 (3-4 quakes): Reinforced rebuild — emergency speed boost after quake.
    /// Phase 2 (5+ quakes): Full adaptive — permanent speed increase + stronger emergency.
    /// </summary>
    public class ColonyAdaptation
    {
        // ===== STATE =====

        private int _quakeCount;
        private int _currentPhase;
        private bool _emergencyRebuildActive;
        private float _emergencyRebuildTimer;

        // ===== CONFIGURATION =====

        // Phase 1 parameters
        private const float PHASE1_DEBRIS_BIAS = 0.3f;
        private const float PHASE1_EMERGENCY_DURATION = 10f;
        private const float PHASE1_EMERGENCY_SPEED_MULT = 1.25f;

        // Phase 2 parameters
        private const float PHASE2_DEBRIS_BIAS = 0.2f;
        private const float PHASE2_PERMANENT_SPEED_MULT = 1.1f;
        private const float PHASE2_EMERGENCY_DURATION = 10f;
        private const float PHASE2_EMERGENCY_SPEED_MULT = 1.5f;

        // Default (Phase 0)
        private const float DEFAULT_DEBRIS_BIAS = 0.4f;

        // ===== CONSTRUCTOR =====

        /// <summary>
        /// Create a colony adaptation tracker. Starts at Phase 0 with no adaptations.
        /// </summary>
        public ColonyAdaptation()
        {
            Reset();
        }

        // ===== PUBLIC API =====

        /// <summary>
        /// Called by ChaosManager when earthquake is activated.
        /// Increments quake count, recalculates phase, triggers emergency rebuild.
        /// </summary>
        public void OnEarthquakeUsed()
        {
            _quakeCount++;

            // Determine phase
            if (_quakeCount >= 5)
                _currentPhase = 2;
            else if (_quakeCount >= 3)
                _currentPhase = 1;
            else
                _currentPhase = 0;

            // Trigger emergency rebuild if Phase 1+
            if (_currentPhase >= 1)
            {
                _emergencyRebuildActive = true;
                _emergencyRebuildTimer = (_currentPhase >= 2)
                    ? PHASE2_EMERGENCY_DURATION
                    : PHASE1_EMERGENCY_DURATION;
            }

            Debug.Log(string.Concat("[Adaptation] Earthquake #", _quakeCount.ToString(),
                " — Phase ", _currentPhase.ToString(),
                _emergencyRebuildActive ? " EMERGENCY REBUILD" : ""));
        }

        /// <summary>
        /// Called every frame by SimulationManager to tick emergency timer.
        /// </summary>
        public void Tick(float dt)
        {
            if (_emergencyRebuildActive)
            {
                _emergencyRebuildTimer -= dt;
                if (_emergencyRebuildTimer <= 0f)
                {
                    _emergencyRebuildActive = false;
                    _emergencyRebuildTimer = 0f;
                    Debug.Log("[Adaptation] Emergency rebuild expired");
                }
            }
        }

        /// <summary>
        /// Current agent speed multiplier. Other systems multiply their base speed by this.
        /// Phase 0: 1.0
        /// Phase 1 normal: 1.0, Phase 1 emergency: 1.25
        /// Phase 2 normal: 1.1, Phase 2 emergency: 1.1 * 1.5 = 1.65
        /// </summary>
        public float GetSpeedMultiplier()
        {
            float permanent = (_currentPhase >= 2) ? PHASE2_PERMANENT_SPEED_MULT : 1f;
            float emergency = 1f;

            if (_emergencyRebuildActive)
            {
                emergency = (_currentPhase >= 2)
                    ? PHASE2_EMERGENCY_SPEED_MULT
                    : PHASE1_EMERGENCY_SPEED_MULT;
            }

            return permanent * emergency;
        }

        /// <summary>
        /// Current debris distance bias for resource selection.
        /// Phase 0: 0.4 (default), Phase 1: 0.3, Phase 2: 0.2
        /// </summary>
        public float GetDebrisBias()
        {
            if (_currentPhase >= 2) return PHASE2_DEBRIS_BIAS;
            if (_currentPhase >= 1) return PHASE1_DEBRIS_BIAS;
            return DEFAULT_DEBRIS_BIAS;
        }

        /// <summary>
        /// Current adaptation phase (0, 1, or 2). For HUD display.
        /// </summary>
        public int CurrentPhase { get { return _currentPhase; } }

        /// <summary>
        /// Current quake count. For HUD display.
        /// </summary>
        public int QuakeCount { get { return _quakeCount; } }

        /// <summary>
        /// Is emergency rebuild mode active? For HUD display.
        /// </summary>
        public bool IsEmergencyActive { get { return _emergencyRebuildActive; } }

        /// <summary>
        /// Remaining emergency time in seconds. For HUD display.
        /// </summary>
        public float EmergencyTimeRemaining { get { return _emergencyRebuildTimer; } }

        /// <summary>
        /// Reset all state. Called on match start.
        /// </summary>
        public void Reset()
        {
            _quakeCount = 0;
            _currentPhase = 0;
            _emergencyRebuildActive = false;
            _emergencyRebuildTimer = 0f;
        }
    }
}
