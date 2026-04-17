// MetaAction.cs - Phase 4a: MetaArchitect
// Parameters that the MetaArchitect can adjust via setters on existing systems.

namespace NeuralArchitects
{
    /// <summary>
    /// Action output from MetaArchitect. Contains tunable parameters
    /// that map to setters on TowerBuilder and ResourceManager.
    /// </summary>
    public struct MetaAction
    {
        /// <summary>
        /// Layer fill ratio at which agents start being promoted to the next layer.
        /// Maps to TowerBuilder.SetPromotionThreshold(). Default: 0.40.
        /// </summary>
        public float PromotionThreshold;

        /// <summary>
        /// Layer fill ratio at which ramps are auto-placed for the next layer.
        /// Maps to TowerBuilder.SetRampFillThreshold(). Default: 0.40.
        /// </summary>
        public float RampFillThreshold;

        /// <summary>
        /// Time in seconds before a depleted resource node respawns.
        /// Maps to ResourceManager.SetRespawnTime(). Default: 10.0.
        /// </summary>
        public float ResourceRespawnTime;
    }
}
