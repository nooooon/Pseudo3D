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
        [Tooltip("撮影時刻からの経過に加えて、さらに先読みする時間（秒）。表示までの遅延分")]
        public float predictionSec = 0.03f;
        [Tooltip("外挿の上限（秒）。これを超えて先は読まない")]
        public float maxExtrapolationSec = 0.15f;

        [Header("外れ値")]
        [Tooltip("1サンプルでこれ以上跳んだ値は捨てる（m）")]
        public float maxJumpM = 0.15f;
        [Tooltip("連続でこの回数捨てたら、跳んだ先を正として受け入れる")]
        public int maxConsecutiveRejects = 3;

        [Header("見失い")]
        [Tooltip("サンプルがこの時間（秒）来なければ見失いとみなす")]
        public float staleTimeoutSec = 0.3f;
    }
}
