// UIOverlay.cs - Phase 3: Visualization
// OnGUI HUD overlay showing simulation stats, agent states, tower progress.

using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// OnGUI overlay displaying simulation statistics.
    /// Attach to a GameObject in the scene.
    /// </summary>
    public class UIOverlay : MonoBehaviour
    {
        // ===== REFERENCES =====

        private AgentSpawner _agentSpawner;
        private TowerBuilder _towerBuilder;
        private ResourceManager _resourceManager;
        private MetricsCollector _metricsCollector;
        private PathfindingManager _pathManager;
        private RewardPipeline _rewardPipeline;

        // ===== DISPLAY CONTROL =====

        [Header("Display")]
        [Tooltip("Show the overlay")]
        public bool ShowOverlay = true;

        [Tooltip("Font size for overlay text")]
        public int FontSize = 14;

        // ===== CACHED STYLE =====

        private GUIStyle _labelStyle;
        private GUIStyle _headerStyle;
        private bool _stylesInitialized;

        // ===== INITIALIZATION =====

        /// <summary>
        /// Set all references for the overlay.
        /// </summary>
        public void Initialize(AgentSpawner spawner, TowerBuilder towerBuilder,
            ResourceManager resourceManager, MetricsCollector metrics,
            PathfindingManager pathManager, RewardPipeline rewardPipeline)
        {
            _agentSpawner = spawner;
            _towerBuilder = towerBuilder;
            _resourceManager = resourceManager;
            _metricsCollector = metrics;
            _pathManager = pathManager;
            _rewardPipeline = rewardPipeline;
        }

        // ===== GUI =====

        private void OnGUI()
        {
            if (!ShowOverlay) return;
            if (_agentSpawner == null) return;

            InitStyles();

            float x = 10f;
            float y = 10f;
            float lineH = FontSize + 4;

            // ===== SIMULATION HEADER =====
            GUI.Label(new Rect(x, y, 400, lineH), "Neural Architects: Tower of Babel", _headerStyle);
            y += lineH + 4;

            // ===== AGENT STATS =====
            GUI.Label(new Rect(x, y, 400, lineH),
                string.Concat("Agents: ", _agentSpawner.ActiveAgentCount.ToString(),
                    "/", _agentSpawner.TargetCount.ToString()), _labelStyle);
            y += lineH;

            int idle, seeking, collecting, carrying, placing, exploring, returning, stuck;
            _agentSpawner.GetStateCounts(out idle, out seeking, out collecting,
                out carrying, out placing, out exploring, out returning, out stuck);

            GUI.Label(new Rect(x, y, 400, lineH),
                string.Concat("  Idle:", idle.ToString(), " Seek:", seeking.ToString(),
                    " Collect:", collecting.ToString(), " Carry:", carrying.ToString()), _labelStyle);
            y += lineH;

            GUI.Label(new Rect(x, y, 400, lineH),
                string.Concat("  Place:", placing.ToString(), " Explore:", exploring.ToString(),
                    " Return:", returning.ToString(), " Stuck:", stuck.ToString()), _labelStyle);
            y += lineH + 4;

            // ===== TOWER STATS =====
            if (_towerBuilder != null)
            {
                GUI.Label(new Rect(x, y, 400, lineH),
                    string.Concat("Blocks: ", _towerBuilder.TotalBlocksPlaced.ToString(),
                        " | Sites: ", _towerBuilder.AvailableSites.ToString(),
                        " | Layer: ", _towerBuilder.HighestBuiltLayer.ToString()), _labelStyle);
                y += lineH;
            }

            // ===== RESOURCE STATS =====
            if (_resourceManager != null)
            {
                GUI.Label(new Rect(x, y, 400, lineH),
                    string.Concat("Resources: ", _resourceManager.ActiveNodeCount.ToString(),
                        "/", _resourceManager.TotalNodeCount.ToString()), _labelStyle);
                y += lineH + 4;
            }

            // ===== PATHFINDING STATS =====
            if (_pathManager != null)
            {
                GUI.Label(new Rect(x, y, 400, lineH),
                    string.Concat("Paths: ", _pathManager.TotalPathsComputed.ToString(),
                        " | Failed: ", _pathManager.TotalPathsFailed.ToString(),
                        " | Pending: ", _pathManager.PendingRequests.ToString()), _labelStyle);
                y += lineH;
            }

            if (_metricsCollector != null)
            {
                GUI.Label(new Rect(x, y, 400, lineH),
                    string.Concat("Avg/frame: ", _metricsCollector.AvgPathsPerFrame.ToString("F1"),
                        " | Peak: ", _metricsCollector.PeakPathsPerFrame.ToString(),
                        " | Congestion: ", _metricsCollector.CongestionIndex.ToString("F2")), _labelStyle);
                y += lineH + 4;
            }

            // ===== REWARD PIPELINE =====
            if (_rewardPipeline != null)
            {
                GUI.Label(new Rect(x, y, 400, lineH),
                    string.Concat("Meso reward: ", _rewardPipeline.MesoAvgRewardPerDelivery.ToString("F3"),
                        " | Deliveries: ", _rewardPipeline.TotalDeliveries.ToString()), _labelStyle);
                y += lineH;
            }

            // ===== FPS =====
            float fps = 1f / Time.unscaledDeltaTime;
            GUI.Label(new Rect(x, y, 200, lineH),
                string.Concat("FPS: ", fps.ToString("F0")), _labelStyle);
        }

        private void InitStyles()
        {
            if (_stylesInitialized) return;

            _labelStyle = new GUIStyle(GUI.skin.label);
            _labelStyle.fontSize = FontSize;
            _labelStyle.normal.textColor = Color.white;

            _headerStyle = new GUIStyle(GUI.skin.label);
            _headerStyle.fontSize = FontSize + 4;
            _headerStyle.fontStyle = FontStyle.Bold;
            _headerStyle.normal.textColor = new Color(0.9f, 0.9f, 1.0f);

            _stylesInitialized = true;
        }
    }
}
