# CLAUDE.md — Tower of Babel: The Game

## Project Overview

**Tower of Babel** is a game built on top of a proven adaptive multi-agent pathfinding system (LinUCB contextual bandits). Agents build a procedural tower by collecting resources and delivering them upward through a self-modifying multi-layer grid. Every placed block changes the navigation graph in real time.

This project was forked from the "Neural Architects: Tower of Babel" technical demo. The core systems (grid, pathfinding, LinUCB, agents, building, visualization) are fully functional and tested. Development now focuses on turning this into a playable game.

### What's Already Built

| System | Status | Key Files |
|--------|--------|-----------|
| Multi-layer grid (64x64x16) | Working | `Core/SharedGrid.cs`, `GridCell.cs`, `GridConfig.cs` |
| A* + BFS pathfinding | Working | `Pathfinding/AStarPathfinder.cs`, `BFSPathfinder.cs`, `PathfindingManager.cs` |
| Burst-compiled A* job | Working | `Pathfinding/Jobs/AStarJob.cs` |
| LinUCB contextual bandit (6D, 5 arms) | Working | `Meta/LinUCBController.cs`, `LinUCBArm.cs` |
| Experience map (multi-layer, decay+blur) | Working | `Experience/ExperienceMap.cs` |
| MetaArchitect (3-armed bandit over config) | Working | `Meta/MetaArchitectController.cs` |
| Agent FSM (8 states, 3 roles) | Working | `Agents/AgentController.cs`, `AgentSpawner.cs` |
| Tower building (pyramid, structural support) | Working | `Building/TowerBuilder.cs`, `BuildSite.cs` |
| Resource system (spawn, deplete, respawn) | Working | `Building/ResourceNode.cs` (ResourceManager) |
| GPU instanced rendering (blocks + agents) | Working | `Visualization/TowerRenderer.cs`, `AgentRenderer.cs` |
| Block placement particles | Working | `Visualization/BlockPlacementVFX.cs` |
| Material polish (metallic, emission) | Working | `Materials/BlockMaterial.mat`, `AgentMaterial.mat`, `RampMaterial.mat` |
| Simulation orchestrator | Working | `Simulation/SimulationManager.cs` |
| Scene auto-setup | Working | `Editor/SceneSetup.cs` |
| Match system (timer, win/loss) | Working | `Game/Match/MatchManager.cs` |
| Chaos system (destroy, entropy) | Working | `Game/Chaos/ChaosManager.cs` |
| Earthquake (3 profiles, AoE) | Working | `Game/Chaos/EarthquakeAbility.cs`, `EarthquakeEvent.cs` |
| Colony Adaptation (3 phases) | Working | `Game/AI/ColonyAdaptation.cs` |
| Game HUD | Working | `Game/UI/GameHUD.cs` |
| Ghost block pool | Working | `Game/VFX/GhostBlockPool.cs` |
| Camera shake | Working | `Game/VFX/CameraShake.cs` |
| Tower wobble | Working | `Game/VFX/TowerWobble.cs` |
| Earthquake particles | Working | `Game/VFX/EarthquakeParticles.cs` |
| World block renderer | Working | `Visualization/WorldBlockRenderer.cs` |
| MetaArchitect visualizer | Working | `Game/Visualization/MetaArchitectVisualizer.cs`, `StrategySphereController.cs`, `EnergyStreamController.cs` |
| Obstacle system (3 types) | Working | `Game/Obstacles/ObstacleManager.cs`, `ObstacleData.cs`, `ObstacleConfig.cs` |
| Maze Pressure system | Working | `Game/Obstacles/MazePressureSystem.cs` |
| Demolition Outpost | Working | `Game/Obstacles/DemolitionOutpost.cs`, `OutpostPlacementSolver.cs` |
| Demolition Units | Working | `Game/Obstacles/DemolitionUnitManager.cs`, `DemolitionUnitController.cs` |
| Demolition Debris | Working | `Game/Obstacles/DemolitionDebris.cs` |
| Obstacle Spawn VFX | Working | `Game/VFX/ObstacleSpawnVFX.cs` |

## Tech Stack

