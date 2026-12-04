using UnityEngine;

namespace Pseudo3D.Tracking
{
    /// <summary>
    /// 鑑賞者の目の位置を返すトラッカー。実装（ARCore / MediaPipe / Mock）は差し替え可能。
    ///
    /// 座標系（画面座標系）: 原点＝画面中心、+X 画面右、+Y 画面上、+Z 画面から鑑賞者側。単位はメートル。
    /// </summary>
    public interface IHeadTracker
    {
        bool IsTracking { get; }

        /// <summary>画面中心を原点とした目の位置（m）。</summary>
        Vector3 EyePositionScreenSpace { get; }

        /// <summary>
        /// そのカメラフレームの撮影時刻（秒）。
        /// 時計は <see cref="Time.realtimeSinceStartupAsDouble"/> に揃えること（実装側で変換する）。
        /// 新しいサンプルが来たかどうかの判定にも使う。
        /// </summary>
        double TimestampSec { get; }

        /// <summary>0〜1。</summary>
        float Confidence { get; }
    }

    /// <summary>デバッグ用の目の選択（既定は両目の中点）。</summary>
    public enum EyeSelection
    {
        Center,
        Left,
        Right,
    }

    public static class HeadTrackerUtil
    {
        /// <summary>
        /// Inspector では interface を直接シリアライズできないので、MonoBehaviour として受けてキャストする。
        /// </summary>
        public static IHeadTracker Resolve(MonoBehaviour source, Object context)
        {
            if (source == null) return null;
            if (source is IHeadTracker tracker) return tracker;
            Debug.LogError($"{source.name} ({source.GetType().Name}) は IHeadTracker を実装していません", context);
            return null;
        }
    }
}
