// LinUCBDebugUI.cs - Phase 2: Debug Visualization
// OnGUI overlay showing LinUCB arm stats, credit assignment info, and reward pipeline state.

using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Debug UI overlay for the LinUCB meta-controller.
    /// Shows arm scores, pull counts, reward distribution, and credit assignment state.
    /// Attach to a GameObject and set references at runtime.
    /// </summary>
    public class LinUCBDebugUI : MonoBehaviour
    {
        // ===== CONFIGURATION =====

        [Header("Display")]
        [Tooltip("Enable/disable the debug overlay")]
        public bool ShowOverlay = true;

        [Tooltip("Screen position X offset")]
        public float OffsetX = 10f;

        [Tooltip("Screen position Y offset")]
        public float OffsetY = 10f;

        [Tooltip("Panel width")]
        public float PanelWidth = 320f;

        // ===== RUNTIME REFERENCES =====

        /// <summary>
        /// Set at runtime from game manager.
        /// </summary>
        [System.NonSerialized]
        public LinUCBController Controller;

        /// <summary>
        /// Set at runtime from game manager.
        /// </summary>
        [System.NonSerialized]
        public RewardPipeline Rewards;

        /// <summary>
        /// Set at runtime from game manager.
        /// </summary>
        [System.NonSerialized]
        public ExperienceMap ExpMap;

        // ===== CACHED =====

        private GUIStyle _headerStyle;
        private GUIStyle _labelStyle;
        private GUIStyle _valueStyle;
        private GUIStyle _barStyle;
        private bool _stylesInitialized;

        // ===== GUI =====

        private void OnGUI()
        {
            if (!ShowOverlay) return;

            InitStyles();

            float x = OffsetX;
            float y = OffsetY;
            float lineHeight = 18f;

            // Background
            float panelHeight = EstimatePanelHeight();
            GUI.Box(new Rect(x - 5, y - 5, PanelWidth + 10, panelHeight + 10), "");

            // Title
            GUI.Label(new Rect(x, y, PanelWidth, 22f), "LinUCB Meta-Controller", _headerStyle);
            y += 24f;

            // Controller info
            if (Controller != null)
            {
                GUI.Label(new Rect(x, y, PanelWidth, lineHeight),
                    string.Concat("Mode: ", Controller.Mode.ToString(),
                        " | Selections: ", Controller.TotalSelections.ToString()),
                    _labelStyle);
                y += lineHeight;

                GUI.Label(new Rect(x, y, PanelWidth, lineHeight),
                    string.Concat("Total Reward: ", Controller.TotalReward.ToString("F3"),
                        " | Active: ", Controller.IsActive.ToString()),
                    _labelStyle);
                y += lineHeight;

                GUI.Label(new Rect(x, y, PanelWidth, lineHeight),
                    string.Concat("Decision History: ", Controller.DecisionHistoryCount.ToString(),
                        " | Last Arm: ", Controller.LastSelectedArm.ToString()),
                    _labelStyle);
                y += lineHeight + 4f;

                // Arm details
                GUI.Label(new Rect(x, y, PanelWidth, lineHeight), "Arms:", _headerStyle);
                y += lineHeight + 2f;

                float[] scores = Controller.LastArmScores;
                float maxScore = float.NegativeInfinity;
                for (int i = 0; i < Controller.ArmCount; i++)
                {
                    if (scores[i] > maxScore) maxScore = scores[i];
                }
                if (maxScore <= 0f) maxScore = 1f;

                for (int i = 0; i < Controller.ArmCount; i++)
                {
                    LinUCBArm arm = Controller.GetArm(i);
                    bool isSelected = i == Controller.LastSelectedArm;
                    string prefix = isSelected ? ">> " : "   ";

                    GUI.Label(new Rect(x, y, PanelWidth, lineHeight),
                        string.Concat(prefix, arm.Name,
                            " | Pulls: ", arm.PullCount.ToString(),
                            " | Avg: ", arm.AverageReward.ToString("F4")),
                        isSelected ? _valueStyle : _labelStyle);
                    y += lineHeight;

                    // Score bar
                    float barWidth = PanelWidth - 20f;
                    float barT = scores[i] > 0f ? scores[i] / maxScore : 0f;
                    if (barT < 0f) barT = 0f;
                    if (barT > 1f) barT = 1f;

                    GUI.color = isSelected ? Color.green : Color.gray;
                    GUI.Box(new Rect(x + 10, y, barWidth * barT, 6f), "", _barStyle);
                    GUI.color = Color.white;
                    y += 10f;
                }
                y += 4f;
            }
            else
            {
                GUI.Label(new Rect(x, y, PanelWidth, lineHeight),
                    "Controller: Not assigned", _labelStyle);
                y += lineHeight;
            }

            // Reward pipeline
            if (Rewards != null)
            {
                GUI.Label(new Rect(x, y, PanelWidth, lineHeight), "Reward Pipeline:", _headerStyle);
                y += lineHeight + 2f;

                GUI.Label(new Rect(x, y, PanelWidth, lineHeight),
                    string.Concat("Total Deliveries: ", Rewards.TotalDeliveries.ToString(),
                        " | Avg Cost: ", Rewards.AveragePathCost.ToString("F3")),
                    _labelStyle);
                y += lineHeight;

                GUI.Label(new Rect(x, y, PanelWidth, lineHeight),
                    string.Concat("Meso [", Rewards.MesoWindowSeconds.ToString("F0"), "s]: ",
                        "Del=", Rewards.MesoLastWindowDeliveries.ToString(),
                        " | Avg=", Rewards.MesoAvgRewardPerDelivery.ToString("F4")),
                    _labelStyle);
                y += lineHeight;

                GUI.Label(new Rect(x, y, PanelWidth, lineHeight),
                    string.Concat("Macro [", Rewards.MacroWindowSeconds.ToString("F0"), "s]: ",
                        "Del=", Rewards.MacroLastWindowDeliveries.ToString(),
                        " | Avg=", Rewards.MacroAvgRewardPerDelivery.ToString("F4")),
                    _labelStyle);
                y += lineHeight + 4f;
            }

            // Experience map
            if (ExpMap != null)
            {
                GUI.Label(new Rect(x, y, PanelWidth, lineHeight), "Experience Map:", _headerStyle);
                y += lineHeight + 2f;

                GUI.Label(new Rect(x, y, PanelWidth, lineHeight),
                    string.Concat("Total Updates: ", ExpMap.TotalUpdates.ToString(),
                        " | Max Cost: ", ExpMap.GetMaxCompositeCost().ToString("F3")),
                    _labelStyle);
                y += lineHeight;
            }
        }

        // ===== STYLE INIT =====

        private void InitStyles()
        {
            if (_stylesInitialized) return;

            _headerStyle = new GUIStyle(GUI.skin.label);
            _headerStyle.fontStyle = FontStyle.Bold;
            _headerStyle.fontSize = 13;
            _headerStyle.normal.textColor = Color.white;

            _labelStyle = new GUIStyle(GUI.skin.label);
            _labelStyle.fontSize = 11;
            _labelStyle.normal.textColor = new Color(0.85f, 0.85f, 0.85f);

            _valueStyle = new GUIStyle(GUI.skin.label);
            _valueStyle.fontSize = 11;
            _valueStyle.normal.textColor = Color.green;

            _barStyle = new GUIStyle();
            _barStyle.normal.background = Texture2D.whiteTexture;

            _stylesInitialized = true;
        }

        private float EstimatePanelHeight()
        {
            float h = 30f; // Title

            if (Controller != null)
            {
                h += 18f * 3; // Info lines
                h += 22f; // Arms header
                h += Controller.ArmCount * 28f; // Arm lines + bars
                h += 8f;
            }
            else
            {
                h += 18f;
            }

            if (Rewards != null)
            {
                h += 18f * 4 + 6f;
            }

            if (ExpMap != null)
            {
                h += 18f * 2 + 6f;
            }

            return h;
        }
    }
}
