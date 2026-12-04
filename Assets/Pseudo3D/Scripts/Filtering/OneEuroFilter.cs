using UnityEngine;

namespace Pseudo3D.Filtering
{
    /// <summary>
    /// One Euro Filter（Casiez et al. 2012）の Vector3 版。
    /// カットオフ周波数は速度の大きさから決める（成分ごとではなく、3軸で同じ）。
    /// </summary>
    public class OneEuroFilterVector3
    {
        public float MinCutoffHz = 1f;
        public float Beta = 0.5f;
        public float DCutoffHz = 1f;

        bool initialized;
        Vector3 prevValue;
        Vector3 prevDeriv;

        public Vector3 Value => prevValue;
        /// <summary>平滑化した速度（単位/秒）。予測に使う。</summary>
        public Vector3 Derivative => prevDeriv;
        public bool Initialized => initialized;

        public void Reset()
        {
            initialized = false;
            prevDeriv = Vector3.zero;
        }

        public void Reset(Vector3 value)
        {
            initialized = true;
            prevValue = value;
            prevDeriv = Vector3.zero;
        }

        public Vector3 Filter(Vector3 value, float dtSec)
        {
            if (!initialized || dtSec <= 0f)
            {
                if (!initialized) Reset(value);
                return prevValue;
            }

            Vector3 rawDeriv = (value - prevValue) / dtSec;
            float aD = Alpha(DCutoffHz, dtSec);
            prevDeriv = Vector3.Lerp(prevDeriv, rawDeriv, aD);

            float cutoff = MinCutoffHz + Beta * prevDeriv.magnitude;
            float a = Alpha(cutoff, dtSec);
            prevValue = Vector3.Lerp(prevValue, value, a);
            return prevValue;
        }

        static float Alpha(float cutoffHz, float dtSec)
        {
            float tau = 1f / (2f * Mathf.PI * Mathf.Max(1e-4f, cutoffHz));
            return 1f / (1f + tau / dtSec);
        }
    }
}
