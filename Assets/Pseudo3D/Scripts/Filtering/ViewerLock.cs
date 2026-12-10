using UnityEngine;

namespace Pseudo3D.Filtering
{
    /// <summary>
    /// 追跡中の鑑賞者に「ロック」して、別の人（後ろから覗いた人など）の顔にトラッキングを取られないようにする。
    ///
    /// - 遠すぎる顔（maxViewerDistanceM より遠い）は無視する。
    /// - ロック中の鑑賞者の最後の位置から viewerSwitchDistanceM 以上離れた顔は「別の人」とみなして無視する。
    /// - ロック中の鑑賞者を viewerSwitchDelaySec 見なければロックを外し、次に来た顔に乗り換える（交代できるように）。
    ///
    /// ARCore は同時に 1 顔しか返さないので、ARCore が別の人に切り替えたときは、その間は「見失い」として扱われ、
    /// FallbackController がその場で視点を保持する。
    /// </summary>
    public sealed class ViewerLock
    {
        public enum Result { Accept, TooFar, OtherPerson }

        double lastSeenSec = double.NegativeInfinity;

        public bool HasLock { get; private set; }
        public Vector3 LockedPositionM { get; private set; }
        public int IgnoredOtherCount { get; private set; }
        public int IgnoredFarCount { get; private set; }
        public Result LastResult { get; private set; } = Result.Accept;

        public float SecondsSinceSeen(double now) => HasLock ? (float)(now - lastSeenSec) : float.PositiveInfinity;

        public Result Evaluate(Vector3 rawM, double now, EyePoseFilterSettings s)
        {
            if (s.maxViewerDistanceM > 0f && rawM.z > s.maxViewerDistanceM)
            {
                IgnoredFarCount++;
                return LastResult = Result.TooFar;
            }

            bool locked = HasLock && now - lastSeenSec < s.viewerSwitchDelaySec;
            if (locked && Vector3.Distance(rawM, LockedPositionM) > s.viewerSwitchDistanceM)
            {
                IgnoredOtherCount++;
                return LastResult = Result.OtherPerson;
            }

            HasLock = true;
            LockedPositionM = rawM;
            lastSeenSec = now;
            return LastResult = Result.Accept;
        }

        public void Clear()
        {
            HasLock = false;
            lastSeenSec = double.NegativeInfinity;
        }
    }
}
