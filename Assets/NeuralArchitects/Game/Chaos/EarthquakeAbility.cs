// EarthquakeAbility.cs - Sprint 2B-1: Earthquake Core System
// Stateless calculator for area-of-effect destruction. ChaosManager owns the lifecycle.
// Three destruction profiles (CENTRAL/MIDDLE/EDGE) based on horizontal distance from tower center.
// Uses DeterministicRNG for reproducible probability rolls.

using Unity.Collections;
using Unity.Mathematics;

namespace NeuralArchitects
{
    // ===== DESTRUCTION PROFILE =====

    /// <summary>
    /// Earthquake destruction profile. Determines which layers take more damage.
    /// </summary>
    public enum EarthquakeProfile
    {
        /// <summary>Dead center — heavy damage to foundation layers.</summary>
        Central,
        /// <summary>Middle ring — heavy damage to mid layers.</summary>
        Middle,
        /// <summary>Near edge — heavy damage to upper layers.</summary>
        Edge
    }

    // ===== CONFIGURATION =====

    /// <summary>
    /// Tunable parameters for earthquake destruction chances per profile.
    /// </summary>
    public struct EarthquakeConfig
    {
        // CENTRAL profile chances (layerRatio thresholds)
        public float CentralLowChance;       // layerRatio < 0.2
        public float CentralMidChance;       // layerRatio < 0.5
        public float CentralHighChance;      // layerRatio >= 0.5

        // MIDDLE profile chances
        public float MiddleLowChance;        // layerRatio < 0.2
        public float MiddleMidChance;        // layerRatio < 0.7
        public float MiddleHighChance;       // layerRatio >= 0.7

        // EDGE profile chances
        public float EdgeLowChance;          // layerRatio < 0.2
        public float EdgeMidChance;          // layerRatio < 0.5
        public float EdgeHighChance;         // layerRatio >= 0.5

        // Profile thresholds (normalizedDist from tower center)
        public float CentralThreshold;       // < this = CENTRAL
        public float MiddleThreshold;        // < this = MIDDLE, >= = EDGE

        // Minimum blocks to destroy
        public int MinBlocksDestroyed;

        /// <summary>
        /// Default design-doc values.
        /// </summary>
        public static EarthquakeConfig Default
        {
            get
            {
                return new EarthquakeConfig
                {
                    // CENTRAL: heavy foundation damage
                    CentralLowChance = 0.85f,
                    CentralMidChance = 0.55f,
                    CentralHighChance = 0.25f,

                    // MIDDLE: heavy mid-layer damage
                    MiddleLowChance = 0.45f,
                    MiddleMidChance = 0.75f,
                    MiddleHighChance = 0.45f,

                    // EDGE: heavy top damage
                    EdgeLowChance = 0.25f,
                    EdgeMidChance = 0.55f,
                    EdgeHighChance = 0.85f,

                    // Profile selection thresholds
                    CentralThreshold = 0.4f,
                    MiddleThreshold = 0.75f,

                    // Minimum blocks
                    MinBlocksDestroyed = 4
                };
            }
        }
    }

    // ===== EARTHQUAKE ABILITY =====

    /// <summary>
    /// Stateless calculator for earthquake area-of-effect destruction.
    /// ChaosManager creates one instance and calls CalculateDestruction per activation.
    /// </summary>
    public class EarthquakeAbility
    {
        private readonly EarthquakeConfig _config;

        /// <summary>
        /// Create earthquake ability with configurable destruction parameters.
        /// </summary>
        public EarthquakeAbility(EarthquakeConfig config)
        {
            _config = config;
        }