- **Engine:** Unity 6 (6000.3.2f1)
- **Language:** C# (.NET)
- **Required packages:** `com.unity.collections`, `com.unity.burst`, `com.unity.jobs`, `com.unity.mathematics`, `com.unity.render-pipelines.universal` (17.0.3)
- **Render pipeline:** URP (Universal Render Pipeline) — code uses `_Smoothness`, `_Metallic`, `_EmissionColor`, `_BaseColor`
- **Framework:** `Assets/Scripts/` contains 25 framework source files from "My project v3"

## Project Structure

```
Assets/
  NeuralArchitects/
    Core/
      SharedGrid.cs              — Multi-layer 2D grid, NativeArray storage, ramp connectivity
      GridCell.cs / GridCoord     — Cell state flags, coordinate struct with layer
      GridConfig.cs               — ScriptableObject: grid dimensions, seeds, budgets
      DeterministicRNG.cs         — Seeded Unity.Mathematics.Random
    Pathfinding/
      AStarPathfinder.cs          — A* with layer-aware heuristic
      BFSPathfinder.cs            — BFS fallback
      IPathfinder.cs              — Strategy pattern interface
      PathRequest.cs / PathResult.cs
      PathfindingManager.cs       — Request queue, job scheduling, stale purging
      Jobs/
        AStarJob.cs               — Burst-compiled A* IJob
    Metrics/
      PathfindingMetrics.cs       — Per-frame metrics struct
      MetricsCollector.cs         — Ring buffer (300 frames), congestion, averages
    Interfaces/
      IMetaController.cs          — LinUCB integration interface
      IExperienceMap.cs           — Experience map interface
    Meta/
      LinUCBArm.cs                — Per-arm state, Sherman-Morrison updates
      LinUCBConfig.cs             — ScriptableObject: bandit hyperparameters
      LinUCBController.cs         — K=5 arms, 6D context, sigmoid parameter mapping
      ContextBuilder.cs           — 6D context vector builder
      MetaArchitectController.cs  — 3-armed meta-bandit over simulation config
    Experience/
      ExperienceMap.cs            — Multi-layer cost learning, decay, blur
      ExperienceMapConfig.cs      — ScriptableObject: decay/blur params
    Reward/
      RewardPipeline.cs           — Micro/meso/macro reward tiers
    Debug/
      ExperienceMapGizmos.cs      — Heatmap overlay
      LinUCBDebugUI.cs            — OnGUI arm stats
    Agents/
      AgentRole.cs                — Builder/Courier/Explorer roles, 8 agent states
      AgentConfig.cs              — ScriptableObject: movement, roles, pathfinding
      AgentController.cs          — FSM with path following, resource collection, building
      AgentSpawner.cs             — Staggered spawn, role assignment, per-frame tick
    Building/
      TowerBuilder.cs             — Pyramid shape, structural support, ramp placement
      BuildSite.cs                — Build target struct with claiming
      ResourceNode.cs             — ResourceNode + ResourceManager
      BuildingConfig.cs           — ScriptableObject: tower shape, resources
    Game/
      Match/
        MatchManager.cs           — Timer, win/loss conditions, match lifecycle
      Chaos/
        ChaosManager.cs           — Player input, entropy, single-click destroy
        EarthquakeAbility.cs      — AoE earthquake with 3 profiles, cooldown, entropy cost
        EarthquakeEvent.cs        — Cinematic earthquake timeline (shake, wobble, destruction)
      AI/
        ColonyAdaptation.cs       — Earthquake-driven 3-phase adaptation system
      UI/
        GameHUD.cs                — Right-side HUD: timer, floors, entropy, adaptation phase
      VFX/
        GhostBlockPool.cs         — Pooled falling block VFX for earthquake
        CameraShake.cs            — Perlin noise camera shake (ExecutionOrder 100)
        TowerWobble.cs            — Tower mesh wobble during earthquake targeting
        EarthquakeParticles.cs    — Dust ring + debris fragment particles
      Obstacles/
        ObstacleManager.cs          — Pool 20, placement, lifetime, grid ops
        ObstacleData.cs             — Struct + ObstacleType enum
        ObstacleConfig.cs           — ScriptableObject: costs, lifetimes, sizes
        MazePressureSystem.cs       — Pressure metric 0-1, alert at 0.65
        DemolitionOutpost.cs        — 3-floor auto-construction, 26 blocks
        OutpostPlacementSolver.cs   — Spiral search 18-22 cells from tower
        DemolitionUnitManager.cs    — Pool 3 units, spawn/target logic
        DemolitionUnitController.cs — 7-state FSM, pathfinding, obstacle destruction
        DemolitionDebris.cs         — Visual fragments on obstacle destruction
      Visualization/
        MetaArchitectVisualizer.cs — AI brain controller, data polling, positioning
        StrategySphereController.cs — Per-sphere orbit, size, glow behavior
        EnergyStreamController.cs — Particle stream intensity control
    Visualization/
      GridToWorld.cs              — Static GridCoord<>Vector3 conversion
      TowerRenderer.cs            — GPU instanced block rendering, per-layer colors
      AgentRenderer.cs            — GPU instanced agent rendering, emission on carrying
      WorldBlockRenderer.cs       — GPU instanced carried/debris block rendering
      BlockPlacementVFX.cs        — Pre-allocated ParticleSystem pool (16 instances)
      GridRenderer.cs             — Editor gizmo overlay
      CameraController.cs         — Orbital/TopDown/Follow modes
      UIOverlay.cs                — OnGUI HUD
      VisualizationConfig.cs      — ScriptableObject: sizing, colors, materials
    Simulation/
      SimulationManager.cs        — MonoBehaviour orchestrator
      SimulationConfig.cs         — Master ScriptableObject
    Editor/
      SceneSetup.cs               — Menu: Tools > Neural Architects > Setup Tower of Babel Scene
    Config/
      GridConfig.asset, LinUCBConfig.asset, ExperienceMapConfig.asset, MetaArchitectConfig.asset
    Materials/
      BlockMaterial.mat, AgentMaterial.mat, RampMaterial.mat
    Tests/
      GridTests.cs, StressTestRunner.cs, LinUCBTests.cs, ExperienceMapTests.cs,
      AgentTests.cs, BuildingTests.cs
  Scenes/
    TowerOfBabel.unity
  Scripts/                        — Framework (My project v3, 25 files)
```

