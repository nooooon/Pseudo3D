using UnityEngine;

namespace Pseudo3D
{
    /// <summary>
    /// 起動時の共通設定（シーンに置かなくても動く）。
    /// Android は targetFrameRate の既定が 30 で、90Hz 画面だと 22.5fps に落ちるため明示する。
    /// また 90Hz 固定の画面（K11 Plus）で 60 を指定すると、割り切れないため 45fps に落とされる。
    /// そこで「MinFrameRate 以上で、リフレッシュレートを割り切れる最小の値」を選ぶ（90Hz → 90, 60Hz → 60, 120Hz → 60）。
    /// </summary>
    public static class AppBootstrap
    {
        public const int MinFrameRate = 60;

        public static int TargetFrameRate { get; private set; } = MinFrameRate;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Init()
        {
            double refreshHz = MaxSupportedRefreshHz();
            TargetFrameRate = ChooseFrameRate(refreshHz);
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = TargetFrameRate;
            Debug.Log($"[AppBootstrap] maxRefresh={refreshHz:F1}Hz current={Screen.currentResolution.refreshRateRatio.value:F1}Hz targetFrameRate={TargetFrameRate}");
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
        }

        /// <summary>
        /// 現在値（currentResolution）は、起動直後に OS がアプリへ掛けた上限（例: 既定 30fps に合わせた 45Hz）を返すことがあるので、
        /// 画面がサポートするモードの最大値を使う。
        /// </summary>
        static double MaxSupportedRefreshHz()
        {
            double max = Screen.currentResolution.refreshRateRatio.value;
            foreach (var r in Screen.resolutions)
            {
                max = System.Math.Max(max, r.refreshRateRatio.value);
            }
            return max;
        }

        static int ChooseFrameRate(double refreshHz)
        {
            int hz = (int)System.Math.Round(refreshHz);
            if (hz <= 0) return MinFrameRate;
            for (int div = hz / MinFrameRate; div >= 1; div--)
            {
                if (hz % div == 0 && hz / div >= MinFrameRate) return hz / div;
            }
            return hz;
        }
    }
}