        /// <summary>
        /// Calculates which blocks to destroy based on click position.
        /// Returns count of blocks written to the output buffer.
        /// </summary>
        /// <param name="epicenterX">Grid X of click on layer 0</param>
        /// <param name="epicenterY">Grid Y of click on layer 0</param>
        /// <param name="towerCenterX">Tower footprint center X</param>
        /// <param name="towerCenterY">Tower footprint center Y</param>
        /// <param name="towerFootprintRadius">Half of tower base width</param>
        /// <param name="highestLayer">Current highest built layer</param>
        /// <param name="grid">SharedGrid reference for cell state queries</param>
        /// <param name="outputBuffer">Pre-allocated NativeList to write destroyed coords into</param>
        /// <returns>Number of blocks to destroy</returns>
        public int CalculateDestruction(
            int epicenterX, int epicenterY,
            int towerCenterX, int towerCenterY,
            int towerFootprintRadius,
            int highestLayer,
            SharedGrid grid,
            NativeList<GridCoord> outputBuffer)
        {
            outputBuffer.Clear();

            // Step 1: Determine horizontal distance category
            float dx = epicenterX - towerCenterX;
            float dy = epicenterY - towerCenterY;
            float distFromCenter = math.sqrt(dx * dx + dy * dy);
            float footprintRadius = math.max(towerFootprintRadius, 1f);
            float normalizedDist = distFromCenter / footprintRadius;

            EarthquakeProfile profile;
            if (normalizedDist < _config.CentralThreshold)
                profile = EarthquakeProfile.Central;
            else if (normalizedDist < _config.MiddleThreshold)
                profile = EarthquakeProfile.Middle;
            else
                profile = EarthquakeProfile.Edge;

            // Handle edge case: tower has 0 blocks (highestLayer = 0 with no blocks)
            // We still scan — if no Built cells exist, we return 0.

            // Step 2: Clamp scan center to tower footprint.
            // When epicenter is outside the footprint (clicking near but not on the tower),
            // shift the 3x3 scan to the nearest tower edge so we always hit tower blocks.
            int halfW = towerFootprintRadius;
            int footMinX = towerCenterX - halfW;
            int footMaxX = towerCenterX + halfW - 1;
            int footMinY = towerCenterY - halfW;
            int footMaxY = towerCenterY + halfW - 1;

            int scanCenterX = epicenterX;
            int scanCenterY = epicenterY;
            if (scanCenterX < footMinX) scanCenterX = footMinX;
            if (scanCenterX > footMaxX) scanCenterX = footMaxX;
            if (scanCenterY < footMinY) scanCenterY = footMinY;
            if (scanCenterY > footMaxY) scanCenterY = footMaxY;

            // For each cell in 3x3 area around CLAMPED scan center, scan ALL layers top-down.
            // Distance falloff: blocks farther from the ORIGINAL epicenter get reduced chance.
            int scanHighest = highestLayer;
            if (scanHighest < 0) scanHighest = 0;

            for (int sx = scanCenterX - 1; sx <= scanCenterX + 1; sx++)
            {
                for (int sy = scanCenterY - 1; sy <= scanCenterY + 1; sy++)
                {
                    // Bounds check
                    if (sx < 0 || sx >= grid.Width || sy < 0 || sy >= grid.Height)
                        continue;

                    // Distance falloff from ORIGINAL epicenter (not clamped center)
                    int distX = sx - epicenterX;
                    if (distX < 0) distX = -distX;
                    int distY = sy - epicenterY;
                    if (distY < 0) distY = -distY;
                    int manhattanDist = distX + distY;
                    float distMultiplier = GetDistanceFalloff(manhattanDist);

                    for (int layer = scanHighest; layer >= 0; layer--)
                    {
                        GridCoord coord = new GridCoord(sx, sy, layer);
                        if (!grid.IsValid(coord)) continue;

                        CellState state = grid.GetCell(coord);
                        if ((state & CellState.Built) == 0)
                            continue;

                        float chance = GetDestructionChance(profile, layer, scanHighest) * distMultiplier;
                        float roll = DeterministicRNG.NextFloat01();

                        if (roll < chance)
                        {
                            outputBuffer.Add(coord);
                        }
                    }
                }
            }

            // Step 3: Enforce minimum blocks (uses clamped scan center)
            if (outputBuffer.Length < _config.MinBlocksDestroyed)
            {
                EnforceMinimum(scanCenterX, scanCenterY, epicenterX, epicenterY,
                    scanHighest, grid, profile, outputBuffer);
            }

            return outputBuffer.Length;
        }