## Key Architecture

### Simulation Flow (SimulationManager.Update)

1. `ColonyAdaptation.Tick(dt)`
2. `ChaosManager.Tick(dt)` — input, entropy regen, earthquake event, obstacle placement
3. `ChaosManager.FlushPendingActions()` — grid modifications
4. `ObstacleManager.Tick(currentTime, grid, experienceMap)` — obstacle lifetime, pending placement sync
5. `MazePressureSystem.Tick(dt, ...)` — pressure calculation, outpost trigger
6. `DemolitionOutpost.Tick(currentTime, grid)` — construction progress
7. `DemolitionUnitManager.Tick(...)` — unit spawning, movement, destruction
8. **[Gate: `MatchManager.IsMatchRunning()`]**
9. `AgentSpawner.Tick(dt)` — all agents FSM update
10. `TowerBuilder.FlushGridChanges()` — batch grid modifications
11. `ResourceManager.Tick(dt)` — respawn depleted nodes, TickDebris
12. `PathfindingManager.ProcessRequests(15)` — A* with BFS fallback, budget-limited
13. `MetricsCollector.CalculateGameMetrics()`
14. `MetricsCollector.EndFrame()`
15. `ExperienceMap.Tick()` — decay + blur
16. `RewardPipeline.Tick()` — meso window learning signal
17. `MetaArchitect.Tick(dt)` — meta-level bandit decisions
18. LateUpdate: `TowerRenderer.Render()`, `AgentRenderer.Render()`, `WorldBlockRenderer.Render()`
19. `CameraShake` at ExecutionOrder 100

### Agent FSM States
`Idle -> SeekingResource -> CollectingResource -> CarryingToSite -> PlacingBlock -> Returning -> Idle`
Plus: `Exploring` (Explorer role), `Stuck` (timeout/retry)

### Grid System
- `GridCoord(x, y, layer)` — 3D coordinate on stacked 2D layers
- `CellState` flags: Walkable, Blocked, Ramp, Built, Resource, Occupied
- `SharedGrid.OnGridChanged` event fires on state changes
- Ramps connect adjacent layers (auto-placed by TowerBuilder)

