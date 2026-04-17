// LinUCBArm.cs - Phase 2: LinUCB Meta-Controller
// Per-arm state with ridge regularization and Sherman-Morrison incremental update.
// All linear algebra is inline — no external dependencies, zero allocation after construction.

using System.Runtime.CompilerServices;

namespace NeuralArchitects
{
    /// <summary>
    /// Single arm of the LinUCB contextual bandit.
    /// Maintains A_inv (d x d), b (d), theta (d) for ridge regression.
    /// Uses Sherman-Morrison for O(d^2) incremental inverse updates.
    /// </summary>
    public class LinUCBArm
    {
        // ===== CONSTANTS =====

        /// <summary>
        /// Context dimension (6D: obstacleDensity, normalizedDistance, openSpaceRatio,
        /// verticalDistance, experienceCost, congestionIndex).
        /// </summary>
        public const int D = 6;

        // ===== STATE =====

        /// <summary>
        /// Inverse of the design matrix A. Flat array [D*D]. Initialized to (1/lambda)*I.
        /// </summary>
        private readonly float[] _aInv;

        /// <summary>
        /// Reward-weighted feature sum. Length D.
        /// </summary>
        private readonly float[] _b;

        /// <summary>
        /// Estimated parameter vector theta = A_inv * b. Length D.
        /// </summary>
        private readonly float[] _theta;

        /// <summary>
        /// Number of times this arm has been pulled.
        /// </summary>
        public int PullCount { get; private set; }

        /// <summary>
        /// Total reward accumulated by this arm.
        /// </summary>
        public float TotalReward { get; private set; }

        /// <summary>
        /// Name/label for debug display.
        /// </summary>
        public string Name { get; private set; }

        // ===== SCRATCH BUFFERS (zero-alloc after construction) =====

        private readonly float[] _tempVec;    // D
        private readonly float[] _tempVec2;   // D

        // ===== CONSTRUCTOR =====

        /// <summary>
        /// Create a new LinUCB arm with ridge regularization.
        /// A_inv is initialized to (1/lambda)*I for numerical stability.
        /// </summary>
        public LinUCBArm(string name, float ridgeLambda)
        {
            Name = name;

            _aInv = new float[D * D];
            _b = new float[D];
            _theta = new float[D];
            _tempVec = new float[D];
            _tempVec2 = new float[D];

            PullCount = 0;
            TotalReward = 0f;

            // Initialize A_inv = (1/lambda) * I
            float invLambda = 1.0f / ridgeLambda;
            for (int i = 0; i < D; i++)
            {
                _aInv[i * D + i] = invLambda;
            }
        }

        // ===== SCORE COMPUTATION =====

        /// <summary>
        /// Compute UCB score for this arm given a context vector.
        /// p_a = theta^T * x + alpha * sqrt(x^T * A_inv * x)
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float ComputeScore(float[] context, float alpha)
        {
            // theta = A_inv * b (recompute each time for numerical stability)
            MatVec(_aInv, _b, _theta);

            // exploitation = theta^T * x
            float exploitation = VecDot(_theta, context);

            // exploration = alpha * sqrt(x^T * A_inv * x)
            // First compute tempVec = A_inv * x
            MatVec(_aInv, context, _tempVec);

            // Then compute x^T * tempVec
            float xAx = VecDot(context, _tempVec);

            // Clamp to avoid sqrt of negative (numerical noise)
            if (xAx < 0f) xAx = 0f;

            float exploration = alpha * Sqrt(xAx);

            return exploitation + exploration;
        }

        // ===== UPDATE =====

        /// <summary>
        /// Update arm state after observing a reward for the given context.
        /// Uses Sherman-Morrison to update A_inv in O(d^2).
        /// </summary>
        public void Update(float[] context, float reward)
        {
            PullCount++;
            TotalReward += reward;

            // Update b: b += reward * x
            for (int i = 0; i < D; i++)
            {
                _b[i] += reward * context[i];
            }

            // Sherman-Morrison update of A_inv:
            // A_new = A + x * x^T
            // A_inv_new = A_inv - (A_inv * x * x^T * A_inv) / (1 + x^T * A_inv * x)

            // Step 1: tempVec = A_inv * x
            MatVec(_aInv, context, _tempVec);

            // Step 2: denominator = 1 + x^T * A_inv * x = 1 + x^T * tempVec
            float denom = 1.0f + VecDot(context, _tempVec);

            // Guard against division by zero
            if (denom < 1e-10f) denom = 1e-10f;

            float invDenom = 1.0f / denom;

            // Step 3: A_inv -= (tempVec * tempVec^T) / denom
            // This is a rank-1 update: A_inv[i,j] -= tempVec[i] * tempVec[j] * invDenom
            for (int i = 0; i < D; i++)
            {
                float ti = _tempVec[i] * invDenom;
                int row = i * D;
                for (int j = 0; j < D; j++)
                {
                    _aInv[row + j] -= ti * _tempVec[j];
                }
            }
        }

        // ===== RESET =====

        /// <summary>
        /// Reset all learned parameters to initial state.
        /// </summary>
        public void Reset(float ridgeLambda)
        {
            // Clear A_inv
            for (int i = 0; i < D * D; i++)
            {
                _aInv[i] = 0f;
            }

            // Re-initialize A_inv = (1/lambda)*I
            float invLambda = 1.0f / ridgeLambda;
            for (int i = 0; i < D; i++)
            {
                _aInv[i * D + i] = invLambda;
            }

            // Clear b
            for (int i = 0; i < D; i++)
            {
                _b[i] = 0f;
            }

            // Clear theta
            for (int i = 0; i < D; i++)
            {
                _theta[i] = 0f;
            }

            PullCount = 0;
            TotalReward = 0f;
        }

        // ===== DIAGNOSTICS =====

        /// <summary>
        /// Get the estimated theta vector (read-only copy into provided array).
        /// </summary>
        public void GetTheta(float[] output)
        {
            MatVec(_aInv, _b, _theta);
            for (int i = 0; i < D; i++)
            {
                output[i] = _theta[i];
            }
        }

        /// <summary>
        /// Get average reward per pull.
        /// </summary>
        public float AverageReward
        {
            get { return PullCount > 0 ? TotalReward / PullCount : 0f; }
        }

        // ===== INLINE LINEAR ALGEBRA =====

        /// <summary>
        /// Matrix-vector multiply: out = M * v. M is flat [D*D], v and out are [D].
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void MatVec(float[] mat, float[] vec, float[] result)
        {
            for (int i = 0; i < D; i++)
            {
                float sum = 0f;
                int row = i * D;
                for (int j = 0; j < D; j++)
                {
                    sum += mat[row + j] * vec[j];
                }
                result[i] = sum;
            }
        }

        /// <summary>
        /// Dot product of two D-dimensional vectors.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float VecDot(float[] a, float[] b)
        {
            float sum = 0f;
            for (int i = 0; i < D; i++)
            {
                sum += a[i] * b[i];
            }
            return sum;
        }

        /// <summary>
        /// Fast inverse square root approximation, then refined with Newton step.
        /// Falls back to safe value for very small inputs.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float Sqrt(float x)
        {
            if (x <= 0f) return 0f;

            // Use standard sqrt — Burst will optimize this in Job context.
            // For managed code, this is fine at d=6 scale.
            return (float)System.Math.Sqrt(x);
        }
    }
}
