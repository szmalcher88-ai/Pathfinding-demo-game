// GameHUD.cs - Sprint 1+2A+2B: Game UI
// Displays match timer, tower progress, entropy bar, RPM, stability,
// earthquake cooldown/targeting indicator, and match result.
// Positioned on the RIGHT side of the screen (UIOverlay uses the left).
// Follows UIOverlay conventions: cached GUIStyle, string.Concat only, no per-frame allocations.

using UnityEngine;

namespace NeuralArchitects
{
    /// <summary>
    /// Game-specific HUD overlay. Displays timer, tower height, entropy, earthquake status,
    /// and match result. Positioned on the right side to avoid overlapping the simulation
    /// UIOverlay on the left.
    /// </summary>
    public class GameHUD : MonoBehaviour
    {
        // ===== REFERENCES =====

        private MatchManager _matchManager;
        private ChaosManager _chaosManager;
        private MetricsCollector _metricsCollector;
        private ResourceManager _resourceManager;
        private ColonyAdaptation _colonyAdaptation;
        private MazePressureSystem _mazePressure;
        private DemolitionOutpost _outpost;

        // ===== DISPLAY CONTROL =====

        [Header("Display")]
        [Tooltip("Font size for HUD text")]
        public int FontSize = 16;

        // ===== CACHED STYLES =====

        private GUIStyle _labelStyle;
        private GUIStyle _headerStyle;
        private GUIStyle _resultStyle;
        private GUIStyle _redLabelStyle;
        private GUIStyle _greenLabelStyle;
        private GUIStyle _earthquakeActiveStyle;
        private GUIStyle _earthquakeReadyStyle;
        private GUIStyle _debrisStyle;
        private GUIStyle _adaptYellowStyle;
        private GUIStyle _adaptRedStyle;
        private GUIStyle _obstacleLabelStyle;
        private GUIStyle _obstacleActiveStyle;
        private bool _stylesInitialized;

        // ===== CACHED STRINGS (rebuilt only when values change) =====

        private string _timerString;
        private int _lastTimerSeconds = -1;

        private string _floorString;
        private int _lastFloors = -1;
        private int _lastTargetFloors = -1;

        private string _entropyString;
        private int _lastEntropyInt = -1;

        private string _destroyedString;
        private int _lastDestroyed = -1;

        private string _resultString;
        private bool _resultBuilt;

        // Sprint 2A cached strings
        private string _rpmString;
        private int _lastRpmInt = -1;

        private string _stabilityString;
        private int _lastStabilityPct = -1;

        private string _regenString;
        private int _lastRegenTenths = -1;

        // Sprint 2B cached strings
        private string _earthquakeString;
        private int _lastEqCooldownSeconds = -999;
        private bool _lastEqReady;
        private bool _lastEqTargeting;

        // Sprint 2B-2 cached strings
        private string _debrisString;
        private int _lastDebrisCount = -1;

        // Sprint 3: Adaptation cached strings
        private string _adaptPhaseString;
        private int _lastAdaptPhase = -1;
        private string _adaptEmergencyString;
        private int _lastEmergencySec = -1;

        // Obstacle cached strings
        private string _obstacleSelString;
        private int _lastObstacleType = -2; // -2 = uninitialized
        private string _obstacleCooldownString;
        private int _lastObsCooldownSec = -1;
        private string _obstacleCountString;
        private int _lastObsCount = -1;

        // Maze pressure cached strings
        private string _pressureString;
        private int _lastPressurePercent = -1;
        private string _outpostStatusString;
        private int _lastOutpostBuilt = -1;
        private OutpostState _lastOutpostState = OutpostState.None;
        private GUIStyle _outpostActiveStyle;
        private GUIStyle _pressureAlertStyle;

        // Demolition unit cached strings
        private DemolitionUnitManager _demolitionManager;
        private string _demolitionString;
        private int _lastDemoCount = -1;

        // ===== INITIALIZATION =====

        /// <summary>
        /// Set references for the game HUD. Called by SimulationManager.
        /// </summary>
        public void Initialize(MatchManager matchManager, ChaosManager chaosManager,
            MetricsCollector metricsCollector, ResourceManager resourceManager,
            ColonyAdaptation colonyAdaptation,
            MazePressureSystem mazePressure, DemolitionOutpost outpost,
            DemolitionUnitManager demolitionManager)
        {
            _matchManager = matchManager;
            _chaosManager = chaosManager;
            _metricsCollector = metricsCollector;
            _resourceManager = resourceManager;
            _colonyAdaptation = colonyAdaptation;
            _mazePressure = mazePressure;
            _outpost = outpost;
            _demolitionManager = demolitionManager;
        }