### LinUCB Bandit
- 6D context: obstacleDensity, normalizedDistance, openSpaceRatio, verticalDistance, experienceCost, congestionIndex
- 5 arms: 3 A* variants + 2 BFS variants, sigmoid parameter mapping
- Reward: negative execution time fed via RewardPipeline (meso window)

### Rendering
- `Graphics.DrawMeshInstanced` with `MaterialPropertyBlock` per batch (max 1023/batch)
- `TowerRenderer.LayerColors[]` — 8-color static array for per-layer block tinting
- Agents: role-based colors, carrying agents get orange emission glow
- `BlockPlacementVFX`: 16-pool ParticleSystem, round-robin, layer-colored puffs
- `WorldBlockRenderer`: carried blocks (above agent head) + debris blocks (scattered near tower)

## Game Systems

### Match
- 600s (10 min) matches, colony wins at target floors, player wins at timer 0

### Chaos (Player Abilities)
- Single-click: destroy 1 block, costs 20 entropy, layer 0 protected
- Earthquake: AoE destruction, 50 entropy, 18s cooldown, 3 profiles (Central/Middle/Edge)
- Dynamic entropy regen: BaseRegen(2) + sqrt(RPM) * 0.5

### Debris Economy
- 70% of earthquake-destroyed blocks become debris (earthquake only, not single-click)
- Debris spawns 2-4 cells outside tower, 10s lifetime, pooled (16)
- Agents prefer debris via 0.4x distance bias (modified by ColonyAdaptation)

### Colony Adaptation
- Tracks earthquake count, 3 phases:
  - Phase 0 (0-2 quakes): normal behavior
  - Phase 1 (3-4): emergency rebuild 1.25x speed 10s, debris bias 0.3
  - Phase 2 (5+): permanent 1.1x + emergency 1.5x 10s, debris bias 0.2

### MetaArchitect
- 3 arms: Conservative/Balanced/Aggressive
- Hybrid reward: 0.6 * normalizedDelivery + 0.4 * towerProgress
- Forced initial exploration (first 3 decisions try each arm)
- Reward normalized to [-1, 1]

### Metrics
- RPM: rolling 15s window from 256-entry circular buffer
- StabilityIndex: productive agents / total agents

### Obstacle System
- 3 types: Cluster (Z, 20E, 4-8 blocks radius 2), Barrier (X, 35E, 5-cell wall), Terrain Distortion (C, 15E, radius 3 dynamic maze)
- Temporary: 30-60s lifetime, blink last 5s, configurable via ObstacleConfig
- Grid: Cluster/Barrier set Blocked flag permanently; Terrain Distortion toggles cells Blocked/Walkable dynamically
- Terrain Distortion: ~50% of cells raised (Blocked) at any time, cells toggle on random timers (up 0.8-1.2s, down 0.5-1.5s)
- Terrain blocks rise/retract with 0.15s animation; per-obstacle child RNG for deterministic toggling
- Overlapping Terrain Distortions: on expiry, only lower cells not raised by another active distortion
- Cannot place inside tower footprint or within 2 cells of outpost
- Placement cooldown: 4s, max 20 active obstacles
- Spawn VFX: Cluster=falling blocks, Barrier=rising blocks, Terrain=rising purple blocks (per-cell grid sync)

### Maze Pressure + Demolition System
- MazePressureSystem: metric 0-1 from obstacle density (40%), tower proximity (30%), agent congestion (30%)
- Alert threshold: 0.65 (hysteresis de-alert at 0.325)
- DemolitionOutpost: 3-floor structure (26 blocks), 3x3 footprint, auto-construction 12-18s
- Placement: spiral search 18-22 cells from tower center, entrance faces tower
- Indestructible, permanent once built, 2-cell obstacle buffer zone
- DemolitionUnitManager: pool 3 units, spawn every 5s when outpost Active + pressure Alert
- DemolitionUnitController: 7-state FSM (Inactive→Spawning→Seeking→Moving→Destroying→Idle→Despawning)
- Target scoring: distance to tower (60%) + obstacle age (40%), pathfinds to adjacent walkable cell
- MoveSpeed 7, destroy time 3-6s, lifetime 30s, returns to outpost when no targets
- Pathfinding via PathfindingManager (agent IDs 1000-1002)
- DemolitionDebris: visual fragments with burst velocity on destruction

