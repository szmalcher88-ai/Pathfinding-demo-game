// WorldBlockRenderer.cs - Visual Polish: Block World Consistency
// GPU-instanced rendering for debris blocks and resource node block stacks.
// Everything in the economy visually derives from the same cube mesh.
// Phase 1A: Debris as tilted/scattered cubes
// Phase 1B: Resource nodes as vertical block stacks
// Phase 1C: Carry blocks above agent heads
// Phase 2A: Debris aging feedback (darken + blink)

using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Renders debris, resource stacks, carry blocks, and obstacles as GPU-instanced cubes.
    /// Unifies visual language: everything is blocks.
    /// </summary>
    public class WorldBlockRenderer
    {
        // ===== CONFIGURATION =====

        private readonly VisualizationConfig _vizConfig;
        private readonly ResourceManager _resourceManager;
        private readonly AgentSpawner _agentSpawner;
        private ObstacleManager _obstacleManager;

        // ===== DEBRIS RENDERING (Phase 1A + 2A) =====

        // Pre-allocated: max 16 debris nodes
        private const int MAX_DEBRIS = 16;
        private Matrix4x4[] _debrisMatrices;
        private Color[] _debrisColors;
        private int _debrisCount;

        // Per-debris random rotation/scatter (computed once per debris activation, seeded by index)
        private Quaternion[] _debrisRotations;
        private Vector3[] _debrisScatters;
        private bool[] _debrisRandomsComputed;

        // ===== RESOURCE STACK RENDERING (Phase 1B) =====

        // Max stacks: ResourceNodeCount * ResourcesPerNode cubes
        // Pre-allocate for worst case: 20 nodes * 10 per node = 200 cubes
        private const int MAX_RESOURCE_CUBES = 200;
        private Matrix4x4[] _resourceMatrices;
        private int _resourceCount;

        // ===== CARRY BLOCK RENDERING (Phase 1C) =====

        // One block per carrying agent, max = agent count
        private Matrix4x4[] _carryMatrices;
        private int _carryCount;

        // ===== OBSTACLE RENDERING =====

        // Max obstacle cells: MaxActiveObstacles(20) * MAX_CELLS_PER_OBSTACLE(49) = 980
        private const int MAX_OBSTACLE_CELLS = 980;
        private Matrix4x4[] _obstacleMatrices;
        private Color[] _obstacleColors;
        private int _obstacleCount;

        // ===== OUTPOST RENDERING (System 2A) =====

        private DemolitionOutpost _outpost;
        private const int MAX_OUTPOST_BLOCKS = 26;
        private Matrix4x4[] _outpostMatrices;
        private Color[] _outpostColors;
        private int _outpostCount;

        // ===== DEMOLITION UNITS (System 2B) =====

        private DemolitionUnitManager _demolitionManager;
        private DemolitionDebris _demolitionDebris;
        private const int MAX_DEMO_UNITS = 3;
        private Matrix4x4[] _demoUnitMatrices;
        private int _demoUnitCount;

        private static readonly Color DEMO_UNIT_COLOR = new Color(0.1f, 0.1f, 0.12f);
        private static readonly Color DEMO_UNIT_DESTROY_COLOR = new Color(0.15f, 0.05f, 0.05f);
        private static readonly Color DEMO_UNIT_EMISSION = new Color(0.3f, 0.05f, 0.05f);

        // ===== SPAWN VFX (System 2C) =====

        private ObstacleSpawnVFX _spawnVFX;
        private const int MAX_FALLING_RENDER = 30;
        private const int MAX_RISING_RENDER = 50;
        private Matrix4x4[] _fallingMatrices;
        private Color[] _fallingColors;
        private int _fallingCount;
        private Matrix4x4[] _risingMatrices;
        private Color[] _risingColors;
        private int _risingCount;

        // ===== RENDERING =====

        private MaterialPropertyBlock _propertyBlock;
        private const int BATCH_SIZE = 1023;

        // Colors
        private static readonly Color DEBRIS_COLOR = new Color(0.85f, 0.55f, 0.25f);
        private static readonly Color DEBRIS_DARK_COLOR = new Color(0.51f, 0.33f, 0.15f);
        private static readonly Color RESOURCE_COLOR = new Color(0.95f, 0.85f, 0.3f);
        private static readonly Color CARRY_COLOR = new Color(0.95f, 0.85f, 0.3f);

        // ===== CONSTRUCTOR =====

        /// <summary>
        /// Create a world block renderer.
        /// </summary>
        public WorldBlockRenderer(VisualizationConfig vizConfig, ResourceManager resourceManager,
            AgentSpawner agentSpawner)
        {
            _vizConfig = vizConfig;
            _resourceManager = resourceManager;
            _agentSpawner = agentSpawner;

            // Debris
            _debrisMatrices = new Matrix4x4[MAX_DEBRIS];
            _debrisColors = new Color[MAX_DEBRIS];
            _debrisRotations = new Quaternion[MAX_DEBRIS];
            _debrisScatters = new Vector3[MAX_DEBRIS];
            _debrisRandomsComputed = new bool[MAX_DEBRIS];

            // Resource stacks
            _resourceMatrices = new Matrix4x4[MAX_RESOURCE_CUBES];

            // Carry blocks
            int maxAgents = agentSpawner.TargetCount;
            _carryMatrices = new Matrix4x4[maxAgents];

            // Obstacles
            _obstacleMatrices = new Matrix4x4[MAX_OBSTACLE_CELLS];
            _obstacleColors = new Color[MAX_OBSTACLE_CELLS];

            // Outpost (System 2A)
            _outpostMatrices = new Matrix4x4[MAX_OUTPOST_BLOCKS];
            _outpostColors = new Color[MAX_OUTPOST_BLOCKS];

            // Demolition units (System 2B)
            _demoUnitMatrices = new Matrix4x4[MAX_DEMO_UNITS];

            // Spawn VFX (System 2C)
            _fallingMatrices = new Matrix4x4[MAX_FALLING_RENDER];
            _fallingColors = new Color[MAX_FALLING_RENDER];
            _risingMatrices = new Matrix4x4[MAX_RISING_RENDER];
            _risingColors = new Color[MAX_RISING_RENDER];

            _propertyBlock = new MaterialPropertyBlock();
        }

        /// <summary>
        /// Set the obstacle manager reference. Called by SimulationManager after creation.
        /// </summary>
        public void SetObstacleManager(ObstacleManager obstacleManager)
        {
            _obstacleManager = obstacleManager;
        }

        /// <summary>
        /// Set the outpost reference. Called by SimulationManager after creation.
        /// </summary>
        public void SetOutpost(DemolitionOutpost outpost)
        {
            _outpost = outpost;
        }

        /// <summary>Set demolition unit manager for rendering units.</summary>
        public void SetDemolitionManager(DemolitionUnitManager manager)
        {
            _demolitionManager = manager;
        }

        /// <summary>Set demolition debris for rendering debris fragments.</summary>
        public void SetDemolitionDebris(DemolitionDebris debris)
        {
            _demolitionDebris = debris;
        }

        /// <summary>Set spawn VFX for rendering falling/rising blocks.</summary>
        public void SetSpawnVFX(ObstacleSpawnVFX spawnVFX)
        {
            _spawnVFX = spawnVFX;
        }

        // ===== UPDATE =====

        /// <summary>
        /// Rebuild all world block matrices. Call once per frame before Render.
        /// </summary>
        public void UpdatePositions()
        {
            UpdateDebris();
            UpdateResourceStacks();
            UpdateCarryBlocks();
            UpdateObstacles();
            UpdateOutposts();
            UpdateDemolitionUnits();
            UpdateDemolitionDebris();
            UpdateSpawnVFX();
        }

        // ===== DEBRIS UPDATE (Phase 1A + 2A) =====

        private void UpdateDebris()
        {
            _debrisCount = 0;
            int poolSize = _resourceManager.DebrisPoolSize;
            Vector3 blockScale = _vizConfig.BlockScale;
            float time = Time.time;

            for (int i = 0; i < poolSize && _debrisCount < MAX_DEBRIS; i++)
            {
                ResourceNode debris = _resourceManager.GetDebrisNode(i);
                if (!debris.IsActive) continue;

                // Compute deterministic random rotation/scatter once per debris slot
                if (!_debrisRandomsComputed[i])
                {
                    ComputeDebrisRandoms(i);
                }

                // Phase 2A: Debris aging — blink in final 20%
                float lifeRatio = debris.DebrisElapsed / debris.DebrisLifetime;
                if (lifeRatio > 0.8f)
                {
                    // Blink at ~6Hz: sin(time * 12 * PI) > 0 → visible, else hidden
                    float blink = Mathf.Sin(time * 12f * Mathf.PI);
                    if (blink < 0f) continue; // Hidden during blink-off
                }

                Vector3 worldPos = GridToWorld.ToWorld(debris.Position);
                worldPos += _debrisScatters[i];

                // Slight vertical offset to sit on ground
                worldPos.y += blockScale.y * 0.25f;

                _debrisMatrices[_debrisCount] = Matrix4x4.TRS(worldPos, _debrisRotations[i], blockScale);

                // Phase 2A: Color based on age
                if (lifeRatio < 0.5f)
                {
                    _debrisColors[_debrisCount] = DEBRIS_COLOR;
                }
                else if (lifeRatio < 0.8f)
                {
                    // Darken: lerp from normal to dark
                    float t = (lifeRatio - 0.5f) / 0.3f;
                    _debrisColors[_debrisCount] = Color.Lerp(DEBRIS_COLOR, DEBRIS_DARK_COLOR, t);
                }
                else
                {
                    _debrisColors[_debrisCount] = DEBRIS_DARK_COLOR;
                }

                _debrisCount++;
            }
        }

        private void ComputeDebrisRandoms(int slotIndex)
        {
            // Use DeterministicRNG-style seeding from slot index for reproducibility
            // We use a simple hash to avoid consuming RNG state
            uint seed = (uint)(slotIndex * 73856093 + 19349669);
            float rotY = ((seed % 360000) / 1000f);
            seed = seed * 2654435761;
            float rotX = ((seed % 20000) / 1000f) - 10f;
            seed = seed * 2654435761;
            float rotZ = ((seed % 20000) / 1000f) - 10f;
            seed = seed * 2654435761;
            float scatterX = ((seed % 400) / 1000f) - 0.2f;
            seed = seed * 2654435761;
            float scatterZ = ((seed % 400) / 1000f) - 0.2f;

            _debrisRotations[slotIndex] = Quaternion.Euler(rotX, rotY, rotZ);
            _debrisScatters[slotIndex] = new Vector3(scatterX, 0f, scatterZ);
            _debrisRandomsComputed[slotIndex] = true;
        }

        /// <summary>
        /// Reset random data for a debris slot (call when debris is deactivated/reactivated).
        /// </summary>
        public void InvalidateDebrisSlot(int slotIndex)
        {
            if (slotIndex >= 0 && slotIndex < MAX_DEBRIS)
                _debrisRandomsComputed[slotIndex] = false;
        }

        // ===== RESOURCE STACK UPDATE (Phase 1B) =====

        private void UpdateResourceStacks()
        {
            _resourceCount = 0;
            int nodeCount = _resourceManager.TotalNodeCount;
            float cellSize = _vizConfig.CellSize;
            // Smaller cube for resource stacks
            Vector3 cubeScale = new Vector3(
                _vizConfig.BlockScale.x * 0.7f,
                _vizConfig.BlockScale.y * 0.6f,
                _vizConfig.BlockScale.z * 0.7f);
            float stackStep = cubeScale.y * 1.1f; // Slightly more than cube height for gap

            for (int i = 0; i < nodeCount && _resourceCount < MAX_RESOURCE_CUBES; i++)
            {
                ResourceNode node = _resourceManager.GetNode(i);
                if (!node.IsActive) continue;
                if (node.RemainingResources <= 0) continue;

                Vector3 basePos = GridToWorld.ToWorld(node.Position);
                basePos.y += cubeScale.y * 0.5f; // Sit on ground

                // Stack cubes up to remaining count (cap visual at 5 for performance/aesthetics)
                int visualCount = node.RemainingResources;
                if (visualCount > 5) visualCount = 5;

                for (int s = 0; s < visualCount && _resourceCount < MAX_RESOURCE_CUBES; s++)
                {
                    Vector3 pos = basePos;
                    pos.y += s * stackStep;

                    _resourceMatrices[_resourceCount] = Matrix4x4.TRS(pos, Quaternion.identity, cubeScale);
                    _resourceCount++;
                }
            }
        }

        // ===== CARRY BLOCK UPDATE (Phase 1C) =====

        private void UpdateCarryBlocks()
        {
            _carryCount = 0;
            Vector3 blockScale = new Vector3(
                _vizConfig.BlockScale.x * 0.5f,
                _vizConfig.BlockScale.y * 0.5f,
                _vizConfig.BlockScale.z * 0.5f);
            float agentHeight = _vizConfig.AgentScale.y;

            for (int i = 0; i < _agentSpawner.SpawnedCount; i++)
            {
                AgentController agent = _agentSpawner.GetAgent(i);
                if (!agent.IsActive) continue;
                if (!agent.IsCarrying) continue;

                Vector3 pos = agent.WorldPosition;
                pos.y += agentHeight + 0.3f;

                _carryMatrices[_carryCount] = Matrix4x4.TRS(pos, Quaternion.identity, blockScale);
                _carryCount++;
            }
        }

        // ===== OBSTACLE UPDATE =====

        private void UpdateObstacles()
        {
            _obstacleCount = 0;
            if (_obstacleManager == null) return;

            _obstacleCount = _obstacleManager.GetRenderData(
                _obstacleMatrices, _obstacleColors, _vizConfig);
        }

        private void UpdateOutposts()
        {
            _outpostCount = 0;
            if (_outpost == null) return;

            _outpostCount = _outpost.GetRenderData(
                _outpostMatrices, _outpostColors, _vizConfig, Time.time);
        }

        // ===== DEMOLITION UNIT UPDATE (System 2B) =====

        private void UpdateDemolitionUnits()
        {
            _demoUnitCount = 0;
            if (_demolitionManager == null) return;

            Vector3 agentScale = _vizConfig.AgentScale;

            for (int i = 0; i < _demolitionManager.PoolSize; i++)
            {
                DemolitionUnitController unit = _demolitionManager.GetUnit(i);
                if (!unit.IsActive) continue;

                Vector3 scale = agentScale * unit.ScaleMultiplier;
                Vector3 pos = unit.WorldPosition;

                // System 2C: Charge visual phases during Destroying
                float progress = unit.DestroyProgress;
                if (progress > 0f)
                {
                    // Scale pulse: 1.0 → 1.15 over charge
                    float scaleBoost = 1f + progress * 0.15f;
                    scale *= scaleBoost;

                    // Impact lunge: at progress > 0.85, lunge toward target
                    if (progress > 0.85f)
                    {
                        float lungeT = (progress - 0.85f) / 0.15f;
                        Vector3 toTarget = unit.TargetWorldPos - pos;
                        float dist = toTarget.magnitude;
                        if (dist > 0.1f)
                        {
                            pos += (toTarget / dist) * lungeT * 0.3f;
                        }
                    }
                }

                _demoUnitMatrices[_demoUnitCount] = Matrix4x4.TRS(pos, Quaternion.identity, scale);
                _demoUnitCount++;
            }
        }

        private void UpdateDemolitionDebris()
        {
            if (_demolitionDebris == null) return;
            _demolitionDebris.UpdateRenderData(Time.time, _vizConfig.BlockScale);
        }

        // ===== SPAWN VFX UPDATE (System 2C) =====

        private void UpdateSpawnVFX()
        {
            _fallingCount = 0;
            _risingCount = 0;
            if (_spawnVFX == null) return;

            _fallingCount = _spawnVFX.GetFallingRenderData(_fallingMatrices, _fallingColors);
            _risingCount = _spawnVFX.GetRisingRenderData(_risingMatrices, _risingColors);
        }

        // ===== RENDER =====

        /// <summary>
        /// Draw all world blocks. Call from LateUpdate after UpdatePositions.
        /// </summary>
        public void Render()
        {
            if (_vizConfig.BlockMesh == null || _vizConfig.BlockMaterial == null) return;

            // Draw debris blocks (each may have different color due to aging)
            RenderDebris();

            // Draw resource stacks (uniform gold color)
            if (_resourceCount > 0)
            {
                DrawBatch(_resourceMatrices, _resourceCount, RESOURCE_COLOR);
            }

            // Draw carry blocks (uniform gold color)
            if (_carryCount > 0)
            {
                DrawBatch(_carryMatrices, _carryCount, CARRY_COLOR);
            }

            // Draw obstacle blocks (per-cell colors from ObstacleManager)
            RenderObstacles();

            // Draw outpost blocks (System 2A)
            RenderOutposts();

            // Draw demolition units (System 2B)
            RenderDemolitionUnits();

            // Draw demolition debris (System 2B)
            RenderDemolitionDebris();

            // Draw spawn VFX falling/rising blocks (System 2C)
            RenderSpawnVFX();
        }

        private void RenderDebris()
        {
            if (_debrisCount == 0) return;

            // Group debris by color similarity for batching efficiency
            // Since debris count is max 16, individual draw calls are acceptable
            for (int i = 0; i < _debrisCount; i++)
            {
                _propertyBlock.SetColor("_BaseColor", _debrisColors[i]);

                // Single-instance draw (max 16 debris, not worth batching)
                Matrix4x4[] single = new Matrix4x4[1];
                single[0] = _debrisMatrices[i];

                Graphics.DrawMeshInstanced(
                    _vizConfig.BlockMesh,
                    0,
                    _vizConfig.BlockMaterial,
                    single,
                    1,
                    _propertyBlock
                );
            }
        }

        private void RenderObstacles()
        {
            if (_obstacleCount == 0) return;

            // Group by color for batched draw calls.
            // Obstacles have 3 distinct colors (Cluster, Barrier, Terrain).
            // Scan for runs of same color and batch them.
            int i = 0;
            while (i < _obstacleCount)
            {
                Color batchColor = _obstacleColors[i];
                int batchStart = i;

                // Find contiguous run of same color
                while (i < _obstacleCount && _obstacleColors[i] == batchColor)
                    i++;

                int batchCount = i - batchStart;

                _propertyBlock.SetColor("_BaseColor", batchColor);

                // Use array segment via copy for DrawMeshInstanced
                int remaining = batchCount;
                int offset = batchStart;
                while (remaining > 0)
                {
                    int drawCount = remaining > BATCH_SIZE ? BATCH_SIZE : remaining;
                    Matrix4x4[] batch = new Matrix4x4[drawCount];
                    System.Array.Copy(_obstacleMatrices, offset, batch, 0, drawCount);

                    Graphics.DrawMeshInstanced(
                        _vizConfig.BlockMesh,
                        0,
                        _vizConfig.BlockMaterial,
                        batch,
                        drawCount,
                        _propertyBlock
                    );

                    offset += drawCount;
                    remaining -= drawCount;
                }
            }
        }

        private void RenderOutposts()
        {
            if (_outpostCount == 0) return;

            // All outpost blocks share the same color — single batch
            DrawBatch(_outpostMatrices, _outpostCount, _outpostColors[0]);
        }

        // ===== DEMOLITION UNIT RENDERING (System 2B) =====

        private void RenderDemolitionUnits()
        {
            if (_demoUnitCount == 0) return;
            if (_vizConfig.AgentMesh == null || _vizConfig.AgentMaterial == null) return;

            // Find max destroy progress for emission intensity
            float maxProgress = 0f;
            if (_demolitionManager != null)
            {
                for (int i = 0; i < _demolitionManager.PoolSize; i++)
                {
                    DemolitionUnitController unit = _demolitionManager.GetUnit(i);
                    float p = unit.DestroyProgress;
                    if (p > maxProgress) maxProgress = p;
                }
            }

            // Render all units in one batch (max 3)
            if (maxProgress > 0f)
            {
                // System 2C: Emission intensifies with charge progress
                float pulse = Mathf.Sin(Time.time * 8f) * 0.5f + 0.5f;
                float intensity = maxProgress * (0.5f + pulse * 0.5f);
                Color emission = new Color(
                    DEMO_UNIT_EMISSION.r * intensity * 2f,
                    DEMO_UNIT_EMISSION.g * intensity * 2f,
                    DEMO_UNIT_EMISSION.b * intensity * 2f);

                // Darken base color during charge
                Color baseColor = Color.Lerp(DEMO_UNIT_COLOR, DEMO_UNIT_DESTROY_COLOR, maxProgress);

                _propertyBlock.SetColor("_BaseColor", baseColor);
                _propertyBlock.SetColor("_EmissionColor", emission);
            }
            else
            {
                _propertyBlock.SetColor("_BaseColor", DEMO_UNIT_COLOR);
                _propertyBlock.SetColor("_EmissionColor", Color.black);
            }

            Graphics.DrawMeshInstanced(
                _vizConfig.AgentMesh,
                0,
                _vizConfig.AgentMaterial,
                _demoUnitMatrices,
                _demoUnitCount,
                _propertyBlock
            );
        }

        private void RenderDemolitionDebris()
        {
            if (_demolitionDebris == null) return;
            int count = _demolitionDebris.RenderCount;
            if (count == 0) return;

            Matrix4x4[] matrices = _demolitionDebris.Matrices;
            Color[] colors = _demolitionDebris.Colors;

            // Render per-cube with individual colors (small count, acceptable)
            for (int i = 0; i < count; i++)
            {
                _propertyBlock.SetColor("_BaseColor", colors[i]);
                _propertyBlock.SetColor("_EmissionColor", Color.black);

                Matrix4x4[] single = new Matrix4x4[1];
                single[0] = matrices[i];

                Graphics.DrawMeshInstanced(
                    _vizConfig.BlockMesh,
                    0,
                    _vizConfig.BlockMaterial,
                    single,
                    1,
                    _propertyBlock
                );
            }
        }

        // ===== SPAWN VFX RENDERING (System 2C) =====

        private void RenderSpawnVFX()
        {
            // Render falling blocks (cluster spawn)
            if (_fallingCount > 0)
            {
                for (int i = 0; i < _fallingCount; i++)
                {
                    _propertyBlock.SetColor("_BaseColor", _fallingColors[i]);
                    _propertyBlock.SetColor("_EmissionColor", Color.black);

                    Matrix4x4[] single = new Matrix4x4[1];
                    single[0] = _fallingMatrices[i];

                    Graphics.DrawMeshInstanced(
                        _vizConfig.BlockMesh, 0, _vizConfig.BlockMaterial,
                        single, 1, _propertyBlock);
                }
            }

            // Render rising blocks (barrier spawn)
            if (_risingCount > 0)
            {
                for (int i = 0; i < _risingCount; i++)
                {
                    _propertyBlock.SetColor("_BaseColor", _risingColors[i]);
                    _propertyBlock.SetColor("_EmissionColor", Color.black);

                    Matrix4x4[] single = new Matrix4x4[1];
                    single[0] = _risingMatrices[i];

                    Graphics.DrawMeshInstanced(
                        _vizConfig.BlockMesh, 0, _vizConfig.BlockMaterial,
                        single, 1, _propertyBlock);
                }
            }
        }

        private void DrawBatch(Matrix4x4[] matrices, int count, Color color)
        {
            _propertyBlock.SetColor("_BaseColor", color);

            int remaining = count;
            int offset = 0;

            while (remaining > 0)
            {
                int batchCount = remaining > BATCH_SIZE ? BATCH_SIZE : remaining;

                Matrix4x4[] batch;
                if (offset == 0 && batchCount == matrices.Length)
                {
                    batch = matrices;
                }
                else
                {
                    batch = new Matrix4x4[batchCount];
                    System.Array.Copy(matrices, offset, batch, 0, batchCount);
                }

                Graphics.DrawMeshInstanced(
                    _vizConfig.BlockMesh,
                    0,
                    _vizConfig.BlockMaterial,
                    batch,
                    batchCount,
                    _propertyBlock
                );

                offset += batchCount;
                remaining -= batchCount;
            }
        }
    }
}