        /// <summary>
        /// Scan the 3x3 column area around the clamped scan center again and force-add
        /// blocks with highest destruction chance until minimum count is met.
        /// </summary>
        private void EnforceMinimum(
            int scanCenterX, int scanCenterY,
            int epicenterX, int epicenterY,
            int highestLayer,
            SharedGrid grid,
            EarthquakeProfile profile,
            NativeList<GridCoord> outputBuffer)
        {
            int needed = _config.MinBlocksDestroyed - outputBuffer.Length;
            if (needed <= 0) return;

            // Pick best candidates one at a time (greedy by chance * falloff)
            while (needed > 0)
            {
                float bestScore = -1f;
                GridCoord bestCoord = GridCoord.Invalid;

                for (int sx = scanCenterX - 1; sx <= scanCenterX + 1; sx++)
                {
                    for (int sy = scanCenterY - 1; sy <= scanCenterY + 1; sy++)
                    {
                        if (sx < 0 || sx >= grid.Width || sy < 0 || sy >= grid.Height)
                            continue;

                        int distX = sx - epicenterX;
                        if (distX < 0) distX = -distX;
                        int distY = sy - epicenterY;
                        if (distY < 0) distY = -distY;
                        float distMul = GetDistanceFalloff(distX + distY);

                        for (int layer = highestLayer; layer >= 0; layer--)
                        {
                            GridCoord coord = new GridCoord(sx, sy, layer);
                            if (!grid.IsValid(coord)) continue;

                            CellState state = grid.GetCell(coord);
                            if ((state & CellState.Built) == 0)
                                continue;

                            // Check if already in output buffer
                            bool alreadyAdded = false;
                            for (int o = 0; o < outputBuffer.Length; o++)
                            {
                                if (outputBuffer[o].X == coord.X &&
                                    outputBuffer[o].Y == coord.Y &&
                                    outputBuffer[o].Layer == coord.Layer)
                                {
                                    alreadyAdded = true;
                                    break;
                                }
                            }
                            if (alreadyAdded) continue;

                            float score = GetDestructionChance(profile, layer, highestLayer) * distMul;
                            if (score > bestScore)
                            {
                                bestScore = score;
                                bestCoord = coord;
                            }
                        }
                    }
                }

                // No more candidates found
                if (bestCoord.Layer < 0)
                    break;

                outputBuffer.Add(bestCoord);
                needed--;
            }
        }

        /// <summary>
        /// Distance falloff from original epicenter. Blocks close to where the player
        /// clicked get full chance; blocks farther away (due to scan center clamping) get less.
        /// </summary>
        private static float GetDistanceFalloff(int manhattanDist)
        {
            // dist 0-1: full effect (adjacent/on epicenter)
            // dist 2: 75% — one cell of clamping offset
            // dist 3: 50% — two cells of clamping offset
            // dist 4+: 30% — far edge, still does something
            if (manhattanDist <= 1) return 1.0f;
            if (manhattanDist == 2) return 0.75f;
            if (manhattanDist == 3) return 0.50f;
            return 0.30f;
        }

        /// <summary>
        /// Get the destruction probability for a block at the given layer.
        /// </summary>
        /// <param name="profile">Active earthquake profile</param>
        /// <param name="layer">Layer of the block</param>
        /// <param name="highestLayer">Current highest built layer</param>
        /// <returns>Destruction probability [0, 1]</returns>
        public float GetDestructionChance(EarthquakeProfile profile, int layer, int highestLayer)
        {
            // Avoid division by zero: if highestLayer is 0, all blocks are at ratio 0.0
            float layerRatio = (highestLayer > 0) ? (float)layer / highestLayer : 0f;

            switch (profile)
            {
                case EarthquakeProfile.Central:
                    if (layerRatio < 0.2f) return _config.CentralLowChance;
                    if (layerRatio < 0.5f) return _config.CentralMidChance;
                    return _config.CentralHighChance;

                case EarthquakeProfile.Middle:
                    if (layerRatio < 0.2f) return _config.MiddleLowChance;
                    if (layerRatio < 0.7f) return _config.MiddleMidChance;
                    return _config.MiddleHighChance;

                case EarthquakeProfile.Edge:
                    if (layerRatio < 0.2f) return _config.EdgeLowChance;
                    if (layerRatio < 0.5f) return _config.EdgeMidChance;
                    return _config.EdgeHighChance;

                default:
                    return 0.5f;
            }
        }

        /// <summary>
        /// Determine which profile applies for a given epicenter position.
        /// Useful for HUD display or debugging.
        /// </summary>
        public EarthquakeProfile GetProfile(
            int epicenterX, int epicenterY,
            int towerCenterX, int towerCenterY,
            int towerFootprintRadius)
        {
            float dx = epicenterX - towerCenterX;
            float dy = epicenterY - towerCenterY;
            float dist = math.sqrt(dx * dx + dy * dy);
            float footprint = math.max(towerFootprintRadius, 1f);
            float normalized = dist / footprint;

            if (normalized < _config.CentralThreshold)
                return EarthquakeProfile.Central;
            if (normalized < _config.MiddleThreshold)
                return EarthquakeProfile.Middle;
            return EarthquakeProfile.Edge;
        }
    }
}
