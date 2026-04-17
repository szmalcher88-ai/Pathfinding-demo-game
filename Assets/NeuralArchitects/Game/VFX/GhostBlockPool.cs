// GhostBlockPool.cs - Sprint 2B-3: Earthquake Visual Event System
// Manages a pool of 12 visual-only cube GameObjects that animate falling
// when earthquake destroys blocks. No physics, pure transform animation.

using Unity.Collections;
using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Pool of visual-only ghost blocks that fall when earthquake destroys tower blocks.
    /// Max 12 ghosts — prioritizes highest layers (most visible).
    /// </summary>
    public class GhostBlockPool : MonoBehaviour
    {
        // ===== CONSTANTS =====

        private const int MAX_GHOSTS = 12;
        private const float FALL_DURATION = 0.25f;
        private const float FADE_DURATION = 0.3f;
        private const float HORIZONTAL_OFFSET_MAX = 0.3f;

        // ===== GHOST STATE =====

        private struct GhostState
        {
            public bool Active;
            public bool Falling;
            public Vector3 StartPosition;
            public Vector3 EndPosition;
            public float FallElapsed;
            public float FadeElapsed;
            public float HorizontalOffsetX;
            public float HorizontalOffsetZ;
            public int LayerColorIndex;
        }

        // ===== POOL =====

        private GhostState[] _states;
        private GameObject[] _ghostObjects;
        private MeshRenderer[] _renderers;
        private MaterialPropertyBlock[] _propBlocks;
        private bool _initialized;
        private int _activeCount;

        // ===== SORT BUFFER =====

        // Pre-allocated buffer for sorting destroyed blocks by layer (avoid allocation)
        private GridCoord[] _sortBuffer;

        // ===== INITIALIZATION =====

        /// <summary>
        /// Create the ghost block pool. Called by SimulationManager after systems are created.
        /// </summary>
        public void Initialize(VisualizationConfig vizConfig)
        {
            if (_initialized) return;

            _states = new GhostState[MAX_GHOSTS];
            _ghostObjects = new GameObject[MAX_GHOSTS];
            _renderers = new MeshRenderer[MAX_GHOSTS];
            _propBlocks = new MaterialPropertyBlock[MAX_GHOSTS];
            _sortBuffer = new GridCoord[256]; // Max blocks from earthquake

            Mesh blockMesh = vizConfig.BlockMesh;
            Material blockMat = vizConfig.BlockMaterial;

            for (int i = 0; i < MAX_GHOSTS; i++)
            {
                GameObject go = new GameObject(string.Concat("Ghost_", i.ToString()));
                go.transform.SetParent(transform);

                MeshFilter mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = blockMesh;

                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = blockMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;

                _ghostObjects[i] = go;
                _renderers[i] = mr;
                _propBlocks[i] = new MaterialPropertyBlock();

                go.SetActive(false);
            }

            _initialized = true;
        }

        // ===== PUBLIC API =====

        /// <summary>
        /// Assign destroyed blocks to pool as ghost visuals.
        /// Prioritizes highest layers (most visible). Max 12 ghosts.
        /// </summary>
        public void SpawnGhosts(NativeList<GridCoord> destroyedBlocks)
        {
            if (!_initialized) return;

            // Return any active ghosts first
            ReturnAll();

            int count = destroyedBlocks.Length;
            if (count == 0) return;

            // Copy to sort buffer (NativeList can't be sorted with insertion sort easily)
            int copyCount = count;
            if (copyCount > _sortBuffer.Length) copyCount = _sortBuffer.Length;
            for (int i = 0; i < copyCount; i++)
            {
                _sortBuffer[i] = destroyedBlocks[i];
            }

            // Insertion sort by layer descending (highest first)
            for (int i = 1; i < copyCount; i++)
            {
                GridCoord key = _sortBuffer[i];
                int j = i - 1;
                while (j >= 0 && _sortBuffer[j].Layer < key.Layer)
                {
                    _sortBuffer[j + 1] = _sortBuffer[j];
                    j--;
                }
                _sortBuffer[j + 1] = key;
            }

            // Take top MAX_GHOSTS
            int ghostCount = copyCount;
            if (ghostCount > MAX_GHOSTS) ghostCount = MAX_GHOSTS;

            for (int i = 0; i < ghostCount; i++)
            {
                GridCoord coord = _sortBuffer[i];
                Vector3 worldPos = GridToWorld.ToWorld(coord);

                _states[i].Active = true;
                _states[i].Falling = false;
                _states[i].StartPosition = worldPos;
                _states[i].EndPosition = new Vector3(worldPos.x, 0f, worldPos.z);
                _states[i].FallElapsed = 0f;
                _states[i].FadeElapsed = 0f;
                _states[i].LayerColorIndex = coord.Layer;

                // Random horizontal drift during fall
                _states[i].HorizontalOffsetX =
                    (DeterministicRNG.NextFloat01() - 0.5f) * 2f * HORIZONTAL_OFFSET_MAX;
                _states[i].HorizontalOffsetZ =
                    (DeterministicRNG.NextFloat01() - 0.5f) * 2f * HORIZONTAL_OFFSET_MAX;

                // Position and enable
                _ghostObjects[i].transform.position = worldPos;

                // Set layer color via MaterialPropertyBlock
                Color layerColor = TowerRenderer.LayerColors[coord.Layer % TowerRenderer.LayerColors.Length];
                _propBlocks[i].SetColor("_BaseColor", layerColor);
                _renderers[i].SetPropertyBlock(_propBlocks[i]);

                _ghostObjects[i].SetActive(true);
            }

            _activeCount = ghostCount;
        }

        /// <summary>
        /// Start the falling animation for all active ghosts.
        /// Called at T+0.05 by EarthquakeEvent.
        /// </summary>
        public void StartFalling()
        {
            for (int i = 0; i < _activeCount; i++)
            {
                if (!_states[i].Active) continue;
                _states[i].Falling = true;
                _states[i].FallElapsed = 0f;
            }
        }

        /// <summary>
        /// Advance ghost block animations. Called every frame by ChaosManager/EarthquakeEvent.
        /// </summary>
        public void Tick(float dt)
        {
            if (!_initialized || _activeCount == 0) return;

            for (int i = 0; i < _activeCount; i++)
            {
                if (!_states[i].Active) continue;
                if (!_states[i].Falling) continue;

                _states[i].FallElapsed += dt;

                if (_states[i].FallElapsed < FALL_DURATION)
                {
                    // Falling phase: lerp from start to end with horizontal offset
                    float t = _states[i].FallElapsed / FALL_DURATION;
                    // Ease-in (accelerating fall): t^2
                    float eased = t * t;

                    Vector3 pos = Vector3.Lerp(_states[i].StartPosition, _states[i].EndPosition, eased);
                    pos.x += _states[i].HorizontalOffsetX * t;
                    pos.z += _states[i].HorizontalOffsetZ * t;

                    _ghostObjects[i].transform.position = pos;
                }
                else
                {
                    // Landed — fade out phase
                    _states[i].FadeElapsed += dt;

                    if (_states[i].FadeElapsed >= FADE_DURATION)
                    {
                        // Fully faded: disable
                        _states[i].Active = false;
                        _ghostObjects[i].SetActive(false);
                    }
                    else
                    {
                        // Fade alpha
                        float alpha = 1f - (_states[i].FadeElapsed / FADE_DURATION);
                        Color c = TowerRenderer.LayerColors[
                            _states[i].LayerColorIndex % TowerRenderer.LayerColors.Length];
                        c.a = alpha;
                        _propBlocks[i].SetColor("_BaseColor", c);
                        _renderers[i].SetPropertyBlock(_propBlocks[i]);

                        // Keep at end position
                        Vector3 pos = _states[i].EndPosition;
                        pos.x += _states[i].HorizontalOffsetX;
                        pos.z += _states[i].HorizontalOffsetZ;
                        _ghostObjects[i].transform.position = pos;
                    }
                }
            }
        }

        /// <summary>
        /// Return all ghost blocks to pool immediately.
        /// </summary>
        public void ReturnAll()
        {
            for (int i = 0; i < MAX_GHOSTS; i++)
            {
                _states[i].Active = false;
                _states[i].Falling = false;
                if (_ghostObjects != null && _ghostObjects[i] != null)
                {
                    _ghostObjects[i].SetActive(false);
                }
            }
            _activeCount = 0;
        }
    }
}
