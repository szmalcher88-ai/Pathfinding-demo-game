# Tower of Babel

Reverse colony builder / AI sabotage strategy. The player is the chaos force; an autonomous colony of AI agents builds a procedural tower on a self-modifying multi-layer grid. Unity 6 (6000.3.2f1), URP 17.0.3.

## Adaptive AI Architecture

The colony is not scripted. Six cooperating learning systems drive its behaviour; all randomness is seeded and reproducible from a single master seed.

### 1. MetaArchitect — strategy-level bandit

- **Algorithm:** LinUCB-style 3-armed contextual bandit over simulation configuration (`Conservative` / `Balanced` / `Aggressive`).
- **Decision interval:** 15 s.
- **Reward:** hybrid signal `0.6 * normalizedDelivery + 0.4 * towerProgress`, normalized to `[-1, 1]`.
- **Exploration:** the first 3 decisions are forced, one per arm, before UCB selection takes over.
- **Effect:** mutates agent role ratios, pathfinding budget, build aggressiveness. The colony's macro strategy changes live in response to player pressure.
- **Files:** `Meta/MetaArchitectController.cs`.

### 2. ColonyAdaptation — earthquake response (3 phases)

Counts earthquakes the player triggers and shifts behaviour accordingly.

| Phase | Trigger     | Effect                                                                    |
|-------|-------------|---------------------------------------------------------------------------|
| 0     | 0–2 quakes  | Baseline.                                                                 |
| 1     | 3–4 quakes  | 10 s emergency rebuild at 1.25× speed, debris-preference bias 0.3.        |
| 2     | 5+ quakes   | Permanent 1.1× speed; 10 s emergency bursts at 1.5×; debris bias 0.2.     |

Drives agent movement speed, build speed, and resource-bias (70 % of earthquake-destroyed blocks become debris the agents pick up instead of mining new resource nodes).

**Files:** `Game/AI/ColonyAdaptation.cs`.

### 3. MazePressureSystem — obstacle response

Scalar `[0,1]` metric aggregating three signals:

- Obstacle density (40 %)
- Proximity of obstacles to the tower (30 %)
- Agent congestion (30 %)

Alert threshold 0.65, hysteresis de-alert at 0.325. When Alert is held, the colony auto-constructs a 3-floor **DemolitionOutpost** (26 blocks, 3×3 footprint, 12–18 s build) via `OutpostPlacementSolver` — a spiral search 18–22 cells out from the tower with entrance facing the tower. The outpost is indestructible and permanent.

While Alert is active, `DemolitionUnitManager` spawns up to 3 demolition units every 5 s. Each unit runs a **7-state FSM** (`Inactive → Spawning → Seeking → Moving → Destroying → Idle → Despawning`), scores targets by distance-to-tower (60 %) + obstacle age (40 %), pathfinds to an adjacent walkable cell, destroys the obstacle in 3–6 s, then loops or returns home.

**Files:** `Game/Obstacles/MazePressureSystem.cs`, `DemolitionOutpost.cs`, `OutpostPlacementSolver.cs`, `DemolitionUnitManager.cs`, `DemolitionUnitController.cs`.

### 4. Agent FSM — individual behaviour

Each of 156 agents runs an 8-state FSM:

`Idle → SeekingResource → CollectingResource → CarryingToSite → PlacingBlock → Returning → Idle`

Plus `Exploring` (Explorer role only) and `Stuck` (timeout/retry). Three roles (Builder 60 %, Courier 30 %, Explorer 10 %) bias target selection. Tick is per-frame over the whole population, no per-agent GameObjects — all state lives in arrays.

**Files:** `Agents/AgentController.cs`, `Agents/AgentSpawner.cs`.

### 5. LinUCB pathfinder — per-request arm selection

- **Context:** 6-D vector — obstacle density, normalized distance, open-space ratio, vertical distance, experience-map cost, congestion index.
- **Arms:** 5 — three A\* variants + two BFS variants, each mapped to heuristic / tie-breaker / weight parameters via sigmoid.
- **Reward:** negative execution time fed through `RewardPipeline` with a meso-window.
- **Update:** Sherman-Morrison rank-1 update per request.

Every pathfinding request picks the arm with the highest UCB score given the current context; arm statistics drift as the grid state changes under obstacle placement and tower construction.

**Files:** `Meta/LinUCBController.cs`, `Meta/LinUCBArm.cs`, `Meta/ContextBuilder.cs`, `Pathfinding/AStarPathfinder.cs`, `Pathfinding/BFSPathfinder.cs`, `Pathfinding/Jobs/AStarJob.cs` (Burst).

### 6. ExperienceMap — learned cost field

Per-layer grid of floats storing accumulated node-expansion cost, path-failure count, and traffic density. Updated by the pathfinder and build events; **decayed + blurred each tick** (Gaussian-style 3×3 kernel) so learned "bad regions" fade and spread softly. Consumed by A\*'s heuristic: the search naturally avoids historically expensive areas.

**Files:** `Experience/ExperienceMap.cs`, `Experience/ExperienceMapConfig.cs`.

---

### How the layers interact

```
MetaArchitect (15 s)  ──── config ────▶  AgentSpawner / TowerBuilder
      ▲
      │ reward
      │
ColonyAdaptation  ──── speed / bias ──▶  AgentController FSM
      ▲                                       │
      │ earthquake count                      │ path request (context)
      │                                       ▼
ChaosManager  ◀── player input          LinUCBController ──▶ A* / BFS
      │                                       ▲                │
      │ obstacle placement                    │ reward (−time) │
      ▼                                       │                ▼
ObstacleManager  ──▶ MazePressureSystem  ──▶ DemolitionOutpost / Units
                                                               │
                                  ExperienceMap ◀── expansions / failures
```

