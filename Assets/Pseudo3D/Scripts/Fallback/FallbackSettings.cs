using UnityEngine;

namespace Pseudo3D.Fallback
{
    /// <summary>FallbackController の調整用パラメータ。実行中にデバッグ画面から変更できる。</summary>
    [CreateAssetMenu(menuName = "Pseudo3D/Fallback Settings", fileName = "FallbackSettings")]
    public class FallbackSettings : ScriptableObject
    {
        [Header("見失った直後（惰性）")]
        [Tooltip("見失ってからこの時間（秒）は、直前の動きの勢いのまま減速させる（瞬きや一瞬の検出漏れで既定視点へ引っ張らない）")]
        public float coastSec = 0.3f;
        [Tooltip("惰性の減速の時定数（秒）")]
        public float coastDecaySec = 0.15f;
        [Tooltip("惰性の速さの上限（m/s）")]
        public float maxCoastSpeedMps = 0.4f;

        [Header("その場に留まる")]
        [Tooltip("見失ってからこの時間（秒）までは、既定視点へ戻し始めない。一瞬外れただけならその場から追跡に戻れる")]
        public float holdSec = 1.5f;

        [Header("既定視点へ戻す")]
        [Tooltip("既定視点へ戻るときの SmoothDamp の時定数（秒）。おおよそこの 2〜3 倍で落ち着く")]
        public float returnSmoothTimeSec = 0.5f;

        [Header("アトラクトモード（誰もいないとき）")]
        [Tooltip("見失ってからこの時間（秒）でアトラクトモードに入る")]
        public float attractDelaySec = 5f;
        [Tooltip("揺れの大きさを 0 から最大にするまでの時間（秒）")]
        public float attractFadeInSec = 3f;
        [Tooltip("仮想の視点が揺れる幅（m）。x: 左右, y: 上下")]
        public Vector2 attractAmplitudeM = new Vector2(0.10f, 0.03f);
        [Tooltip("左右に 1 往復する時間（秒）。上下はその倍の速さで 8 の字を描く")]
        public float attractPeriodSec = 12f;

        [Header("再検出")]
        [Tooltip("再び顔を検出したとき、トラッカーの値へ移る速さ（m/s）。移る時間 = 距離 / この速さ（下の上下限で制限）")]
        public float reacquireSpeedMps = 0.5f;
        [Tooltip("移る時間の下限（秒）。急に跳んで見えないよう少しだけならす")]
        public float reacquireMinSec = 0.08f;
        [Tooltip("移る時間の上限（秒）。既定視点やアトラクトから遠くに戻るとき")]
        public float reacquireMaxSec = 0.6f;
    }
}
