// DemolitionOutpost.cs — Demolition Outpost State Machine
// Manages a single 3-floor outpost with entrance: construction (block-by-block), active state.
// Once built, stays for the entire match. Plain C# class. Zero per-frame allocations.

using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>Outpost lifecycle states.</summary>
    public enum OutpostState
    {
        None,
        Constructing,
        Active
    }

    /// <summary>
    /// Manages a single demolition outpost: 3-floor 3x3 block structure that appears
    /// block-by-block when maze pressure triggers alert. Entrance faces the tower.
    /// Indestructible by player actions. Never demolished once built.
    /// </summary>
    public class DemolitionOutpost
    {
        // ===== CONSTANTS =====

        /// <summary>Ground floor (8 blocks, 1 entrance gap) + second floor (9) + third floor/roof (9) = 26.</summary>
        private const int BLOCK_COUNT = 26;
        private const float CONSTRUCTION_DURATION = 26f;
        private const float BLOCK_INTERVAL = CONSTRUCTION_DURATION / BLOCK_COUNT;
        private const float POP_IN_DURATION = 0.3f;

        private static readonly Color OUTPOST_COLOR = new Color(0.25f, 0.3f, 0.4f);

        // ===== STATE =====

        private OutpostState _state;
        private GridCoord _origin;
        private int _entranceLocalIndex;
        private readonly GridCoord[] _cells;
        private readonly int[] _buildOrder;
        private int _builtCount;
        private float _constructionStartTime;
        private readonly float[] _blockPlaceTimes;

        // ===== CONSTRUCTOR =====

        /// <summary>Create a new outpost manager (starts in None state).</summary>
        public DemolitionOutpost()
        {
            _state = OutpostState.None;
            _cells = new GridCoord[BLOCK_COUNT];
            _buildOrder = new int[BLOCK_COUNT];
            _blockPlaceTimes = new float[BLOCK_COUNT];
            _builtCount = 0;
            _constructionStartTime = 0f;

            for (int i = 0; i < BLOCK_COUNT; i++)
            {
                _blockPlaceTimes[i] = -1f;
            }
        }

        // ===== PUBLIC ACCESSORS =====

        /// <summary>Current outpost state.</summary>
        public OutpostState State { get { return _state; } }

        /// <summary>Number of blocks built so far (0-26).</summary>
        public int BuiltCount { get { return _builtCount; } }

        /// <summary>Origin (bottom-left) of the 3x3 outpost.</summary>
        public GridCoord Origin { get { return _origin; } }

        /// <summary>
        /// Get the grid coordinate of the outpost entrance (walkable cell facing tower).
        /// </summary>
        public GridCoord GetEntrancePosition()
        {
            if (_state == OutpostState.None) return new GridCoord(0, 0, 0);

            int col = _entranceLocalIndex % 3;
            int row = _entranceLocalIndex / 3;
            return new GridCoord(_origin.X + col, _origin.Y + (2 - row), 0);
        }

        /// <summary>
        /// Get the spawn position for demolition units: one cell outside the entrance,
        /// in the direction the entrance faces (away from outpost center, toward tower).
        /// </summary>
        public GridCoord GetSpawnPosition()
        {
            GridCoord entrance = GetEntrancePosition();

            // Entrance direction: offset from outpost center toward entrance, then one more step
            // entranceLocalIndex: 1=top, 3=left, 5=right, 7=bottom
            int dirX = 0;
            int dirY = 0;
            if (_entranceLocalIndex == 1) dirY = 1;       // top → +Y
            else if (_entranceLocalIndex == 7) dirY = -1;  // bottom → -Y
            else if (_entranceLocalIndex == 3) dirX = -1;  // left → -X
            else if (_entranceLocalIndex == 5) dirX = 1;   // right → +X

            return new GridCoord(entrance.X + dirX, entrance.Y + dirY, 0);
        }

        // ===== CONSTRUCTION =====

        /// <summary>
        /// Start constructing an outpost at the given origin.
        /// Entrance faces toward the tower center.
        /// Does not modify grid — blocks are placed one at a time during Tick.
        /// </summary>
        public void StartConstruction(GridCoord origin, float currentTime,
            int towerCenterX, int towerCenterY)
        {
            _origin = origin;
            _state = OutpostState.Constructing;
            _builtCount = 0;
            _constructionStartTime = currentTime;

            // Determine entrance direction: which edge faces the tower
            int outpostCX = origin.X + 1;
            int outpostCY = origin.Y + 1;
            int dx = towerCenterX - outpostCX;
            int dy = towerCenterY - outpostCY;

            // Entrance is the center cell of the edge facing the tower
            // 3x3 grid layout (local indices):
            // [0][1][2]   row y+2
            // [3][4][5]   row y+1
            // [6][7][8]   row y+0 (origin row)
            if (System.Math.Abs(dx) >= System.Math.Abs(dy))
            {
                // Horizontal dominant
                _entranceLocalIndex = dx > 0 ? 5 : 3; // right or left center
            }
            else
            {
                // Vertical dominant
                _entranceLocalIndex = dy > 0 ? 1 : 7; // top or bottom center
            }
            int entranceLocalIndex = _entranceLocalIndex;

            // ===== BUILD CELLS =====
            // Layer 0: 3x3 minus entrance = 8 blocks (indices 0-7 in _cells)
            // Layer 1: full 3x3 = 9 blocks (indices 8-16 in _cells)
            // Layer 2: full 3x3 = 9 blocks (indices 17-25 in _cells)

            int cellIdx = 0;

            // Ground floor (layer 0) — skip entrance cell
            for (int row = 0; row < 3; row++)
            {
                for (int col = 0; col < 3; col++)
                {
                    int localIdx = row * 3 + col;
                    if (localIdx == entranceLocalIndex) continue;

                    // Note: row 0 = y+2, row 1 = y+1, row 2 = y+0 to match layout above
                    _cells[cellIdx] = new GridCoord(origin.X + col, origin.Y + (2 - row), 0);
                    cellIdx++;
                }
            }
            // cellIdx should be 8

            // Second floor (layer 1) — full 3x3
            for (int row = 0; row < 3; row++)
            {
                for (int col = 0; col < 3; col++)
                {
                    _cells[cellIdx] = new GridCoord(origin.X + col, origin.Y + (2 - row), 1);
                    cellIdx++;
                }
            }
            // cellIdx should be 17

            // Third floor / roof (layer 2) — full 3x3
            for (int row = 0; row < 3; row++)
            {
                for (int col = 0; col < 3; col++)
                {
                    _cells[cellIdx] = new GridCoord(origin.X + col, origin.Y + (2 - row), 2);
                    cellIdx++;
                }
            }
            // cellIdx should be 26

            // ===== BUILD ORDER =====
            // Phase 1 (0-7): ground floor — corners first, then edges (no entrance), then center
            // Phase 2 (8-16): second floor — corners, edges, center

            int orderIdx = 0;

            // Ground floor corners (local indices 0,2,6,8 minus any that is entrance)
            int[] groundCorners = { 0, 2, 6, 8 };
            for (int i = 0; i < 4; i++)
            {
                int ci = FindCellByLocal(groundCorners[i], entranceLocalIndex, origin, 0);
                if (ci >= 0) _buildOrder[orderIdx++] = ci;
            }

            // Ground floor edges (local indices 1,3,5,7 minus entrance)
            int[] groundEdges = { 1, 3, 5, 7 };
            for (int i = 0; i < 4; i++)
            {
                int ci = FindCellByLocal(groundEdges[i], entranceLocalIndex, origin, 0);
                if (ci >= 0) _buildOrder[orderIdx++] = ci;
            }

            // Ground floor center (local index 4 if not entrance)
            {
                int ci = FindCellByLocal(4, entranceLocalIndex, origin, 0);
                if (ci >= 0) _buildOrder[orderIdx++] = ci;
            }

            // Second floor corners
            int[] upperCorners = { 0, 2, 6, 8 };
            for (int i = 0; i < 4; i++)
            {
                int ci = FindCellByLocal(upperCorners[i], -1, origin, 1);
                if (ci >= 0) _buildOrder[orderIdx++] = ci;
            }

            // Second floor edges
            int[] upperEdges = { 1, 3, 5, 7 };
            for (int i = 0; i < 4; i++)
            {
                int ci = FindCellByLocal(upperEdges[i], -1, origin, 1);
                if (ci >= 0) _buildOrder[orderIdx++] = ci;
            }

            // Second floor center
            {
                int ci = FindCellByLocal(4, -1, origin, 1);
                if (ci >= 0) _buildOrder[orderIdx++] = ci;
            }

            // Third floor corners
            int[] thirdCorners = { 0, 2, 6, 8 };
            for (int i = 0; i < 4; i++)
            {
                int ci = FindCellByLocal(thirdCorners[i], -1, origin, 2);
                if (ci >= 0) _buildOrder[orderIdx++] = ci;
            }

            // Third floor edges
            int[] thirdEdges = { 1, 3, 5, 7 };
            for (int i = 0; i < 4; i++)
            {
                int ci = FindCellByLocal(thirdEdges[i], -1, origin, 2);
                if (ci >= 0) _buildOrder[orderIdx++] = ci;
            }

            // Third floor center
            {
                int ci = FindCellByLocal(4, -1, origin, 2);
                if (ci >= 0) _buildOrder[orderIdx++] = ci;
            }

            // Reset placement times
            for (int i = 0; i < BLOCK_COUNT; i++)
            {
                _blockPlaceTimes[i] = -1f;
            }
        }

        /// <summary>
        /// Find the index in _cells for a given local 3x3 index on a specific layer.
        /// Returns -1 if the local index matches the entrance (skipped on layer 0).
        /// </summary>
        private int FindCellByLocal(int localIndex, int entranceLocalIndex, GridCoord origin, int layer)
        {
            if (layer == 0 && localIndex == entranceLocalIndex) return -1;

            int col = localIndex % 3;
            int row = localIndex / 3;
            int targetX = origin.X + col;
            int targetY = origin.Y + (2 - row);

            for (int i = 0; i < BLOCK_COUNT; i++)
            {
                if (_cells[i].X == targetX && _cells[i].Y == targetY && _cells[i].Layer == layer)
                    return i;
            }
            return -1;
        }

        // ===== TICK =====

        /// <summary>
        /// Update outpost construction. Places blocks one at a time based on elapsed time.
        /// </summary>
        public void Tick(float currentTime, SharedGrid grid)
        {
            if (_state != OutpostState.Constructing) return;

            float elapsed = currentTime - _constructionStartTime;

            // Check how many blocks should be placed by now
            int targetBuilt = (int)(elapsed / BLOCK_INTERVAL) + 1;
            if (targetBuilt > BLOCK_COUNT) targetBuilt = BLOCK_COUNT;

            // Place any new blocks
            while (_builtCount < targetBuilt)
            {
                int cellIndex = _buildOrder[_builtCount];
                GridCoord cell = _cells[cellIndex];

                // Mark cell as blocked
                grid.SetCellFlags(cell, CellState.Blocked);
                grid.ClearCellFlags(cell, CellState.Walkable);

                _blockPlaceTimes[_builtCount] = currentTime;
                _builtCount++;
            }

            // Construction complete
            if (_builtCount >= BLOCK_COUNT)
            {
                _state = OutpostState.Active;

                // Ensure entrance cell is walkable for unit spawning
                GridCoord entrance = GetEntrancePosition();
                grid.ClearCellFlags(entrance, CellState.Blocked);
                grid.SetCellFlags(entrance, CellState.Walkable);
            }
        }

        // ===== INDESTRUCTIBILITY =====

        /// <summary>
        /// Check if a grid coordinate is part of the outpost (constructing or active).
        /// Used by ChaosManager to prevent destruction.
        /// </summary>
        public bool IsOutpostCell(GridCoord coord)
        {
            if (_state == OutpostState.None) return false;

            for (int i = 0; i < BLOCK_COUNT; i++)
            {
                GridCoord cell = _cells[i];
                if (cell.X == coord.X && cell.Y == coord.Y && cell.Layer == coord.Layer)
                    return true;
            }

            return false;
        }

        // ===== RENDER DATA =====

        /// <summary>
        /// Fill render data arrays for GPU instanced rendering.
        /// Returns number of blocks to render.
        /// </summary>
        public int GetRenderData(Matrix4x4[] matrices, Color[] colors,
            VisualizationConfig vizConfig, float currentTime)
        {
            if (_state == OutpostState.None || _builtCount == 0) return 0;

            float cellSize = vizConfig.CellSize;
            float blockScale = cellSize * 0.95f;

            for (int i = 0; i < _builtCount; i++)
            {
                int cellIndex = _buildOrder[i];
                GridCoord cell = _cells[cellIndex];

                // World position — offset Y by half block height to sit ON the grid
                float wx = cell.X * cellSize;
                float wy = cell.Layer * vizConfig.LayerHeight + blockScale * 0.5f;
                float wz = cell.Y * cellSize;

                // Pop-in scale
                float scale = blockScale;
                if (_blockPlaceTimes[i] >= 0f)
                {
                    float popElapsed = currentTime - _blockPlaceTimes[i];
                    if (popElapsed < POP_IN_DURATION)
                    {
                        float t = popElapsed / POP_IN_DURATION;
                        scale *= t;
                    }
                }

                matrices[i] = Matrix4x4.TRS(
                    new Vector3(wx, wy, wz),
                    Quaternion.identity,
                    new Vector3(scale, scale, scale));

                colors[i] = OUTPOST_COLOR;
            }

            return _builtCount;
        }
    }
}