        // ===== GUI =====

        private void OnGUI()
        {
            if (_matchManager == null) return;

            InitStyles();

            float lineH = FontSize + 4;
            float panelWidth = 280f;
            float x = Screen.width - panelWidth - 10f;
            float y = 10f;

            // ===== HEADER =====

            GUI.Label(new Rect(x, y, panelWidth, lineH), "Tower of Babel", _headerStyle);
            y += lineH + 4;

            // ===== TIMER (MM:SS) =====

            float remaining = _matchManager.GetTimeRemaining();
            int totalSeconds = (int)remaining;
            if (totalSeconds < 0) totalSeconds = 0;

            if (totalSeconds != _lastTimerSeconds)
            {
                _lastTimerSeconds = totalSeconds;
                int minutes = totalSeconds / 60;
                int seconds = totalSeconds - minutes * 60;
                string minStr = minutes < 10
                    ? string.Concat("0", minutes.ToString())
                    : minutes.ToString();
                string secStr = seconds < 10
                    ? string.Concat("0", seconds.ToString())
                    : seconds.ToString();
                _timerString = string.Concat("Time: ", minStr, ":", secStr);
            }

            GUI.Label(new Rect(x, y, panelWidth, lineH), _timerString, _labelStyle);
            y += lineH;

            // ===== TOWER HEIGHT =====

            int currentFloors = _matchManager.GetCurrentFloors();
            int targetFloors = _matchManager.GetTargetFloors();

            if (currentFloors != _lastFloors || targetFloors != _lastTargetFloors)
            {
                _lastFloors = currentFloors;
                _lastTargetFloors = targetFloors;
                _floorString = string.Concat("Tower: ", currentFloors.ToString(),
                    "/", targetFloors.ToString(), " floors");
            }

            GUI.Label(new Rect(x, y, panelWidth, lineH), _floorString, _labelStyle);
            y += lineH + 4;

            // ===== ENTROPY =====

            if (_chaosManager != null)
            {
                float entropy = _chaosManager.CurrentEntropy;
                float maxEntropy = _chaosManager.MaxEntropy;
                int entropyInt = (int)entropy;

                // Entropy text with regen rate (Sprint 2A)
                float regenRate = _chaosManager.CurrentRegen;
                int regenTenths = (int)(regenRate * 10f);
                if (entropyInt != _lastEntropyInt || regenTenths != _lastRegenTenths)
                {
                    _lastEntropyInt = entropyInt;
                    _lastRegenTenths = regenTenths;
                    string regenWhole = (regenTenths / 10).ToString();
                    string regenFrac = (regenTenths % 10).ToString();
                    _entropyString = string.Concat("Entropy: ",
                        entropyInt.ToString(), "/", ((int)maxEntropy).ToString(),
                        "  (+", regenWhole, ".", regenFrac, "/s)");
                }

                GUI.Label(new Rect(x, y, panelWidth, lineH), _entropyString, _labelStyle);
                y += lineH;

                // Visual bar
                float barWidth = 200f;
                float barHeight = 14f;
                float fillRatio = (maxEntropy > 0f) ? entropy / maxEntropy : 0f;

                // Background
                GUI.color = new Color(0.2f, 0.2f, 0.2f, 0.7f);
                GUI.DrawTexture(new Rect(x, y, barWidth, barHeight), Texture2D.whiteTexture);

                // Fill — orange when high, red when low
                if (fillRatio > 0.5f)
                    GUI.color = new Color(1.0f, 0.5f, 0.1f);
                else
                    GUI.color = new Color(0.8f, 0.2f, 0.1f);
                GUI.DrawTexture(new Rect(x, y, barWidth * fillRatio, barHeight), Texture2D.whiteTexture);

                // Earthquake cost threshold marker on entropy bar
                float eqCost = _chaosManager.EarthquakeCost;
                if (eqCost > 0f && maxEntropy > 0f)
                {
                    float thresholdX = x + barWidth * (eqCost / maxEntropy);
                    GUI.color = new Color(1.0f, 1.0f, 0.3f, 0.8f);
                    GUI.DrawTexture(new Rect(thresholdX - 1f, y, 2f, barHeight), Texture2D.whiteTexture);
                }

                GUI.color = Color.white;
                y += barHeight + 4;

                // Blocks destroyed count
                int destroyed = _chaosManager.TotalBlocksDestroyed;
                if (destroyed != _lastDestroyed)
                {
                    _lastDestroyed = destroyed;
                    _destroyedString = string.Concat("Blocks destroyed: ", destroyed.ToString());
                }

                if (_destroyedString != null)
                {
                    GUI.Label(new Rect(x, y, panelWidth, lineH), _destroyedString, _labelStyle);
                    y += lineH;
                }

                // ===== SPRINT 2B-2: DEBRIS COUNT =====

                if (_resourceManager != null)
                {
                    int debrisCount = _resourceManager.ActiveDebrisCount;
                    if (debrisCount != _lastDebrisCount)
                    {
                        _lastDebrisCount = debrisCount;
                        _debrisString = string.Concat("Debris: ", debrisCount.ToString());
                    }

                    if (debrisCount > 0 && _debrisString != null)
                    {
                        GUI.Label(new Rect(x, y, panelWidth, lineH), _debrisString, _debrisStyle);
                        y += lineH;
                    }
                }

                y += 4;

                // ===== SPRINT 2B: EARTHQUAKE STATUS =====

                bool isTargeting = _chaosManager.IsEarthquakeTargeting;
                bool isReady = _chaosManager.IsEarthquakeReady;
                float cooldownRemaining = _chaosManager.EarthquakeCooldownRemaining;
                int cooldownSec = (int)cooldownRemaining;

                if (isTargeting != _lastEqTargeting || isReady != _lastEqReady ||
                    cooldownSec != _lastEqCooldownSeconds)
                {
                    _lastEqTargeting = isTargeting;
                    _lastEqReady = isReady;
                    _lastEqCooldownSeconds = cooldownSec;

                    if (isTargeting)
                    {
                        _earthquakeString = "[E] EARTHQUAKE TARGETING";
                    }
                    else if (cooldownSec > 0)
                    {
                        _earthquakeString = string.Concat("[E] Earthquake: ", cooldownSec.ToString(), "s");
                    }
                    else if (isReady)
                    {
                        _earthquakeString = "[E] Earthquake: READY";
                    }
                    else
                    {
                        // Off cooldown but not enough entropy
                        _earthquakeString = string.Concat("[E] Earthquake: need ",
                            ((int)_chaosManager.EarthquakeCost).ToString(), " entropy");
                    }
                }

                GUIStyle eqStyle;
                if (isTargeting)
                    eqStyle = _earthquakeActiveStyle;
                else if (isReady)
                    eqStyle = _earthquakeReadyStyle;
                else
                    eqStyle = _labelStyle;

                GUI.Label(new Rect(x, y, panelWidth, lineH), _earthquakeString, eqStyle);
                y += lineH + 4;

                // ===== OBSTACLE SELECTION =====

                int selType = _chaosManager.SelectedObstacleType;
                if (selType != _lastObstacleType)
                {
                    _lastObstacleType = selType;
                    int clusterCost = (int)_chaosManager.GetObstacleCost(0);
                    int barrierCost = (int)_chaosManager.GetObstacleCost(1);
                    int terrainCost = (int)_chaosManager.GetObstacleCost(2);

                    if (selType < 0)
                    {
                        _obstacleSelString = string.Concat("[Z]Cluster(", clusterCost.ToString(),
                            ") [X]Wall(", barrierCost.ToString(),
                            ") [C]Slow(", terrainCost.ToString(), ")");
                    }
                    else if (selType == 0)
                    {
                        _obstacleSelString = string.Concat("[Z]CLUSTER  [X]Wall  [C]Slow | [V]Cancel");
                    }
                    else if (selType == 1)
                    {
                        _obstacleSelString = string.Concat("[Z]Cluster  [X]WALL  [C]Slow | [V]Cancel");
                    }
                    else
                    {
                        _obstacleSelString = string.Concat("[Z]Cluster  [X]Wall  [C]SLOW | [V]Cancel");
                    }
                }

                GUIStyle obsStyle = selType >= 0 ? _obstacleActiveStyle : _obstacleLabelStyle;
                GUI.Label(new Rect(x, y, panelWidth, lineH), _obstacleSelString, obsStyle);
                y += lineH;

                // Obstacle cooldown
                float obsCooldown = _chaosManager.ObstacleCooldownRemaining;
                int obsCooldownSec = (int)obsCooldown;
                if (obsCooldownSec > 0)
                {
                    if (obsCooldownSec != _lastObsCooldownSec)
                    {
                        _lastObsCooldownSec = obsCooldownSec;
                        _obstacleCooldownString = string.Concat("Obstacle: ", obsCooldownSec.ToString(), "s");
                    }
                    GUI.Label(new Rect(x, y, panelWidth, lineH), _obstacleCooldownString, _labelStyle);
                    y += lineH;
                }
                else
                {
                    _lastObsCooldownSec = -1;
                }

                // Active obstacle count
                int obsCount = _chaosManager.ActiveObstacleCount;
                if (obsCount != _lastObsCount)
                {
                    _lastObsCount = obsCount;
                    int maxObs = _chaosManager.MaxActiveObstacles;
                    _obstacleCountString = string.Concat("Obstacles: ", obsCount.ToString(), "/", maxObs.ToString());
                }
                if (obsCount > 0 && _obstacleCountString != null)
                {
                    GUI.Label(new Rect(x, y, panelWidth, lineH), _obstacleCountString, _obstacleLabelStyle);
                    y += lineH;
                }

                y += 4;
            }

            // ===== SYSTEM 2A: MAZE PRESSURE + OUTPOST =====

            if (_mazePressure != null)
            {
                // Pressure label
                GUI.Label(new Rect(x, y, panelWidth, lineH), "Maze Pressure", _obstacleLabelStyle);
                y += lineH;

                // Pressure bar
                float pressure = _mazePressure.SmoothedPressure;
                float barWidth = 200f;
                float barHeight = 14f;

                // Background
                GUI.color = new Color(0.2f, 0.2f, 0.2f, 0.7f);
                GUI.DrawTexture(new Rect(x, y, barWidth, barHeight), Texture2D.whiteTexture);

                // Fill color based on pressure level
                if (pressure >= 0.65f)
                    GUI.color = new Color(0.9f, 0.2f, 0.2f);
                else if (pressure >= 0.4f)
                    GUI.color = new Color(0.9f, 0.8f, 0.2f);
                else
                    GUI.color = new Color(0.2f, 0.8f, 0.3f);

                GUI.DrawTexture(new Rect(x, y, barWidth * pressure, barHeight), Texture2D.whiteTexture);

                // Threshold marker at 0.65
                float thresholdX = x + barWidth * 0.65f;
                GUI.color = new Color(1.0f, 1.0f, 0.3f, 0.8f);
                GUI.DrawTexture(new Rect(thresholdX - 1f, y, 2f, barHeight), Texture2D.whiteTexture);

                GUI.color = Color.white;

                // Percentage text
                int pressurePct = (int)(pressure * 100f);
                if (pressurePct != _lastPressurePercent)
                {
                    _lastPressurePercent = pressurePct;
                    _pressureString = string.Concat(pressurePct.ToString(), "%");
                }
                if (_pressureString != null)
                {
                    GUIStyle pctStyle = pressure >= 0.65f ? _pressureAlertStyle : _labelStyle;
                    GUI.Label(new Rect(x + barWidth + 8f, y - 2f, 60f, lineH), _pressureString, pctStyle);
                }

                y += barHeight + 4;

                // Outpost status
                if (_outpost != null && _outpost.State != OutpostState.None)
                {
                    OutpostState oState = _outpost.State;
                    int built = _outpost.BuiltCount;

                    if (oState != _lastOutpostState || built != _lastOutpostBuilt)
                    {
                        _lastOutpostState = oState;
                        _lastOutpostBuilt = built;

                        if (oState == OutpostState.Constructing)
                            _outpostStatusString = string.Concat("Outpost: Building ", built.ToString(), "/26");
                        else
                            _outpostStatusString = "Outpost: ACTIVE";
                    }

                    if (_outpostStatusString != null)
                    {
                        if (oState == OutpostState.Constructing)
                        {
                            // Flash during construction
                            bool flash = (Mathf.Sin(Time.time * 6f * Mathf.PI) > 0f);
                            if (flash)
                            {
                                GUI.Label(new Rect(x, y, panelWidth, lineH), _outpostStatusString, _adaptYellowStyle);
                            }
                        }
                        else
                        {
                            GUI.Label(new Rect(x, y, panelWidth, lineH), _outpostStatusString, _outpostActiveStyle);
                        }
                        y += lineH;
                    }
                }
                else
                {
                    _lastOutpostState = OutpostState.None;
                    _lastOutpostBuilt = -1;
                }

                // Demolition units (System 2B)
                if (_demolitionManager != null)
                {
                    int demoActive = _demolitionManager.ActiveUnitCount;
                    if (demoActive != _lastDemoCount)
                    {
                        _lastDemoCount = demoActive;
                        _demolitionString = string.Concat("Demolition: ", demoActive.ToString(), "/3 active");
                    }
                    if (demoActive > 0 && _demolitionString != null)
                    {
                        GUI.Label(new Rect(x, y, panelWidth, lineH), _demolitionString, _obstacleActiveStyle);
                        y += lineH;
                    }
                }

                y += 4;
            }

            // ===== SPRINT 3: COLONY ADAPTATION =====

            if (_colonyAdaptation != null)
            {
                int phase = _colonyAdaptation.CurrentPhase;
                if (phase != _lastAdaptPhase)
                {
                    _lastAdaptPhase = phase;
                    if (phase == 0)
                        _adaptPhaseString = string.Concat("Colony: Normal (", _colonyAdaptation.QuakeCount.ToString(), " quakes)");
                    else if (phase == 1)
                        _adaptPhaseString = string.Concat("Colony: Adapting (", _colonyAdaptation.QuakeCount.ToString(), " quakes)");
                    else
                        _adaptPhaseString = string.Concat("Colony: Evolved (", _colonyAdaptation.QuakeCount.ToString(), " quakes)");
                }

                GUIStyle phaseStyle;
                if (phase == 0)
                    phaseStyle = _labelStyle;
                else if (phase == 1)
                    phaseStyle = _adaptYellowStyle;
                else
                    phaseStyle = _adaptRedStyle;

                GUI.Label(new Rect(x, y, panelWidth, lineH), _adaptPhaseString, phaseStyle);
                y += lineH;

                // Emergency rebuild indicator
                if (_colonyAdaptation.IsEmergencyActive)
                {
                    int emergSec = (int)_colonyAdaptation.EmergencyTimeRemaining;
                    if (emergSec != _lastEmergencySec)
                    {
                        _lastEmergencySec = emergSec;
                        _adaptEmergencyString = string.Concat("EMERGENCY REBUILD [", emergSec.ToString(), "s]");
                    }

                    // Flash effect: toggle visibility at ~3Hz
                    bool flash = (Mathf.Sin(Time.time * 6f * Mathf.PI) > 0f);
                    if (flash)
                    {
                        GUI.Label(new Rect(x, y, panelWidth, lineH), _adaptEmergencyString, _adaptRedStyle);
                    }
                    y += lineH;
                }
                else
                {
                    _lastEmergencySec = -1;
                }

                y += 4;
            }

            // ===== SPRINT 2A: RPM & STABILITY =====

            if (_metricsCollector != null)
            {
                // RPM
                int rpmInt = (int)_metricsCollector.CurrentRPM;
                if (rpmInt != _lastRpmInt)
                {
                    _lastRpmInt = rpmInt;
                    _rpmString = string.Concat("RPM: ", rpmInt.ToString());
                }

                GUIStyle rpmStyle = rpmInt > 20 ? _greenLabelStyle : _labelStyle;
                GUI.Label(new Rect(x, y, panelWidth, lineH), _rpmString, rpmStyle);
                y += lineH;

                // Stability
                int stabPct = (int)(_metricsCollector.StabilityIndex * 100f);
                if (stabPct != _lastStabilityPct)
                {
                    _lastStabilityPct = stabPct;
                    _stabilityString = string.Concat("Stability: ", stabPct.ToString(), "%");
                }

                GUIStyle stabStyle = stabPct < 60 ? _redLabelStyle : _labelStyle;
                GUI.Label(new Rect(x, y, panelWidth, lineH), _stabilityString, stabStyle);
                y += lineH + 4;
            }

            // ===== MATCH RESULT =====

            if (_matchManager.HasMatchEnded() && !_resultBuilt)
            {
                float timeLeft = _matchManager.GetTimeRemaining();
                bool playerWon = (timeLeft <= 0f);
                _resultString = playerWon ? "YOU WIN!" : "COLONY WINS!";
                _resultBuilt = true;
            }

            if (_resultBuilt)
            {
                GUI.Label(new Rect(x, y, panelWidth, lineH + 8), _resultString, _resultStyle);
            }
        }

