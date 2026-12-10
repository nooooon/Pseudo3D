using UnityEngine;

namespace Pseudo3D.Filtering
{
    /// <summary>EyePoseFilter の調整用パラメータ。実行中にデバッグ画面から変更できる。</summary>
    [CreateAssetMenu(menuName = "Pseudo3D/Eye Pose Filter Settings", fileName = "EyePoseFilterSettings")]
    public class EyePoseFilterSettings : ScriptableObject
    {
        [Header("One Euro Filter")]
        [Tooltip("静止時のカットオフ（Hz）。小さいほど静止時のブレが減るが遅れる")]
        public float minCutoffHz = 1.0f;
        [Tooltip("速度に応じてカットオフを上げる係数（(m/s) あたり Hz）。大きいほど速い動きの遅れが減る")]
        public float beta = 3.0f;
        [Tooltip("速度の平滑化のカットオフ（Hz）")]
        public float dCutoffHz = 1.0f;

        [Header("予測")]
        [Tooltip("撮影から受け取るまでの遅れのうち、速度で先読みして取り戻す上限（秒）。" +
                 "ARCore は約 0.2 秒遅れるが、全部取り戻すとノイズが大きく増えるので一部だけにする")]
        public float maxLatencyCompensationSec = 0.05f;
        [Tooltip("さらに先読みする時間（秒）。描画から表示までの遅延分")]
        public float predictionSec = 0.03f;
        [Tooltip("外挿の上限（秒）。上の 2 つ＋カメラのフレーム間隔より大きくしておくこと（小さいとサンプルの間で止まり、カクつく）")]
        public float maxExtrapolationSec = 0.15f;

        [Header("出力の平滑化")]
        [Tooltip("描画フレームごとに掛ける指数平滑の時定数（秒）。カメラ（約 20〜30Hz）のサンプルが届くたびの小さな段差をならす。0 で無効")]
        public float outputSmoothingSec = 0.03f;

        [Header("外れ値")]
        [Tooltip("1サンプルでこれ以上跳んだ値は捨てる（m）")]
        public float maxJumpM = 0.15f;
        [Tooltip("連続でこの回数捨てたら、跳んだ先を正として受け入れる")]
        public int maxConsecutiveRejects = 3;

        [Header("鑑賞者のロック（別の人に取られないように）")]
        [Tooltip("これより遠い顔は無視する（m）。鑑賞距離は 60〜100cm。0 で無効")]
        public float maxViewerDistanceM = 1.3f;
        [Tooltip("ロック中の鑑賞者の位置からこれ以上離れた顔は別の人とみなして無視する（m）")]
        public float viewerSwitchDistanceM = 0.15f;
        [Tooltip("ロック中の鑑賞者をこの時間（秒）見なければロックを外し、別の人に乗り換える")]
        public float viewerSwitchDelaySec = 2.0f;

        [Header("見失い")]
        [Tooltip("サンプルがこの時間（秒）来なければ見失いとみなす")]
        public float staleTimeoutSec = 0.3f;
    }
}