## Coding Conventions

- **Namespace:** `NeuralArchitects` for all code
- `PascalCase` public, `camelCase` private
- XML `<summary>` on public methods
- Section markers: `// ===== SECTION =====`
- `[Header]` and `[Tooltip]` on Inspector fields

### Hard Constraints (Non-Negotiable)
- **No LINQ** in any file
- **No `UnityEngine.Random`** — use `DeterministicRNG` exclusively
- **No `List<T>.Add()`** in methods called more than once per frame
- **No `string.Format` or concatenation** in hot paths
- **No per-frame allocations** — use NativeContainers, ObjectPool, stackalloc
- **Mark Jobs with `[BurstCompile]`**
- **Use `System.Diagnostics.Stopwatch`** for timing
- **All randomization** reproducible from single seed
- **No `Time.timeScale` manipulation** — simulation always runs at full speed
- **Cache `Camera.main`** in Awake — never call per-frame

## Scene Setup

### Automatic
1. **Tools > Neural Architects > Setup Tower of Babel Scene**
2. Press Play

### Validate
**Tools > Neural Architects > Validate Scene References** — checks all Inspector references.

### ScriptableObject Assets

| Asset | Location | Key Settings |
|---|---|---|
| SimulationConfig | `SimulationConfig.asset` | References all sub-configs, AgentCount=156 |
| GridConfig | `Config/GridConfig.asset` | 64x64x16, Seed=42, ObstacleDensity=0.25, PathBudget=15, MaxNodes=3000 |
| AgentConfig | `AgentConfig.asset` | MoveSpeed=5, Builder=60%/Courier=30%/Explorer=10% |
| BuildingConfig | `BuildingConfig.asset` | TowerBaseWidth=5, MaxLayers=15 |
| VisualizationConfig | `VisualizationConfig.asset` | CellSize=1.0, LayerHeight=3.0 |
| MetaArchitectConfig | `Config/MetaArchitectConfig.asset` | Enabled=true, DecisionInterval=15 |
| ObstacleConfig | `Config/ObstacleConfig.asset` | ClusterCost=20, BarrierCost=35, TerrainCost=15, MaxObstacles=20, TerrainRaised=0.8-1.2s, TerrainLowered=0.5-1.5s |

## Testing

- `GridTests.cs`, `LinUCBTests.cs`, `ExperienceMapTests.cs`, `AgentTests.cs`, `BuildingTests.cs`
- MonoBehaviour-based tests (not NUnit), log PASS/FAIL to console
- Toggle `RunTests` in Inspector on the Tests GameObject

## Debugging

When debugging, ALWAYS add debug logs FIRST to gather data before proposing fixes. Never guess at root causes — diagnose systematically.

## Performance Baselines

- 156 agents, PathBudget=15, MaxNodes=3000
- FPS: 55-62 stable (after pathfinding budget fix)
- Path success rate: 99.4% (stress test)
- Avg time/path: 0.11ms, Max: 5.5ms
- Avg nodes/path: 165.7
- GC alloc delta: 674 bytes

## Game Development Status

All core systems complete:
- Player abilities: single-click destroy + earthquake AoE + 3 obstacle types (Cluster/Barrier/Terrain Distortion)
- Colony AI: LinUCB (pathfinding) + MetaArchitect (config) + ExperienceMap (costs) + ColonyAdaptation (earthquake response) + MazePressure + DemolitionOutpost + DemolitionUnits (obstacle response)
- Economy: entropy + debris loop + dynamic regen
- Metrics: RPM + Stability + MazePressure + HUD
- Visual: block world consistency, cinematic earthquake event, obstacle spawn VFX, MetaArchitect reactor visualization
- Performance: 40-105 FPS depending on scene complexity

Complete gameplay loop:
- Player places obstacles → Maze Pressure rises → Colony builds Outpost → Demolition Units clear obstacles
- Player uses earthquake → Colony adapts (faster rebuild via ColonyAdaptation)
- Colony builds tower → Player sabotages → Colony learns → Strategic escalation

Post-Implementation Protocol: Every sprint delivery MUST include "UNITY EDITOR STEPS" with Scene Setup instructions, Inspector Wiring, Play Mode Validation checklist, Known Limitations.
