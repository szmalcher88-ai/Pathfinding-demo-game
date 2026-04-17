// AgentRenderer.cs - Phase 3: Visualization
// Renders agents using GPU instancing with role-based colors and carrying indicator.

using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Renders all agents using GPU instancing.
    /// Colors based on role: Builder=blue, Courier=yellow, Explorer=green.
    /// Carrying agents get an orange tint. Stuck agents get red.
    /// </summary>
    public class AgentRenderer
    {
        // ===== CONFIGURATION =====

        private readonly VisualizationConfig _vizConfig;
        private readonly AgentSpawner _spawner;

        // ===== RENDERING ARRAYS =====

        // Separate batches per visual state for different colors
        private Matrix4x4[] _builderMatrices;
        private Matrix4x4[] _courierMatrices;
        private Matrix4x4[] _explorerMatrices;
        private Matrix4x4[] _carryingMatrices;
        private Matrix4x4[] _stuckMatrices;
        private Matrix4x4[] _debrisTargetMatrices; // Phase 2B: agents targeting debris

        private int _builderCount;
        private int _courierCount;
        private int _explorerCount;
        private int _carryingCount;
        private int _stuckCount;
        private int _debrisTargetCount;

        private MaterialPropertyBlock _propertyBlock;

        // ===== CONSTANTS =====

        private const int BATCH_SIZE = 1023;

        // ===== CONSTRUCTOR =====

        /// <summary>
        /// Create an agent renderer.
        /// </summary>
        public AgentRenderer(AgentSpawner spawner, VisualizationConfig vizConfig)
        {
            _spawner = spawner;
            _vizConfig = vizConfig;

            int maxAgents = spawner.TargetCount;
            _builderMatrices = new Matrix4x4[maxAgents];
            _courierMatrices = new Matrix4x4[maxAgents];
            _explorerMatrices = new Matrix4x4[maxAgents];
            _carryingMatrices = new Matrix4x4[maxAgents];
            _stuckMatrices = new Matrix4x4[maxAgents];
            _debrisTargetMatrices = new Matrix4x4[maxAgents];

            _propertyBlock = new MaterialPropertyBlock();
        }

        // ===== UPDATE =====

        /// <summary>
        /// Rebuild agent matrices from current agent positions.
        /// Call once per frame before Render.
        /// </summary>
        public void UpdatePositions()
        {
            _builderCount = 0;
            _courierCount = 0;
            _explorerCount = 0;
            _carryingCount = 0;
            _stuckCount = 0;
            _debrisTargetCount = 0;

            Vector3 scale = _vizConfig.AgentScale;

            for (int i = 0; i < _spawner.SpawnedCount; i++)
            {
                AgentController agent = _spawner.GetAgent(i);
                if (!agent.IsActive) continue;

                Matrix4x4 matrix = Matrix4x4.TRS(agent.WorldPosition, Quaternion.identity, scale);

                if (agent.State == AgentState.Stuck)
                {
                    _stuckMatrices[_stuckCount++] = matrix;
                }
                else if (agent.IsCarrying)
                {
                    _carryingMatrices[_carryingCount++] = matrix;
                }
                else if (agent.State == AgentState.SeekingResource
                    && agent.TargetResourceNodeIndex >= 10000)
                {
                    // Phase 2B: Agent targeting debris — red pulse
                    _debrisTargetMatrices[_debrisTargetCount++] = matrix;
                }
                else
                {
                    switch (agent.Role)
                    {
                        case AgentRole.Builder:
                            _builderMatrices[_builderCount++] = matrix;
                            break;
                        case AgentRole.Courier:
                            _courierMatrices[_courierCount++] = matrix;
                            break;
                        case AgentRole.Explorer:
                            _explorerMatrices[_explorerCount++] = matrix;
                            break;
                    }
                }
            }
        }

        // ===== RENDER =====

        /// <summary>
        /// Draw all agents. Call from MonoBehaviour.Update or LateUpdate.
        /// </summary>
        public void Render()
        {
            if (_vizConfig.AgentMesh == null || _vizConfig.AgentMaterial == null)
                return;

            DrawBatch(_builderMatrices, _builderCount, _vizConfig.BuilderColor, Color.black);
            DrawBatch(_courierMatrices, _courierCount, _vizConfig.CourierColor, Color.black);
            DrawBatch(_explorerMatrices, _explorerCount, _vizConfig.ExplorerColor, Color.black);
            DrawBatch(_carryingMatrices, _carryingCount, _vizConfig.CarryingColor,
                new Color(0.5f, 0.2f, 0.0f));
            DrawBatch(_stuckMatrices, _stuckCount, _vizConfig.StuckColor, Color.black);

            // Phase 2B: Debris targeting agents — pulsating red overlay
            if (_debrisTargetCount > 0)
            {
                float pulse = Mathf.Sin(Time.time * 8f) * 0.6f;
                if (pulse < 0f) pulse = 0f;
                Color debrisPulse = Color.Lerp(_vizConfig.CourierColor, new Color(1f, 0.2f, 0.1f), pulse);
                DrawBatch(_debrisTargetMatrices, _debrisTargetCount, debrisPulse,
                    new Color(pulse * 0.5f, 0f, 0f));
            }
        }

        private void DrawBatch(Matrix4x4[] matrices, int count, Color color, Color emissionColor)
        {
            if (count == 0) return;

            _propertyBlock.SetColor("_BaseColor", color);
            _propertyBlock.SetColor("_EmissionColor", emissionColor);

            int remaining = count;
            int offset = 0;

            while (remaining > 0)
            {
                int batchCount = remaining > BATCH_SIZE ? BATCH_SIZE : remaining;

                Matrix4x4[] batch;
                if (offset == 0 && batchCount == count)
                {
                    batch = matrices;
                }
                else
                {
                    batch = new Matrix4x4[batchCount];
                    System.Array.Copy(matrices, offset, batch, 0, batchCount);
                }

                Graphics.DrawMeshInstanced(
                    _vizConfig.AgentMesh,
                    0,
                    _vizConfig.AgentMaterial,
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
