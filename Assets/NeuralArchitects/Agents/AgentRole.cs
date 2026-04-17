// AgentRole.cs - Phase 3: Agent Behavior
// Agent role definitions and state machine states

namespace NeuralArchitects
{
    /// <summary>
    /// Agent role determining behavior priorities.
    /// </summary>
    public enum AgentRole : byte
    {
        Builder  = 0,   // 60% — collects resources and builds
        Courier  = 1,   // 30% — collects and delivers to higher floors
        Explorer = 2    // 10% — explores high-cost areas to update ExperienceMap
    }

    /// <summary>
    /// Agent FSM states.
    /// </summary>
    public enum AgentState : byte
    {
        Idle               = 0,
        SeekingResource    = 1,
        CollectingResource = 2,
        CarryingToSite     = 3,
        PlacingBlock       = 4,
        Exploring          = 5,
        Returning          = 6,
        Stuck              = 7
    }
}
