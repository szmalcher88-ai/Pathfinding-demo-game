// MatchManager.cs - Sprint 1: Core Game Loop
// Manages match timer, win/loss conditions, and match lifecycle events.
// The player wins if the timer expires. The colony wins if it reaches the target floor count.

using System;
using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Manages the match lifecycle: countdown timer, win/loss detection, match events.
    /// Ticked explicitly by SimulationManager for controlled execution order.
    /// </summary>
    public class MatchManager : MonoBehaviour
    {
        // ===== CONFIGURATION =====

        [Header("Match Settings")]
        [Tooltip("Total match duration in seconds")]
        [SerializeField] private float _matchDuration = 600f;

        [Tooltip("Colony must reach this many floors to win")]
        [SerializeField] [Range(2, 30)] private int _targetFloors = 20;

        // ===== STATE =====

        private float _timeRemaining;
        private bool _matchRunning;
        private bool _matchEnded;
        private TowerBuilder _towerBuilder;

        // ===== EVENTS =====

        /// <summary>
        /// Fired when the match ends. True = player wins (timer expired), false = colony wins (target reached).
        /// </summary>
        public event Action<bool> OnMatchEnded;

        // ===== INITIALIZATION =====

        /// <summary>
        /// Initialize with references. Called by SimulationManager after all systems are created.
        /// </summary>
        public void Initialize(TowerBuilder towerBuilder)
        {
            _towerBuilder = towerBuilder;
        }

        // ===== PUBLIC API =====

        /// <summary>
        /// Start the match countdown.
        /// </summary>
        public void BeginMatch()
        {
            _timeRemaining = _matchDuration;
            _matchRunning = true;
            _matchEnded = false;
        }

        /// <summary>
        /// Whether the match is currently running (started and not ended).
        /// </summary>
        public bool IsMatchRunning()
        {
            return _matchRunning;
        }

        /// <summary>
        /// Whether the match has ended (win or lose).
        /// </summary>
        public bool HasMatchEnded()
        {
            return _matchEnded;
        }

        /// <summary>
        /// Remaining time in seconds.
        /// </summary>
        public float GetTimeRemaining()
        {
            return _timeRemaining;
        }

        /// <summary>
        /// Target floors for colony victory.
        /// </summary>
        public int GetTargetFloors()
        {
            return _targetFloors;
        }

        /// <summary>
        /// Current tower height as human-readable floor count (HighestBuiltLayer + 1).
        /// </summary>
        public int GetCurrentFloors()
        {
            if (_towerBuilder == null) return 0;
            return _towerBuilder.HighestBuiltLayer + 1;
        }

        // ===== TICK =====

        /// <summary>
        /// Update match timer and check win/loss conditions.
        /// Called by SimulationManager each frame.
        /// </summary>
        public void Tick(float dt)
        {
            if (!_matchRunning || _matchEnded) return;

            // Decrement timer
            _timeRemaining -= dt;

            // Colony win: tower reached target height
            // HighestBuiltLayer is 0-indexed, +1 for floor count
            if (_towerBuilder != null && _towerBuilder.HighestBuiltLayer + 1 >= _targetFloors)
            {
                EndMatch(false); // Colony wins
                return;
            }

            // Player win: timer expired
            if (_timeRemaining <= 0f)
            {
                _timeRemaining = 0f;
                EndMatch(true); // Player wins
            }
        }

        // ===== INTERNAL =====

        private void EndMatch(bool playerWins)
        {
            _matchRunning = false;
            _matchEnded = true;
            OnMatchEnded?.Invoke(playerWins);

            int floors = (_towerBuilder != null) ? _towerBuilder.HighestBuiltLayer + 1 : 0;
            Debug.Log(string.Concat("[Match] ",
                playerWins ? "Player wins! " : "Colony wins! ",
                "Time: ", ((int)_timeRemaining).ToString(), "s, Floors: ",
                floors.ToString(), "/", _targetFloors.ToString()));
        }
    }
}