## Player Abilities

| Ability               | Key  | Entropy Cost | Cooldown | Effect                                                                                                   |
|-----------------------|------|--------------|----------|----------------------------------------------------------------------------------------------------------|
| Single-click destroy  | LMB  | 20           | —        | Destroys one block. Layer 0 protected. 0 % debris.                                                       |
| Earthquake            | Q    | 50           | 18 s     | AoE destruction, 3 profiles (Central / Middle / Edge), 70 % of destroyed blocks become debris.           |
| Cluster obstacle      | Z    | 20           | 4 s      | 4–8 blocking cubes in radius 2 around click. Lifetime 45 s.                                              |
| Barrier obstacle      | X    | 35           | 4 s      | 5-cell linear wall perpendicular to tower axis, width 1. Lifetime 40 s.                                  |
| Terrain Distortion    | C    | 15           | 4 s      | Dynamic shifting maze, radius 3. Cells toggle Blocked/Walkable on random timers (up 0.8–1.2 s, down 0.5–1.5 s), 0.15 s rise/lower animation. Lifetime 30 s. |

Placement cooldown shared across obstacles: 4 s. Maximum 20 active obstacles. Entropy regen: `BaseRegen(2) + sqrt(RPM) * 0.5` — destroying productive agents refills the resource.

## Tech Constraints

Enforced across the codebase. Non-negotiable.

- **No LINQ** anywhere.
- **No `UnityEngine.Random`** — use the `DeterministicRNG` wrapper exclusively so every run is reproducible from a single seed.
- **No per-frame allocations** — `NativeArray<T>`, `NativeList<T>`, object pools, `stackalloc`. No `List<T>.Add()` in per-frame paths.
- **No `string.Format` / string concatenation** in hot paths.
- **Burst** — all jobs marked `[BurstCompile]`. A\* runs as an `IJob` on the worker threads.
- **URP** — shader properties are `_Smoothness`, `_Metallic`, `_EmissionColor`, `_BaseColor`.
- **Namespace:** everything under `NeuralArchitects`.
- **Grid:** 64 × 64 × 16 layers, layer 0 is the walkable ground, ramps connect adjacent layers.
- **Timing:** `System.Diagnostics.Stopwatch` only. No `Time.timeScale` manipulation.
- **`Camera.main`** cached in `Awake`, never called per frame.

## Project Structure

```
Assets/
  NeuralArchitects/
    Core/               SharedGrid, GridCell, GridCoord, GridConfig, DeterministicRNG
    Pathfinding/        A*, BFS, IPathfinder, PathfindingManager, Jobs/AStarJob.cs (Burst)
    Metrics/            PathfindingMetrics, MetricsCollector (RPM, stability, congestion)
    Meta/               LinUCBController, LinUCBArm, ContextBuilder, MetaArchitectController
    Experience/         ExperienceMap, ExperienceMapConfig
    Reward/             RewardPipeline
    Agents/             AgentController, AgentSpawner, AgentRole, AgentConfig
    Building/           TowerBuilder, BuildSite, ResourceNode, BuildingConfig
    Game/
      Match/            MatchManager (timer, win/loss)
      Chaos/            ChaosManager, EarthquakeAbility, EarthquakeEvent
      AI/               ColonyAdaptation
      UI/               GameHUD
      VFX/              GhostBlockPool, CameraShake, TowerWobble, EarthquakeParticles, ObstacleSpawnVFX
      Obstacles/        ObstacleManager, ObstacleData, ObstacleConfig,
                        MazePressureSystem, DemolitionOutpost, OutpostPlacementSolver,
                        DemolitionUnitManager, DemolitionUnitController, DemolitionDebris
      Visualization/    MetaArchitectVisualizer, StrategySphereController, EnergyStreamController
    Visualization/      GridToWorld, TowerRenderer, AgentRenderer, WorldBlockRenderer,
                        BlockPlacementVFX, GridRenderer, CameraController, UIOverlay
    Simulation/         SimulationManager (orchestrator), SimulationConfig
    Editor/             SceneSetup
    Config/             *.asset ScriptableObjects
    Materials/          BlockMaterial, AgentMaterial, RampMaterial
    Tests/              GridTests, LinUCBTests, ExperienceMapTests, AgentTests, BuildingTests
Scenes/
  TowerOfBabel.unity
```

## Running the Project

1. Install **Unity 6000.3.2f1** with URP.
2. Open the project. Unity will resolve packages: `com.unity.collections`, `com.unity.burst`, `com.unity.jobs`, `com.unity.mathematics`, `com.unity.render-pipelines.universal` (17.0.3).
3. In the Editor menu: **Tools → Neural Architects → Setup Tower of Babel Scene**. This creates/wires all required GameObjects and ScriptableObject references in `Scenes/TowerOfBabel.unity`.
4. Optional: **Tools → Neural Architects → Validate Scene References** to confirm every Inspector reference is bound.
5. Press **Play**.

### Performance baseline

156 agents, path budget 15, max expansion nodes 3000: 55–62 FPS stable; 99.4 % path success on stress test; avg 0.11 ms / path (max 5.5 ms); avg 165.7 nodes / path; ~674 B GC alloc delta per frame.

### Tests

`Assets/NeuralArchitects/Tests/*.cs` are MonoBehaviour-based (not NUnit). Enable `RunTests` on the Tests GameObject in the scene and enter Play mode; results log to the console as `PASS` / `FAIL`.
