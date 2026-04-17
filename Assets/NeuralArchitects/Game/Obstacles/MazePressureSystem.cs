// MazePressureSystem.cs — Maze Pressure Metric
// Computes maze pressure (0-1) from obstacle density, proximity to tower, and agent congestion.
// Alert state with hysteresis triggers outpost construction.
// Plain C# class (not MonoBehaviour). Zero per-frame allocations.

namespace NeuralArchitects
{
    /// <summary>
    /// Computes maze pressure metric from player obstacles and triggers alert state
    /// when pressure exceeds threshold. Uses hysteresis to prevent flickering.
    /// </summary>
    public class MazePressureSystem
    {
        // ===== CONSTANTS =====

        private const float WEIGHT_DENSITY = 0.4f;
        private const float WEIGHT_PROXIMITY = 0.3f;
        private const float WEIGHT_CONGESTION = 0.3f;

        private const float ALERT_ON_THRESHOLD = 0.65f;
        private const float ALERT_OFF_THRESHOLD = 0.325f;

        private const float RISE_RATE = 3.0f;
        private const float DECAY_RATE = 0.5f;

        /// <summary>Max radius for proximity scoring (grid half-width).</summary>
        private const float MAX_PROXIMITY_RADIUS = 32f;

        // ===== REFERENCES =====

        private readonly ObstacleManager _obstacleManager;
        private readonly TowerBuilder _towerBuilder;
        private readonly MetricsCollector _metrics;

        // ===== STATE =====

        private float _rawPressure;
        private float _smoothedPressure;
        private bool _isAlert;

        // ===== PRE-ALLOCATED BUFFERS =====

        private readonly GridCoord[] _originBuffer;

        // ===== CONSTRUCTOR =====

        /// <summary>
        /// Create a new maze pressure system.
        /// </summary>
        public MazePressureSystem(ObstacleManager obstacleManager, TowerBuilder towerBuilder,
            MetricsCollector metrics)
        {
            _obstacleManager = obstacleManager;
            _towerBuilder = towerBuilder;
            _metrics = metrics;

            _rawPressure = 0f;
            _smoothedPressure = 0f;
            _isAlert = false;

            // Pre-allocate buffer for obstacle origins (max 20)
            _originBuffer = new GridCoord[20];
        }

        // ===== PUBLIC ACCESSORS =====

        /// <summary>Current smoothed pressure value (0-1).</summary>
        public float SmoothedPressure { get { return _smoothedPressure; } }

        /// <summary>Current raw (unsmoothed) pressure value (0-1).</summary>
        public float RawPressure { get { return _rawPressure; } }

        /// <summary>Whether the alert state is active (pressure above threshold).</summary>
        public bool IsAlert { get { return _isAlert; } }

        // ===== TICK =====

        /// <summary>
        /// Update pressure metric and alert state. Call once per frame.
        /// </summary>
        public void Tick(float dt)
        {
            if (_obstacleManager == null) return;

            // ===== COMPUTE RAW PRESSURE =====

            // Source 1: Obstacle density (40%)
            float density = 0f;
            int maxObs = _obstacleManager.MaxObstacles;
            if (maxObs > 0)
            {
                density = (float)_obstacleManager.ActiveCount / maxObs;
            }

            // Source 2: Proximity to tower (30%)
            float proximity = 0f;
            int originCount;
            _obstacleManager.GetActiveObstacleOrigins(_originBuffer, out originCount);

            if (originCount > 0)
            {
                int towerCX = _towerBuilder.TowerCenterX;
                int towerCY = _towerBuilder.TowerCenterY;
                float totalProximity = 0f;

                for (int i = 0; i < originCount; i++)
                {
                    int dx = _originBuffer[i].X - towerCX;
                    int dy = _originBuffer[i].Y - towerCY;
                    float dist = (float)System.Math.Sqrt(dx * dx + dy * dy);
                    float score = 1f - dist / MAX_PROXIMITY_RADIUS;
                    if (score < 0f) score = 0f;
                    totalProximity += score;
                }

                proximity = totalProximity / originCount;
            }

            // Source 3: Agent congestion (30%)
            float congestion = 0f;
            if (_metrics != null)
            {
                congestion = _metrics.CongestionIndex;
            }

            // Weighted sum
            _rawPressure = density * WEIGHT_DENSITY
                         + proximity * WEIGHT_PROXIMITY
                         + congestion * WEIGHT_CONGESTION;

            if (_rawPressure > 1f) _rawPressure = 1f;
            if (_rawPressure < 0f) _rawPressure = 0f;

            // ===== SMOOTHING =====

            if (_rawPressure > _smoothedPressure)
            {
                // Fast rise
                float alpha = RISE_RATE * dt;
                if (alpha > 1f) alpha = 1f;
                _smoothedPressure += (_rawPressure - _smoothedPressure) * alpha;
            }
            else
            {
                // Slow decay
                float alpha = DECAY_RATE * dt;
                if (alpha > 1f) alpha = 1f;
                _smoothedPressure += (_rawPressure - _smoothedPressure) * alpha;
            }

            // ===== ALERT STATE (HYSTERESIS) =====

            if (!_isAlert && _smoothedPressure >= ALERT_ON_THRESHOLD)
            {
                _isAlert = true;
            }
            else if (_isAlert && _smoothedPressure < ALERT_OFF_THRESHOLD)
            {
                _isAlert = false;
            }
        }
    }
}