        // ===== STYLE INIT =====

        private void InitStyles()
        {
            if (_stylesInitialized) return;

            _labelStyle = new GUIStyle(GUI.skin.label);
            _labelStyle.fontSize = FontSize;
            _labelStyle.normal.textColor = Color.white;

            _headerStyle = new GUIStyle(GUI.skin.label);
            _headerStyle.fontSize = FontSize + 4;
            _headerStyle.fontStyle = FontStyle.Bold;
            _headerStyle.normal.textColor = new Color(1.0f, 0.8f, 0.3f);

            _resultStyle = new GUIStyle(GUI.skin.label);
            _resultStyle.fontSize = FontSize + 8;
            _resultStyle.fontStyle = FontStyle.Bold;
            _resultStyle.normal.textColor = new Color(1.0f, 1.0f, 0.2f);
            _resultStyle.alignment = TextAnchor.MiddleCenter;

            // Sprint 2A: color hint styles
            _redLabelStyle = new GUIStyle(GUI.skin.label);
            _redLabelStyle.fontSize = FontSize;
            _redLabelStyle.normal.textColor = new Color(1.0f, 0.3f, 0.3f);

            _greenLabelStyle = new GUIStyle(GUI.skin.label);
            _greenLabelStyle.fontSize = FontSize;
            _greenLabelStyle.normal.textColor = new Color(0.3f, 1.0f, 0.3f);

            // Sprint 2B: earthquake styles
            _earthquakeActiveStyle = new GUIStyle(GUI.skin.label);
            _earthquakeActiveStyle.fontSize = FontSize;
            _earthquakeActiveStyle.fontStyle = FontStyle.Bold;
            _earthquakeActiveStyle.normal.textColor = new Color(1.0f, 0.2f, 0.2f);

            _earthquakeReadyStyle = new GUIStyle(GUI.skin.label);
            _earthquakeReadyStyle.fontSize = FontSize;
            _earthquakeReadyStyle.normal.textColor = new Color(0.3f, 1.0f, 0.6f);

            // Sprint 2B-2: debris style (orange)
            _debrisStyle = new GUIStyle(GUI.skin.label);
            _debrisStyle.fontSize = FontSize;
            _debrisStyle.normal.textColor = new Color(1.0f, 0.6f, 0.2f);

            // Sprint 3: adaptation styles
            _adaptYellowStyle = new GUIStyle(GUI.skin.label);
            _adaptYellowStyle.fontSize = FontSize;
            _adaptYellowStyle.fontStyle = FontStyle.Bold;
            _adaptYellowStyle.normal.textColor = new Color(1.0f, 0.9f, 0.2f);

            _adaptRedStyle = new GUIStyle(GUI.skin.label);
            _adaptRedStyle.fontSize = FontSize;
            _adaptRedStyle.fontStyle = FontStyle.Bold;
            _adaptRedStyle.normal.textColor = new Color(1.0f, 0.2f, 0.2f);

            // Obstacle styles
            _obstacleLabelStyle = new GUIStyle(GUI.skin.label);
            _obstacleLabelStyle.fontSize = FontSize;
            _obstacleLabelStyle.normal.textColor = new Color(0.8f, 0.7f, 0.9f);

            _obstacleActiveStyle = new GUIStyle(GUI.skin.label);
            _obstacleActiveStyle.fontSize = FontSize;
            _obstacleActiveStyle.fontStyle = FontStyle.Bold;
            _obstacleActiveStyle.normal.textColor = new Color(0.4f, 1.0f, 0.4f);

            // System 2A: outpost + pressure styles
            _outpostActiveStyle = new GUIStyle(GUI.skin.label);
            _outpostActiveStyle.fontSize = FontSize;
            _outpostActiveStyle.fontStyle = FontStyle.Bold;
            _outpostActiveStyle.normal.textColor = new Color(0.4f, 0.8f, 1.0f);

            _pressureAlertStyle = new GUIStyle(GUI.skin.label);
            _pressureAlertStyle.fontSize = FontSize;
            _pressureAlertStyle.fontStyle = FontStyle.Bold;
            _pressureAlertStyle.normal.textColor = new Color(0.9f, 0.2f, 0.2f);

            _stylesInitialized = true;
        }
    }
}
