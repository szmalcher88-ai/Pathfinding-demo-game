// CameraController.cs - Phase 3: Visualization
// Orbital camera with zoom, rotation, and target follow modes.

using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Orbital camera controller with zoom, rotation, and follow modes.
    /// Attach to a Camera GameObject.
    /// </summary>
    public class CameraController : MonoBehaviour
    {
        // ===== CONFIGURATION =====

        [Header("References")]
        [Tooltip("Visualization config")]
        public VisualizationConfig VizConfig;

        [Header("Camera Mode")]
        [Tooltip("Current camera mode")]
        public CameraMode Mode = CameraMode.Orbital;

        // ===== STATE =====

        private float _distance;
        private float _yaw;
        private float _pitch;
        private Vector3 _targetCenter;
        private int _followAgentIndex;

        // ===== INITIALIZATION =====

        private void Start()
        {
            if (VizConfig != null)
            {
                _distance = VizConfig.DefaultCameraDistance;
                _pitch = VizConfig.DefaultCameraPitch;
            }
            else
            {
                _distance = 50f;
                _pitch = 45f;
            }
            _yaw = 0f;
        }

        /// <summary>
        /// Set the orbital center target.
        /// </summary>
        public void SetTarget(Vector3 center)
        {
            _targetCenter = center;
        }

        /// <summary>
        /// Set the agent index to follow in Follow mode.
        /// </summary>
        public void SetFollowAgent(int agentIndex)
        {
            _followAgentIndex = agentIndex;
            Mode = CameraMode.Follow;
        }

        // ===== UPDATE =====

        private void LateUpdate()
        {
            if (VizConfig == null) return;

            HandleInput();

            switch (Mode)
            {
                case CameraMode.Orbital:
                    UpdateOrbital();
                    break;
                case CameraMode.TopDown:
                    UpdateTopDown();
                    break;
                case CameraMode.Follow:
                    UpdateFollow();
                    break;
            }
        }

        private void HandleInput()
        {
            // Right mouse drag: rotate
            if (Input.GetMouseButton(1))
            {
                _yaw += Input.GetAxis("Mouse X") * VizConfig.CameraRotationSpeed * Time.deltaTime;
                _pitch -= Input.GetAxis("Mouse Y") * VizConfig.CameraRotationSpeed * Time.deltaTime;
                _pitch = Mathf.Clamp(_pitch, 5f, 89f);
            }

            // Scroll: zoom
            float scroll = Input.GetAxis("Mouse ScrollWheel");
            if (scroll != 0f)
            {
                _distance -= scroll * VizConfig.CameraZoomSpeed;
                _distance = Mathf.Clamp(_distance, VizConfig.MinCameraDistance, VizConfig.MaxCameraDistance);
            }

            // Keyboard shortcuts for mode switching
            if (Input.GetKeyDown(KeyCode.Alpha1)) Mode = CameraMode.Orbital;
            if (Input.GetKeyDown(KeyCode.Alpha2)) Mode = CameraMode.TopDown;
        }

        private void UpdateOrbital()
        {
            float yawRad = _yaw * Mathf.Deg2Rad;
            float pitchRad = _pitch * Mathf.Deg2Rad;

            float x = _targetCenter.x + _distance * Mathf.Cos(pitchRad) * Mathf.Sin(yawRad);
            float y = _targetCenter.y + _distance * Mathf.Sin(pitchRad);
            float z = _targetCenter.z + _distance * Mathf.Cos(pitchRad) * Mathf.Cos(yawRad);

            transform.position = new Vector3(x, y, z);
            transform.LookAt(_targetCenter);
        }

        private void UpdateTopDown()
        {
            Vector3 pos = new Vector3(_targetCenter.x, _targetCenter.y + _distance, _targetCenter.z);
            transform.position = pos;
            transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        }

        private void UpdateFollow()
        {
            // Follow mode uses orbital around agent position
            // The SimulationManager will update _targetCenter to the followed agent's position
            UpdateOrbital();
        }
    }

    /// <summary>
    /// Camera mode options.
    /// </summary>
    public enum CameraMode : byte
    {
        Orbital,
        TopDown,
        Follow
    }
}
