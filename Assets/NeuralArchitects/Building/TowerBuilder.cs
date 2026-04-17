// TowerBuilder.cs - Phase 3: Building Logic
// Tower construction manager with build site generation, structural rules,
// grid change batching, and ramp auto-placement.

using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Manages tower construction: generates build sites per layer,
    /// validates structural support, batches grid changes, and auto-places ramps.
    /// </summary>
    public class TowerBuilder
    {
        // ===== CONFIGURATION =====

        private readonly SharedGrid _grid;
        private readonly BuildingConfig _config;
        private readonly RewardPipeline _rewardPipeline;
        private MetricsCollector _metricsCollector;

        // ===== BUILD SITES =====

        private BuildSite[] _sites;
        private int _siteCount;
        private int _siteCapacity;

        // ===== GRID CHANGE BATCHING =====

        private GridChange[] _pendingChanges;
        private int _pendingChangeCount;

        // ===== STATS =====

        /// <summary>
        /// Total blocks placed across all layers.
        /// </summary>
        public int TotalBlocksPlaced { get; private set; }

        /// <summary>
        /// Blocks placed per layer (for promotion logic).
        /// </summary>
        private int[] _blocksPerLayer;

        /// <summary>
        /// Total sites per layer (for fill ratio).
        /// </summary>
        private int[] _totalSitesPerLayer;

        /// <summary>
        /// Current build sites available for claiming.
        /// </summary>
        public int AvailableSites
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _siteCount; i++)
                {
                    if (_sites[i].IsAvailable) count++;
                }
                return count;
            }
        }

        /// <summary>
        /// Highest layer with at least one built block.
        /// </summary>
        public int HighestBuiltLayer { get; private set; }

        /// <summary>
        /// Total build site count.
        /// </summary>
        public int TotalSiteCount { get { return _siteCount; } }

        /// <summary>
        /// Tower center X coordinate on the grid.
        /// </summary>
        public int TowerCenterX { get { return _config.TowerCenterX; } }

        /// <summary>
        /// Tower center Y coordinate on the grid.
        /// </summary>
        public int TowerCenterY { get { return _config.TowerCenterY; } }

        /// <summary>
        /// Tower footprint radius (half of base width).
        /// </summary>
        public int TowerFootprintRadius { get { return _config.TowerBaseWidth / 2; } }

        /// <summary>
        /// Number of built blocks on a specific layer.
        /// </summary>
        public int GetBlocksOnLayer(int layer)
        {
            if (layer < 0 || layer >= _blocksPerLayer.Length) return 0;
            return _blocksPerLayer[layer];
        }

        // ===== RAMP TRACKING =====

        /// <summary>
        /// Whether layer ramps have been placed for layer N→N+1 transition.
        /// Index = lower layer (layer whose fill triggered ramp placement).
        /// </summary>
        private bool[] _rampsPlacedForLayer;

        /// <summary>
        /// Pre-computed ramp positions reserved from building.
        /// 4 per layer transition (N, S, E, W). Index = lowerLayer * 4 + direction.
        /// </summary>
        private GridCoord[] _reservedRampCells;

        // ===== TUNABLE PARAMETERS (adjusted by MetaArchitect) =====

        private float _promotionThreshold = 0.40f;
        private float _fullPromotionThreshold = 0.80f;
        private float _rampFillThreshold = 0.40f;


        // ===== GRID CHANGE STRUCT =====

        private struct GridChange
        {
            public GridCoord Coord;
            public CellState FlagsToSet;
            public CellState FlagsToClear;
            public bool IsSet; // true = SetCellFlags, false = ClearCellFlags
        }

        // ===== CONSTRUCTOR =====

        /// <summary>
        /// Create a tower builder.
        /// </summary>
        public TowerBuilder(SharedGrid grid, BuildingConfig config, RewardPipeline rewardPipeline)
        {
            _grid = grid;
            _config = config;
            _rewardPipeline = rewardPipeline;

            // Estimate capacity: base area * layers
            _siteCapacity = config.TowerBaseWidth * config.TowerBaseWidth * _grid.LayerCount;
            _sites = new BuildSite[_siteCapacity];
            _siteCount = 0;

            _pendingChanges = new GridChange[config.MaxPendingChanges];
            _pendingChangeCount = 0;

            _blocksPerLayer = new int[_grid.LayerCount];
            _totalSitesPerLayer = new int[_grid.LayerCount];
            _rampsPlacedForLayer = new bool[_grid.LayerCount];

            ComputeReservedRampPositions();
        }

        /// <summary>
        /// Set the metrics collector for build throughput tracking.
        /// </summary>
        public void SetMetricsCollector(MetricsCollector metrics)
        {
            _metricsCollector = metrics;
        }

        /// <summary>
        /// Pre-compute 4 ramp positions per layer transition (N, S, E, W).
        /// These cells are reserved from building so ramps can always be placed.
        /// Ramp is placed just OUTSIDE the upper footprint edge, on the lower layer.
        /// </summary>
        private void ComputeReservedRampPositions()
        {
            int maxTransitions = _grid.LayerCount - 1;
            _reservedRampCells = new GridCoord[maxTransitions * 4];

            for (int layer = 0; layer < maxTransitions; layer++)
            {
                int upperLayer = layer + 1;
                int upperWidth = _config.TowerBaseWidth - upperLayer * _config.ShrinkPerLayer * 2;
                if (upperWidth < 2)
                {
                    for (int d = 0; d < 4; d++)
                        _reservedRampCells[layer * 4 + d] = GridCoord.Invalid;
                    continue;
                }

                int halfW = upperWidth / 2;
                int uStartX = _config.TowerCenterX - halfW;
                int uStartY = _config.TowerCenterY - halfW;
                int uEndX = uStartX + upperWidth - 1;
                int uEndY = uStartY + upperWidth - 1;
                int midX = (uStartX + uEndX) / 2;
                int midY = (uStartY + uEndY) / 2;

                // North: center of north edge, one row outside upper footprint
                _reservedRampCells[layer * 4 + 0] = new GridCoord(midX, uStartY - 1, layer);
                // South: center of south edge
                _reservedRampCells[layer * 4 + 1] = new GridCoord(midX, uEndY + 1, layer);
                // East: center of east edge
                _reservedRampCells[layer * 4 + 2] = new GridCoord(uEndX + 1, midY, layer);
                // West: center of west edge
                _reservedRampCells[layer * 4 + 3] = new GridCoord(uStartX - 1, midY, layer);

            }
        }

        // ===== INITIALIZATION =====

        /// <summary>
        /// Generate initial build sites for the tower.
        /// Creates the pyramid footprint for each layer.
        /// </summary>
        public void GenerateBuildSites()
        {
            _siteCount = 0;

            int maxBuildLayers = (_config.MaxLayers > 0 && _config.MaxLayers < _grid.LayerCount)
                ? _config.MaxLayers : _grid.LayerCount;

            for (int layer = 0; layer < maxBuildLayers; layer++)
            {
                int layerWidth = _config.TowerBaseWidth - layer * _config.ShrinkPerLayer * 2;
                if (layerWidth < 2) break;

                int halfW = layerWidth / 2;
                int startX = _config.TowerCenterX - halfW;
                int startY = _config.TowerCenterY - halfW;
                int priority = (_grid.LayerCount - layer) * 100; // Lower layers = higher priority

                for (int dy = 0; dy < layerWidth; dy++)
                {
                    for (int dx = 0; dx < layerWidth; dx++)
                    {
                        int x = startX + dx;
                        int y = startY + dy;

                        if (x < 0 || x >= _grid.Width || y < 0 || y >= _grid.Height)
                            continue;

                        GridCoord target = new GridCoord(x, y, layer);

                        // Skip cells reserved for ramp placement
                        bool reserved = false;
                        for (int r = 0; r < _reservedRampCells.Length; r++)
                        {
                            if (_reservedRampCells[r].X == x &&
                                _reservedRampCells[r].Y == y &&
                                _reservedRampCells[r].Layer == layer)
                            {
                                reserved = true;
                                break;
                            }
                        }
                        if (reserved) continue;

                        // Skip if already built
                        CellState cellState = _grid.GetCell(target);
                        if ((cellState & CellState.Built) != 0)
                            continue;

                        // Find standing cell (adjacent walkable on same layer)
                        GridCoord standing = FindStandingCell(target);
                        if (standing == GridCoord.Invalid) continue;

                        if (_siteCount >= _siteCapacity) break;

                        // Foundation layer (0) gets highest priority
                        int sitePriority = priority;
                        if (layer == 0)
                            sitePriority += 1000;
                        // Center-first priority: cells closer to tower center get built first.
                        // This keeps edges clear longer, ensuring ramp positions stay accessible
                        // and agents can always path through the perimeter to reach inner sites.
                        // Multiplier must dominate the distance factor in ClaimBuildSite scoring
                        // (score = dist - priority/10). For 30x30 base: center bonus = 750 → 75 score pts,
                        // vs max distance diff ~30. Center always wins.
                        int halfLayer = layerWidth / 2;
                        int distCX = dx - halfLayer;
                        if (distCX < 0) distCX = -distCX;
                        int distCY = dy - halfLayer;
                        if (distCY < 0) distCY = -distCY;
                        int centerDist = distCX + distCY;
                        sitePriority += (layerWidth - centerDist) * 25;
                        // Structural support bonus: cells that can provide support for the
                        // layer above footprint get higher priority than pure edge decoration.
                        // This ensures the tower is actually buildable upward.
                        if (layer < _grid.LayerCount - 1 && IsUnderUpperFootprint(x, y, layer))
                            sitePriority += 100;

                        _sites[_siteCount] = new BuildSite
                        {
                            TargetCell = target,
                            StandingCell = standing,
                            Priority = sitePriority,
                            IsAvailable = CanBuildAt(target, layer),
                            ClaimedByAgent = -1
                        };
                        _siteCount++;
                    }
                }
            }

            // Count total sites per layer (for fill ratio calculation)
            for (int l = 0; l < _grid.LayerCount; l++)
                _totalSitesPerLayer[l] = 0;
            for (int i = 0; i < _siteCount; i++)
                _totalSitesPerLayer[_sites[i].TargetCell.Layer]++;

            // Sort by priority (high first) — simple insertion sort, done once
            SortSitesByPriority();

            // Diagnostic: log per-layer build site counts
            for (int l = 0; l < _grid.LayerCount; l++)
            {
                if (_totalSitesPerLayer[l] > 0)
                {
                    int avail = 0;
                    for (int s = 0; s < _siteCount; s++)
                    {
                        if (_sites[s].TargetCell.Layer == l && _sites[s].IsAvailable) avail++;
                    }
                    int layerW = _config.TowerBaseWidth - l * _config.ShrinkPerLayer * 2;
                    Debug.Log(string.Concat("[BuildSites] Layer ", l.ToString(),
                        ": ", _totalSitesPerLayer[l].ToString(), " sites (",
                        avail.ToString(), " available), footprint ",
                        layerW.ToString(), "x", layerW.ToString()));
                }
            }
            // Compact init summary: per-layer avail counts
            string initSummary = "[Init] Site availability: ";
            int totalAvailAtInit = 0;
            for (int l = 0; l < _grid.LayerCount; l++)
            {
                if (_totalSitesPerLayer[l] == 0) continue;
                int avail2 = 0;
                for (int s = 0; s < _siteCount; s++)
                {
                    if (_sites[s].TargetCell.Layer == l && _sites[s].IsAvailable) avail2++;
                }
                totalAvailAtInit += avail2;
                initSummary = string.Concat(initSummary, "L", l.ToString(), "=",
                    avail2.ToString(), "/", _totalSitesPerLayer[l].ToString(), " ");
            }
            Debug.Log(initSummary);

            Debug.Log(string.Concat("[BuildSites] Total: ", _siteCount.ToString(),
                " sites across ", maxBuildLayers.ToString(), " layers",
                " (", totalAvailAtInit.ToString(), " available at init)"));
        }

        // ===== BUILD OPERATIONS =====

        /// <summary>
        /// Claim a build site for an agent. Returns the site index, or -1 if none available.
        /// Only returns sites that pass structural validation.
        /// </summary>
        public int ClaimBuildSite(int agentId, GridCoord agentPosition)
        {
            int bestIdx = -1;
            int bestScore = int.MaxValue;

            // Gradual layer promotion: when layer N fills past threshold, SOME agents
            // start building on layer N+1. This prevents all agents abandoning layer 0.
            // - At fill threshold-80%: only 30% of agents get promotion bonus (hash-based)
            // - At fill 80%+: all agents get promotion bonus (layer is nearly complete)
            // _promotionThreshold and _fullPromotionThreshold are tunable via MetaArchitect.
            const int PROMOTION_BONUS = 150;

            // Deterministic per-agent promotion check (no RNG call — uses agent ID hash)
            // agentId % 10 < 3 → 30% of agents are "early promoters"
            bool isEarlyPromoter = (agentId % 10) < 3;

            for (int i = 0; i < _siteCount; i++)
            {
                if (!_sites[i].IsAvailable) continue;
                if (_sites[i].ClaimedByAgent >= 0) continue;

                // Verify structural support is still valid
                if (!CanBuildAt(_sites[i].TargetCell, _sites[i].TargetCell.Layer))
                {
                    _sites[i].IsAvailable = false;
                    continue;
                }

                int dist = GridCoord.Manhattan(agentPosition, _sites[i].StandingCell);
                // Favor higher priority sites, but also consider distance
                int score = dist - _sites[i].Priority / 10;

                // Layer promotion: if the layer BELOW this site is filled enough, boost this site
                int siteLayer = _sites[i].TargetCell.Layer;
                if (siteLayer > 0)
                {
                    int belowLayer = siteLayer - 1;
                    int belowTotal = _totalSitesPerLayer[belowLayer];
                    if (belowTotal > 0)
                    {
                        float fillRatio = (float)_blocksPerLayer[belowLayer] / belowTotal;
                        // Full promotion: all agents go up when layer is nearly complete
                        if (fillRatio >= _fullPromotionThreshold)
                        {
                            score -= PROMOTION_BONUS;
                        }
                        // Partial promotion: only 30% of agents go up early
                        else if (fillRatio >= _promotionThreshold && isEarlyPromoter)
                        {
                            score -= PROMOTION_BONUS;
                        }
                    }
                }

                if (score < bestScore)
                {
                    bestScore = score;
                    bestIdx = i;
                }
            }

            if (bestIdx >= 0)
            {
                _sites[bestIdx].ClaimedByAgent = agentId;
            }

            return bestIdx;
        }

        /// <summary>
        /// Release a claimed build site (agent gave up or completed).
        /// </summary>
        public void ReleaseBuildSite(int siteIndex)
        {
            if (siteIndex < 0 || siteIndex >= _siteCount) return;
            _sites[siteIndex].ClaimedByAgent = -1;
        }

        /// <summary>
        /// Place a block at a build site. Returns true if successful.
        /// Batches the grid change for end-of-frame flush.
        /// </summary>
        public bool PlaceBlock(int siteIndex)
        {
            if (siteIndex < 0 || siteIndex >= _siteCount) return false;

            BuildSite site = _sites[siteIndex];
            GridCoord target = site.TargetCell;

            // Final validation
            if (!CanBuildAt(target, target.Layer))
            {
                _sites[siteIndex].IsAvailable = false;
                _sites[siteIndex].ClaimedByAgent = -1;
                return false;
            }

            // Apply Built flag immediately so CanBuildAt sees it for structural support checks.
            // The Blocked flag is queued for end-of-frame flush to batch pathfinding graph updates.
            _grid.SetCellFlags(target, CellState.Built);
            QueueGridChange(target, CellState.Blocked, CellState.Empty, true);

            // Mark site as no longer available
            _sites[siteIndex].IsAvailable = false;
            _sites[siteIndex].ClaimedByAgent = -1;

            TotalBlocksPlaced++;
            _blocksPerLayer[target.Layer]++;

            // Sprint 2A: record build timestamp for RPM calculation
            if (_metricsCollector != null)
                _metricsCollector.RegisterBuild();

            // Track highest built layer
            if (target.Layer > HighestBuiltLayer)
                HighestBuiltLayer = target.Layer;

            // Layer ramp placement: when layer N reaches fill threshold, place ramps for N→N+1
            if (_config.AutoPlaceRamps)
            {
                CheckAndPlaceLayerRamps(target.Layer);
            }

            // Update available sites — neighbors may now have structural support
            RefreshSiteAvailability(target);

            return true;
        }

        /// <summary>
        /// Get build site data by index.
        /// </summary>
        public BuildSite GetSite(int index)
        {
            return _sites[index];
        }

        // ===== GRID CHANGE BATCHING =====

        /// <summary>
        /// Flush all pending grid changes. Call once per frame after all agents have acted.
        /// After flushing, revalidates standing cells for active build sites that may
        /// have been invalidated by newly blocked cells.
        /// </summary>
        public void FlushGridChanges()
        {
            if (_pendingChangeCount == 0) return;

            for (int i = 0; i < _pendingChangeCount; i++)
            {
                GridChange change = _pendingChanges[i];
                if (change.IsSet)
                {
                    _grid.SetCellFlags(change.Coord, change.FlagsToSet);
                }
                else
                {
                    _grid.ClearCellFlags(change.Coord, change.FlagsToClear);
                }
            }
            _pendingChangeCount = 0;

            // Revalidate standing cells — placed blocks may have blocked them
            RevalidateStandingCells();
        }

        /// <summary>
        /// After grid changes, check that all available/claimed build site standing cells
        /// are still walkable. If not, find a new standing cell or disable the site.
        /// </summary>
        private void RevalidateStandingCells()
        {


            for (int i = 0; i < _siteCount; i++)
            {
                // Only check sites that agents might try to path to
                if (!_sites[i].IsAvailable && _sites[i].ClaimedByAgent < 0) continue;

                GridCoord standing = _sites[i].StandingCell;
                if (standing == GridCoord.Invalid || !_grid.IsWalkable(standing))
                {
                    // Try to find a new standing cell
                    GridCoord newStanding = FindStandingCell(_sites[i].TargetCell);
                    if (newStanding != GridCoord.Invalid)
                    {
                        _sites[i].StandingCell = newStanding;
                    }
                    else
                    {
                        // No walkable neighbor — disable the site
                        _sites[i].IsAvailable = false;
                        _sites[i].ClaimedByAgent = -1;
                    }
                }
            }
        }

        private void QueueGridChange(GridCoord coord, CellState flagsToSet, CellState flagsToClear, bool isSet)
        {
            if (_pendingChangeCount >= _pendingChanges.Length)
            {
                // Force flush if buffer full
                FlushGridChanges();
            }

            _pendingChanges[_pendingChangeCount] = new GridChange
            {
                Coord = coord,
                FlagsToSet = flagsToSet,
                FlagsToClear = flagsToClear,
                IsSet = isSet
            };
            _pendingChangeCount++;
        }

        /// <summary>
        /// Number of pending grid changes waiting to be flushed.
        /// </summary>
        public int PendingChangeCount { get { return _pendingChangeCount; } }

        // ===== STRUCTURAL VALIDATION =====

        /// <summary>
        /// Check if a block can be built at the given coordinate.
        /// Layer 0 always valid. Higher layers need support below.
        /// </summary>
        private bool CanBuildAt(GridCoord coord, int layer)
        {
            // Already built?
            CellState state = _grid.GetCell(coord);
            if ((state & CellState.Built) != 0) return false;

            // Layer 0: always buildable (foundation)
            if (layer == 0) return true;

            // Higher layers: need structural support from layer below
            int supportCount = 0;

            // Check the cell directly below
            GridCoord below = new GridCoord(coord.X, coord.Y, layer - 1);
            if (_grid.IsValid(below) && (_grid.GetCell(below) & CellState.Built) != 0)
                supportCount++;

            // Check cardinal neighbors below for additional support
            if (coord.X > 0)
            {
                GridCoord nb = new GridCoord(coord.X - 1, coord.Y, layer - 1);
                if (_grid.IsValid(nb) && (_grid.GetCell(nb) & CellState.Built) != 0)
                    supportCount++;
            }
            if (coord.X < _grid.Width - 1)
            {
                GridCoord nb = new GridCoord(coord.X + 1, coord.Y, layer - 1);
                if (_grid.IsValid(nb) && (_grid.GetCell(nb) & CellState.Built) != 0)
                    supportCount++;
            }
            if (coord.Y > 0)
            {
                GridCoord nb = new GridCoord(coord.X, coord.Y - 1, layer - 1);
                if (_grid.IsValid(nb) && (_grid.GetCell(nb) & CellState.Built) != 0)
                    supportCount++;
            }
            if (coord.Y < _grid.Height - 1)
            {
                GridCoord nb = new GridCoord(coord.X, coord.Y + 1, layer - 1);
                if (_grid.IsValid(nb) && (_grid.GetCell(nb) & CellState.Built) != 0)
                    supportCount++;
            }

            return supportCount >= _config.MinSupportCells;
        }

        // ===== RAMP PLACEMENT =====

        /// <summary>
        /// Check if a layer has reached the fill threshold to trigger ramp placement
        /// for the layer above. Called from PlaceBlock after each block is placed.
        /// Only marks as complete when at least 1 ramp is successfully placed.
        /// </summary>
        private void CheckAndPlaceLayerRamps(int builtLayer)
        {
            if (builtLayer >= _grid.LayerCount - 1) return;
            if (_rampsPlacedForLayer[builtLayer]) return;

            int totalSites = _totalSitesPerLayer[builtLayer];
            if (totalSites == 0) return;

            float fillRatio = (float)_blocksPerLayer[builtLayer] / totalSites;

            if (fillRatio >= _rampFillThreshold)
            {
                int placed = PlaceLayerRamps(builtLayer);
                // Only mark as done when at least 1 ramp placed — retry on next block otherwise
                if (placed > 0)
                    _rampsPlacedForLayer[builtLayer] = true;
            }
        }

        /// <summary>
        /// Place ramps at pre-computed reserved positions to connect layer N to layer N+1.
        /// Reserved positions are guaranteed walkable (never built on).
        /// Returns the number of ramps placed.
        /// </summary>
        private int PlaceLayerRamps(int lowerLayer)
        {
            int upperLayer = lowerLayer + 1;
            if (upperLayer >= _grid.LayerCount) return 0;

            int startIdx = lowerLayer * 4;
            int placed = 0;
            int[] logX = new int[4];
            int[] logY = new int[4];
            string[] skipReasons = new string[4];

            for (int d = 0; d < 4; d++)
            {
                GridCoord rampPos = _reservedRampCells[startIdx + d];
                if (rampPos == GridCoord.Invalid)
                {
                    skipReasons[d] = "invalid";
                    continue;
                }

                // Reserved cell should be walkable, but verify
                if (!_grid.IsWalkable(rampPos))
                {
                    CellState dbg = _grid.GetCell(rampPos);
                    skipReasons[d] = string.Concat("notWalkable flags=", ((byte)dbg).ToString());
                    continue;
                }

                // Already a ramp (e.g., retry after partial success)
                CellState state = _grid.GetCell(rampPos);
                if ((state & CellState.Ramp) != 0)
                {
                    skipReasons[d] = "alreadyRamp";
                    placed++; // Count existing ramps as success
                    logX[placed - 1] = rampPos.X;
                    logY[placed - 1] = rampPos.Y;
                    continue;
                }

                GridCoord aboveRamp = new GridCoord(rampPos.X, rampPos.Y, upperLayer);

                // Place ramp on lower layer
                QueueGridChange(rampPos, CellState.Ramp, CellState.Empty, true);

                // Ensure above cell is walkable and clear Blocked if set
                CellState aboveState = _grid.GetCell(aboveRamp);
                if ((aboveState & CellState.Blocked) != 0)
                {
                    QueueGridChange(aboveRamp, CellState.Empty, CellState.Blocked, false);
                }
                if ((aboveState & CellState.Walkable) == 0)
                {
                    QueueGridChange(aboveRamp, CellState.Walkable, CellState.Empty, true);
                }

                logX[placed] = rampPos.X;
                logY[placed] = rampPos.Y;
                skipReasons[d] = null;
                placed++;
            }

            // Log results
            float fill = (_totalSitesPerLayer[lowerLayer] > 0)
                ? (float)_blocksPerLayer[lowerLayer] / _totalSitesPerLayer[lowerLayer] * 100f : 0f;
            string positions = "";
            for (int i = 0; i < placed; i++)
            {
                if (i > 0) positions = string.Concat(positions, ", ");
                positions = string.Concat(positions, "(", logX[i].ToString(), ",", logY[i].ToString(), ")");
            }
            string skipped = "";
            string[] dirNames = { "N", "S", "E", "W" };
            for (int d = 0; d < 4; d++)
            {
                if (skipReasons[d] != null)
                    skipped = string.Concat(skipped, " ", dirNames[d], "=", skipReasons[d]);
            }
            Debug.Log(string.Concat("[LayerRamps] Layer ", lowerLayer.ToString(),
                "→", upperLayer.ToString(), ": placed ", placed.ToString(),
                " ramps at ", positions,
                " (fill=", fill.ToString("F0"), "%)",
                skipped.Length > 0 ? string.Concat(" skipped:", skipped) : ""));

            return placed;
        }

        // ===== HELPERS =====

        /// <summary>
        /// Check if a cell at (x, y, layer) is directly under or cardinally adjacent
        /// to any cell in the layer-above footprint. Used for structural priority.
        /// </summary>
        private bool IsUnderUpperFootprint(int x, int y, int layer)
        {
            int aboveLayer = layer + 1;
            int aboveWidth = _config.TowerBaseWidth - aboveLayer * _config.ShrinkPerLayer * 2;
            if (aboveWidth < 2) return false;

            int halfW = aboveWidth / 2;
            int aboveStartX = _config.TowerCenterX - halfW;
            int aboveStartY = _config.TowerCenterY - halfW;
            int aboveEndX = aboveStartX + aboveWidth - 1;
            int aboveEndY = aboveStartY + aboveWidth - 1;

            // Cell provides support if it's directly below or cardinally adjacent below
            // any cell in the above footprint. Expand the above footprint by 1 in each
            // direction to cover cardinal adjacency.
            return x >= aboveStartX - 1 && x <= aboveEndX + 1 &&
                   y >= aboveStartY - 1 && y <= aboveEndY + 1;
        }

        /// <summary>
        /// Check if a cell is inside the tower footprint on its layer.
        /// Used by agents to know when they need to retreat after placing a block.
        /// </summary>
        public bool IsInTowerFootprint(GridCoord coord)
        {
            int layerWidth = _config.TowerBaseWidth - coord.Layer * _config.ShrinkPerLayer * 2;
            if (layerWidth < 2) return false;
            int halfW = layerWidth / 2;
            int minX = _config.TowerCenterX - halfW;
            int maxX = _config.TowerCenterX + halfW - 1;
            int minY = _config.TowerCenterY - halfW;
            int maxY = _config.TowerCenterY + halfW - 1;
            return coord.X >= minX && coord.X <= maxX &&
                   coord.Y >= minY && coord.Y <= maxY;
        }

        // ===== BLOCK DESTRUCTION (Sprint 1: Chaos System) =====

        /// <summary>
        /// Called by ChaosManager after a block is destroyed.
        /// Re-enables the corresponding build site, fixes block counters,
        /// and recalculates HighestBuiltLayer if needed.
        /// </summary>
        public void OnBlockDestroyed(GridCoord coord)
        {
            // Find the matching build site and re-enable it
            for (int i = 0; i < _siteCount; i++)
            {
                if (_sites[i].TargetCell.X != coord.X ||
                    _sites[i].TargetCell.Y != coord.Y ||
                    _sites[i].TargetCell.Layer != coord.Layer)
                    continue;

                // Re-enable if structural support is still valid
                if (CanBuildAt(coord, coord.Layer))
                {
                    _sites[i].IsAvailable = true;
                    _sites[i].ClaimedByAgent = -1;
                    // Refresh standing cell since grid state changed
                    GridCoord standing = FindStandingCell(coord);
                    if (standing == GridCoord.Invalid)
                    {
                        _sites[i].IsAvailable = false; // No walkable neighbor
                    }
                    else
                    {
                        _sites[i].StandingCell = standing;
                    }
                }
                break;
            }

            // Decrement block counters
            if (coord.Layer >= 0 && coord.Layer < _blocksPerLayer.Length &&
                _blocksPerLayer[coord.Layer] > 0)
            {
                _blocksPerLayer[coord.Layer]--;
            }
            if (TotalBlocksPlaced > 0)
                TotalBlocksPlaced--;

            // Recalculate HighestBuiltLayer if we destroyed on the highest layer
            // and that layer is now empty
            if (coord.Layer == HighestBuiltLayer && _blocksPerLayer[coord.Layer] == 0)
            {
                HighestBuiltLayer = 0;
                for (int l = _blocksPerLayer.Length - 1; l >= 0; l--)
                {
                    if (_blocksPerLayer[l] > 0)
                    {
                        HighestBuiltLayer = l;
                        break;
                    }
                }
            }

        }

        /// <summary>
        /// Find the nearest walkable cell OUTSIDE the tower footprint.
        /// Used by agents to retreat after placing a block.
        /// Spiral search from the given position outward.
        /// </summary>
        public GridCoord FindRetreatCell(GridCoord from)
        {
            // First check if we're already outside the footprint
            if (!IsInTowerFootprint(from) && _grid.IsWalkable(from))
                return from;

            // Spiral outward to find a walkable cell outside the footprint
            for (int r = 1; r <= 16; r++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (dx > -r && dx < r && dy > -r && dy < r) continue; // Ring only
                        int nx = from.X + dx;
                        int ny = from.Y + dy;
                        if (nx < 0 || nx >= _grid.Width || ny < 0 || ny >= _grid.Height) continue;
                        GridCoord candidate = new GridCoord(nx, ny, from.Layer);
                        if (_grid.IsWalkable(candidate) && !IsInTowerFootprint(candidate))
                            return candidate;
                    }
                }
            }
            // Fallback: any walkable cell
            for (int r = 1; r <= 16; r++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (dx > -r && dx < r && dy > -r && dy < r) continue;
                        int nx = from.X + dx;
                        int ny = from.Y + dy;
                        if (nx < 0 || nx >= _grid.Width || ny < 0 || ny >= _grid.Height) continue;
                        GridCoord candidate = new GridCoord(nx, ny, from.Layer);
                        if (_grid.IsWalkable(candidate))
                            return candidate;
                    }
                }
            }
            return GridCoord.Invalid;
        }

        private GridCoord FindStandingCell(GridCoord target)
        {
            // Ring 1: 4 cardinal neighbors (preferred — shortest distance)
            int[] card = { -1, 0, 1, 0, 0, -1, 0, 1 };
            for (int d = 0; d < 4; d++)
            {
                int nx = target.X + card[d * 2];
                int ny = target.Y + card[d * 2 + 1];
                if (nx < 0 || nx >= _grid.Width || ny < 0 || ny >= _grid.Height) continue;
                GridCoord candidate = new GridCoord(nx, ny, target.Layer);
                if (_grid.IsWalkable(candidate))
                    return candidate;
            }

            // Ring 1: 4 diagonal neighbors
            int[] diag = { -1, -1, -1, 1, 1, -1, 1, 1 };
            for (int d = 0; d < 4; d++)
            {
                int nx = target.X + diag[d * 2];
                int ny = target.Y + diag[d * 2 + 1];
                if (nx < 0 || nx >= _grid.Width || ny < 0 || ny >= _grid.Height) continue;
                GridCoord candidate = new GridCoord(nx, ny, target.Layer);
                if (_grid.IsWalkable(candidate))
                    return candidate;
            }

            // Ring 2: cardinal at distance 2 (for heavily built interiors)
            int[] ring2 = { -2, 0, 2, 0, 0, -2, 0, 2 };
            for (int d = 0; d < 4; d++)
            {
                int nx = target.X + ring2[d * 2];
                int ny = target.Y + ring2[d * 2 + 1];
                if (nx < 0 || nx >= _grid.Width || ny < 0 || ny >= _grid.Height) continue;
                GridCoord candidate = new GridCoord(nx, ny, target.Layer);
                if (_grid.IsWalkable(candidate))
                    return candidate;
            }

            return GridCoord.Invalid;
        }

        private void RefreshSiteAvailability(GridCoord builtBlock)
        {
            // After building, check if sites on the layer above now have support.
            // A placed block can provide support to any layer-above site where the block
            // is directly below or cardinally adjacent below. We scan all layer-above sites
            // whose CanBuildAt check references the built block's position.
            int aboveLayer = builtBlock.Layer + 1;
            if (aboveLayer >= _grid.LayerCount) return;

            int totalAbove = 0;
            int nowAvailable = 0;
            int noStanding = 0;

            for (int i = 0; i < _siteCount; i++)
            {
                if (_sites[i].TargetCell.Layer != aboveLayer) continue;
                totalAbove++;
                if (_sites[i].IsAvailable) continue;
                if ((_grid.GetCell(_sites[i].TargetCell) & CellState.Built) != 0) continue;

                if (CanBuildAt(_sites[i].TargetCell, aboveLayer))
                {
                    _sites[i].IsAvailable = true;
                    // Refresh standing cell
                    GridCoord standing = FindStandingCell(_sites[i].TargetCell);
                    if (standing != GridCoord.Invalid)
                    {
                        _sites[i].StandingCell = standing;
                        nowAvailable++;
                    }
                    else
                    {
                        _sites[i].IsAvailable = false;
                        noStanding++;
                    }
                }
            }

        }

        // ===== META-ARCHITECT SETTERS =====

        /// <summary>
        /// Set the layer fill ratio at which partial promotion begins (30% early promoters).
        /// Called by MetaArchitect. Clamped to [0.10, 0.90].
        /// </summary>
        public void SetPromotionThreshold(float threshold)
        {
            if (threshold < 0.10f) threshold = 0.10f;
            if (threshold > 0.90f) threshold = 0.90f;
            _promotionThreshold = threshold;
        }

        /// <summary>
        /// Set the layer fill ratio at which ramps are auto-placed.
        /// Called by MetaArchitect. Clamped to [0.20, 0.80].
        /// </summary>
        public void SetRampFillThreshold(float threshold)
        {
            if (threshold < 0.20f) threshold = 0.20f;
            if (threshold > 0.80f) threshold = 0.80f;
            _rampFillThreshold = threshold;
        }

        /// <summary>
        /// Get the fill ratio for a specific layer. Returns 0 if layer index is out of range.
        /// </summary>
        public float GetLayerFillRatio(int layer)
        {
            if (layer < 0 || layer >= _totalSitesPerLayer.Length) return 0f;
            int total = _totalSitesPerLayer[layer];
            if (total == 0) return 0f;
            return (float)_blocksPerLayer[layer] / total;
        }

        private void SortSitesByPriority()
        {
            // Simple insertion sort (done once at init, count is bounded)
            for (int i = 1; i < _siteCount; i++)
            {
                BuildSite key = _sites[i];
                int j = i - 1;
                while (j >= 0 && _sites[j].Priority < key.Priority)
                {
                    _sites[j + 1] = _sites[j];
                    j--;
                }
                _sites[j + 1] = key;
            }
        }
    }
}
