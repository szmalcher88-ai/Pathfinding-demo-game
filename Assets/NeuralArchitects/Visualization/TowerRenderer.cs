// TowerRenderer.cs - Phase 3: Visualization
// Instanced rendering for tower blocks. No GameObject per block.
// Uses Graphics.DrawMeshInstanced with MaterialPropertyBlock for color per layer.

using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Renders all tower blocks using GPU instancing.
    /// No GameObject per block — tracks block positions in arrays.
    /// </summary>
    public class TowerRenderer
    {
        // ===== CONFIGURATION =====

        private readonly VisualizationConfig _vizConfig;
        private readonly SharedGrid _grid;
        private readonly int _towerCenterX;
        private readonly int _towerCenterY;
        private readonly int _towerBaseWidth;
        private readonly int _shrinkPerLayer;
        private const int FOOTPRINT_MARGIN = 2;

        // ===== BLOCK DATA =====

        private Matrix4x4[] _blockMatrices;
        private int _blockCount;
        private int _blockCapacity;
        private bool _dirty;

        // Per-layer block ranges (blocks are stored ordered by layer in _blockMatrices)
        private int[] _blockLayerStart;
        private int[] _blockLayerCount;

        // ===== RAMP DATA =====

        private Matrix4x4[] _rampMatrices;
        private int _rampCount;

        // ===== RENDERING =====

        private MaterialPropertyBlock _propertyBlock;

        // ===== WOBBLE (Sprint 2B-4) =====

        private Vector3 _wobbleOffset;

        // ===== POP-IN ANIMATION (Phase 2C) =====

        private const int POP_IN_BUFFER_SIZE = 16;
        private const float POP_IN_DURATION = 0.15f;
        private GridCoord[] _popInCoords;
        private float[] _popInTimes;
        private int _popInWriteIndex;

        // ===== TARGET HIGHLIGHT (Phase 2D) =====

        private bool _highlightActive;
        private float _highlightBrightness;

        // ===== SHARED LAYER COLORS =====

        /// <summary>
        /// Per-layer block colors. Shared with BlockPlacementVFX for particle tinting.
        /// </summary>
        public static readonly Color[] LayerColors = {
            new Color(0.85f, 0.85f, 0.90f), // Layer 0: white-ish (foundation)
            new Color(0.60f, 0.78f, 0.95f), // Layer 1: light blue
            new Color(0.78f, 0.60f, 0.95f), // Layer 2: light purple
            new Color(0.50f, 0.85f, 0.80f), // Layer 3: teal
            new Color(0.90f, 0.82f, 0.50f), // Layer 4: gold
            new Color(0.95f, 0.60f, 0.60f), // Layer 5: coral
            new Color(0.60f, 0.90f, 0.60f), // Layer 6: green
            new Color(0.95f, 0.70f, 0.85f), // Layer 7: pink (peak)
        };

        // ===== CONSTANTS =====

        // DrawMeshInstanced max per call
        private const int BATCH_SIZE = 1023;

        // ===== CONSTRUCTOR =====

        /// <summary>
        /// Create a tower renderer.
        /// </summary>
        public TowerRenderer(SharedGrid grid, VisualizationConfig vizConfig, BuildingConfig buildingConfig)
        {
            _grid = grid;
            _vizConfig = vizConfig;
            _towerCenterX = buildingConfig.TowerCenterX;
            _towerCenterY = buildingConfig.TowerCenterY;
            _towerBaseWidth = buildingConfig.TowerBaseWidth;
            _shrinkPerLayer = buildingConfig.ShrinkPerLayer;

            _blockCapacity = grid.TotalCells;
            _blockMatrices = new Matrix4x4[_blockCapacity];
            _blockCount = 0;
            _blockLayerStart = new int[grid.LayerCount];
            _blockLayerCount = new int[grid.LayerCount];
            _rampMatrices = new Matrix4x4[_blockCapacity];
            _rampCount = 0;
            _dirty = true;

            _propertyBlock = new MaterialPropertyBlock();

            // Phase 2C: Pop-in animation ring buffer
            _popInCoords = new GridCoord[POP_IN_BUFFER_SIZE];
            _popInTimes = new float[POP_IN_BUFFER_SIZE];
            _popInWriteIndex = 0;
            for (int i = 0; i < POP_IN_BUFFER_SIZE; i++)
            {
                _popInCoords[i] = GridCoord.Invalid;
                _popInTimes[i] = -1f;
            }

            // Phase 2D: Target highlight
            _highlightActive = false;
            _highlightBrightness = 0f;
        }

        // ===== REBUILD =====

        /// <summary>
        /// Rebuild block matrices from grid state. Call when grid changes.
        /// </summary>
        public void Rebuild()
        {
            _blockCount = 0;
            _rampCount = 0;

            Vector3 blockScale = _vizConfig.BlockScale;
            Vector3 rampScale = _vizConfig.RampScale;

            for (int layer = 0; layer < _grid.LayerCount; layer++)
            {
                _blockLayerStart[layer] = _blockCount;
                _blockLayerCount[layer] = 0;

                for (int y = 0; y < _grid.Height; y++)
                {
                    for (int x = 0; x < _grid.Width; x++)
                    {
                        CellState state = _grid.GetCell(x, y, layer);

                        if ((state & CellState.Built) != 0)
                        {
                            if (_blockCount < _blockCapacity)
                            {
                                Vector3 pos = GridToWorld.ToWorld(x, y, layer);

                                // Phase 2C: Apply pop-in scale for recently placed blocks
                                float popScale = GetPopInScale(x, y, layer);
                                Vector3 finalScale;
                                if (popScale < 1f)
                                {
                                    finalScale = blockScale * popScale;
                                }
                                else
                                {
                                    finalScale = blockScale;
                                }

                                _blockMatrices[_blockCount] = Matrix4x4.TRS(pos, Quaternion.identity, finalScale);
                                _blockCount++;
                                _blockLayerCount[layer]++;
                            }
                        }
                        else if ((state & CellState.Ramp) != 0)
                        {
                            // Only render ramps within tower footprint + margin
                            if (_rampCount < _blockCapacity && IsInTowerArea(x, y, layer))
                            {
                                // Ramp sits between layers: position at half-height between current and next layer
                                Vector3 pos = GridToWorld.ToWorld(x, y, layer);
                                float halfLayerH = GridToWorld.LayerHeight * 0.5f;
                                pos.y += halfLayerH;
                                // Tilt the ramp 30 degrees to visually indicate slope
                                Quaternion rampRot = Quaternion.Euler(30f, 0f, 0f);
                                Vector3 stretchedScale = new Vector3(rampScale.x, rampScale.y, rampScale.z * 1.5f);
                                _rampMatrices[_rampCount] = Matrix4x4.TRS(pos, rampRot, stretchedScale);
                                _rampCount++;
                            }
                        }
                    }
                }
            }

            _dirty = false;
        }

        /// <summary>
        /// Set a wobble offset applied to all tower blocks during rendering.
        /// Called each frame by EarthquakeEvent during wobble.
        /// </summary>
        public void SetWobbleOffset(Vector3 offset)
        {
            _wobbleOffset = offset;
        }

        /// <summary>
        /// Mark renderer as needing rebuild (e.g., after block placement).
        /// </summary>
        public void MarkDirty()
        {
            _dirty = true;
        }

        // ===== POP-IN API (Phase 2C) =====

        /// <summary>
        /// Record a newly placed block for pop-in animation.
        /// Call from OnGridChanged when a Built flag is added.
        /// </summary>
        public void RecordPlacement(GridCoord coord)
        {
            _popInCoords[_popInWriteIndex] = coord;
            _popInTimes[_popInWriteIndex] = Time.time;
            _popInWriteIndex = (_popInWriteIndex + 1) % POP_IN_BUFFER_SIZE;
        }

        /// <summary>
        /// Get the pop-in scale factor for a block at the given coordinate.
        /// Returns 1.0 if no animation active, 0..1 during pop-in.
        /// </summary>
        private float GetPopInScale(int x, int y, int layer)
        {
            float time = Time.time;

            for (int i = 0; i < POP_IN_BUFFER_SIZE; i++)
            {
                if (_popInTimes[i] < 0f) continue;
                float elapsed = time - _popInTimes[i];
                if (elapsed > POP_IN_DURATION)
                {
                    // Expired — clear slot to avoid re-checking
                    _popInTimes[i] = -1f;
                    continue;
                }

                GridCoord c = _popInCoords[i];
                if (c.X == x && c.Y == y && c.Layer == layer)
                {
                    // Active pop-in: scale from 0 to 1 over POP_IN_DURATION
                    return elapsed / POP_IN_DURATION;
                }
            }

            return 1f;
        }

        // ===== TARGET HIGHLIGHT API (Phase 2D) =====

        /// <summary>
        /// Enable or disable the tower target highlight glow.
        /// Called when ChaosManager enters/exits earthquake targeting mode.
        /// </summary>
        public void SetHighlightActive(bool active)
        {
            _highlightActive = active;
        }

        // ===== RENDER =====

        /// <summary>
        /// Draw all tower blocks. Call from MonoBehaviour.Update or LateUpdate.
        /// </summary>
        public void Render()
        {
            if (_vizConfig.BlockMesh == null || _vizConfig.BlockMaterial == null)
                return;

            // Phase 2C: If any pop-in animations are active, force rebuild each frame
            // to update scale transitions smoothly
            if (HasActivePopIns())
            {
                _dirty = true;
            }

            if (_dirty)
            {
                Rebuild();
            }

            // Phase 2D: Smoothly animate highlight brightness
            if (_highlightActive)
            {
                _highlightBrightness += Time.deltaTime * 8f;
                if (_highlightBrightness > 1f) _highlightBrightness = 1f;
            }
            else
            {
                _highlightBrightness -= Time.deltaTime * 8f;
                if (_highlightBrightness < 0f) _highlightBrightness = 0f;
            }

            // Draw blocks per layer with distinct colors from shared static array
            for (int layer = 0; layer < _grid.LayerCount; layer++)
            {
                if (_blockLayerCount[layer] > 0)
                {
                    Color c = (layer < LayerColors.Length) ? LayerColors[layer] : _vizConfig.BlockBaseColor;

                    // Phase 2D: Brighten blocks when highlight is active
                    if (_highlightBrightness > 0f)
                    {
                        c = Color.Lerp(c, Color.white, _highlightBrightness * 0.25f);
                    }

                    DrawInstancedRange(_vizConfig.BlockMaterial, _blockMatrices, _blockLayerStart[layer], _blockLayerCount[layer], c);
                }
            }

            // Draw ramps with optional separate material
            if (_rampCount > 0)
            {
                Material rampMat = (_vizConfig.RampMaterial != null)
                    ? _vizConfig.RampMaterial : _vizConfig.BlockMaterial;
                DrawInstancedRange(rampMat, _rampMatrices, 0, _rampCount, _vizConfig.RampColor);
            }
        }

        /// <summary>
        /// Check if any pop-in animations are still active.
        /// </summary>
        private bool HasActivePopIns()
        {
            float time = Time.time;
            for (int i = 0; i < POP_IN_BUFFER_SIZE; i++)
            {
                if (_popInTimes[i] >= 0f && (time - _popInTimes[i]) <= POP_IN_DURATION)
                    return true;
            }
            return false;
        }

        private void DrawInstancedRange(Material material, Matrix4x4[] matrices, int startOffset, int count, Color color)
        {
            _propertyBlock.SetColor("_BaseColor", color);

            bool hasWobble = _wobbleOffset.x != 0f || _wobbleOffset.y != 0f || _wobbleOffset.z != 0f;

            int remaining = count;
            int offset = startOffset;

            while (remaining > 0)
            {
                int batchCount = remaining > BATCH_SIZE ? BATCH_SIZE : remaining;

                Matrix4x4[] batch;
                if (!hasWobble && offset == 0 && batchCount == matrices.Length)
                {
                    batch = matrices;
                }
                else
                {
                    batch = new Matrix4x4[batchCount];
                    System.Array.Copy(matrices, offset, batch, 0, batchCount);

                    // Apply wobble offset to matrix translations (m03=x, m13=y, m23=z)
                    if (hasWobble)
                    {
                        for (int i = 0; i < batchCount; i++)
                        {
                            batch[i].m03 += _wobbleOffset.x;
                            batch[i].m13 += _wobbleOffset.y;
                            batch[i].m23 += _wobbleOffset.z;
                        }
                    }
                }

                Graphics.DrawMeshInstanced(
                    _vizConfig.BlockMesh,
                    0,
                    material,
                    batch,
                    batchCount,
                    _propertyBlock
                );

                offset += batchCount;
                remaining -= batchCount;
            }
        }

        // ===== FOOTPRINT CHECK =====

        /// <summary>
        /// Check if a cell is within the tower footprint area (with margin) for a given layer.
        /// </summary>
        private bool IsInTowerArea(int x, int y, int layer)
        {
            int layerWidth = _towerBaseWidth - layer * _shrinkPerLayer * 2;
            if (layerWidth <= 0) return false;

            int halfW = layerWidth / 2;
            int minX = _towerCenterX - halfW - FOOTPRINT_MARGIN;
            int maxX = _towerCenterX + halfW + FOOTPRINT_MARGIN;
            int minY = _towerCenterY - halfW - FOOTPRINT_MARGIN;
            int maxY = _towerCenterY + halfW + FOOTPRINT_MARGIN;

            return x >= minX && x <= maxX && y >= minY && y <= maxY;
        }

        /// <summary>
        /// Current block count being rendered.
        /// </summary>
        public int BlockCount { get { return _blockCount; } }

        /// <summary>
        /// Current ramp count being rendered.
        /// </summary>
        public int RampCount { get { return _rampCount; } }
    }
}
