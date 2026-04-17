// AgentSpawner.cs - Phase 3: Agent Behavior
// Staggered spawn, role assignment, and per-frame agent ticking.
// Pre-allocates agent array. No per-frame allocations.

namespace NeuralArchitects
{
    /// <summary>
    /// Manages agent lifecycle: staggered spawning, role assignment, and per-frame ticking.
    /// Pre-allocates agent pool. No per-frame allocations.
    /// </summary>
    public class AgentSpawner
    {
        // ===== AGENTS =====

        private readonly AgentController[] _agents;
        private int _spawnedCount;
        private int _targetCount;
        private int _spawnStaggerFrames;
        private int _framesElapsed;

        // ===== REFERENCES =====

        private readonly AgentConfig _agentConfig;
        private readonly SharedGrid _grid;
        private readonly PathfindingManager _pathManager;
        private readonly TowerBuilder _towerBuilder;
        private readonly ResourceManager _resourceManager;
        private readonly IExperienceMap _experienceMap;
        private readonly ColonyAdaptation _colonyAdaptation;

        // ===== STATS =====

        /// <summary>
        /// Number of currently active agents.
        /// </summary>
        public int ActiveAgentCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _spawnedCount; i++)
                {
                    if (_agents[i].IsActive) count++;
                }
                return count;
            }
        }

        /// <summary>
        /// Total spawned agents.
        /// </summary>
        public int SpawnedCount { get { return _spawnedCount; } }

        /// <summary>
        /// Target agent count.
        /// </summary>
        public int TargetCount { get { return _targetCount; } }

        /// <summary>
        /// Whether all agents have been spawned.
        /// </summary>
        public bool IsFullySpawned { get { return _spawnedCount >= _targetCount; } }

        // ===== ROLE STATS =====

        /// <summary>
        /// Count agents by state.
        /// </summary>
        public void GetStateCounts(out int idle, out int seeking, out int collecting,
            out int carrying, out int placing, out int exploring, out int returning, out int stuck)
        {
            idle = 0; seeking = 0; collecting = 0; carrying = 0;
            placing = 0; exploring = 0; returning = 0; stuck = 0;

            for (int i = 0; i < _spawnedCount; i++)
            {
                if (!_agents[i].IsActive) continue;
                switch (_agents[i].State)
                {
                    case AgentState.Idle: idle++; break;
                    case AgentState.SeekingResource: seeking++; break;
                    case AgentState.CollectingResource: collecting++; break;
                    case AgentState.CarryingToSite: carrying++; break;
                    case AgentState.PlacingBlock: placing++; break;
                    case AgentState.Exploring: exploring++; break;
                    case AgentState.Returning: returning++; break;
                    case AgentState.Stuck: stuck++; break;
                }
            }
        }

        // ===== CONSTRUCTOR =====

        /// <summary>
        /// Create an agent spawner.
        /// </summary>
        public AgentSpawner(int targetCount, int spawnStaggerFrames, AgentConfig agentConfig,
            SharedGrid grid, PathfindingManager pathManager, TowerBuilder towerBuilder,
            ResourceManager resourceManager, IExperienceMap experienceMap,
            ColonyAdaptation colonyAdaptation)
        {
            _targetCount = targetCount;
            _spawnStaggerFrames = spawnStaggerFrames > 0 ? spawnStaggerFrames : 1;
            _agentConfig = agentConfig;
            _grid = grid;
            _pathManager = pathManager;
            _towerBuilder = towerBuilder;
            _resourceManager = resourceManager;
            _experienceMap = experienceMap;
            _colonyAdaptation = colonyAdaptation;

            _agents = new AgentController[targetCount];
            _spawnedCount = 0;
            _framesElapsed = 0;
        }

        // ===== TICK =====

        /// <summary>
        /// Update all agents and spawn new ones if needed.
        /// Call once per frame.
        /// </summary>
        public void Tick(float deltaTime)
        {
            _framesElapsed++;

            // Staggered spawning
            if (_spawnedCount < _targetCount)
            {
                int agentsPerFrame = (_targetCount + _spawnStaggerFrames - 1) / _spawnStaggerFrames;
                if (agentsPerFrame < 1) agentsPerFrame = 1;

                for (int i = 0; i < agentsPerFrame && _spawnedCount < _targetCount; i++)
                {
                    SpawnAgent();
                }
            }

            // Tick all active agents
            for (int i = 0; i < _spawnedCount; i++)
            {
                if (_agents[i].IsActive)
                {
                    _agents[i].Tick(deltaTime);
                }
            }
        }

        // ===== SPAWN =====

        private void SpawnAgent()
        {
            int id = _spawnedCount;
            AgentRole role = AssignRole(id);
            GridCoord startPos = FindSpawnPosition();

            _agents[_spawnedCount] = new AgentController(
                id, role, startPos,
                _agentConfig, _grid, _pathManager,
                _towerBuilder, _resourceManager, _experienceMap,
                _colonyAdaptation
            );

            _spawnedCount++;
        }

        private AgentRole AssignRole(int agentIndex)
        {
            float roll = DeterministicRNG.NextFloat01();
            if (roll < _agentConfig.BuilderRatio)
                return AgentRole.Builder;
            if (roll < _agentConfig.BuilderRatio + _agentConfig.CourierRatio)
                return AgentRole.Courier;
            return AgentRole.Explorer;
        }

        private GridCoord FindSpawnPosition()
        {
            // Try to spawn near the edges of the grid on layer 0
            for (int attempt = 0; attempt < 100; attempt++)
            {
                int x = DeterministicRNG.NextInt(1, _grid.Width - 1);
                int y = DeterministicRNG.NextInt(1, _grid.Height - 1);
                GridCoord pos = new GridCoord(x, y, 0);

                if (_grid.IsWalkable(pos))
                {
                    CellState state = _grid.GetCell(pos);
                    if ((state & CellState.Occupied) == 0)
                    {
                        return pos;
                    }
                }
            }

            // Fallback: just use grid center area
            return new GridCoord(_grid.Width / 2, _grid.Height / 2, 0);
        }

        // ===== ACCESS =====

        /// <summary>
        /// Get an agent by index.
        /// </summary>
        public AgentController GetAgent(int index)
        {
            return _agents[index];
        }

        // ===== LIFECYCLE =====

        /// <summary>
        /// Deactivate all agents and clean up.
        /// </summary>
        public void Dispose()
        {
            for (int i = 0; i < _spawnedCount; i++)
            {
                _agents[i].Deactivate();
            }
        }
    }
}
