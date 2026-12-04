using Pseudo3D.Tracking;
using UnityEngine;

namespace Pseudo3D.Filtering
{
    /// <summary>
    /// 生のトラッカー出力に「外れ値除去 → One Euro Filter → 予測」をかけて、自身も IHeadTracker として公開する。
    /// カメラ（約30fps）と描画（60fps）の差は、撮影時刻から現在＋predictionSec までの外挿で埋める。
    ///
    /// 実行順: トラッカーの Update → 本クラスの LateUpdate(-100) → OffAxisCamera の LateUpdate(+100)
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class EyePoseFilter : MonoBehaviour, IHeadTracker
    {
        [Tooltip("入力元（IHeadTracker を実装した MonoBehaviour）")]
        [SerializeField] MonoBehaviour source;
        [SerializeField] EyePoseFilterSettings settings;

        readonly OneEuroFilterVector3 filter = new OneEuroFilterVector3();
        IHeadTracker sourceTracker;
        double lastSeenSampleSec = double.NegativeInfinity; // 最後に評価したサンプルの撮影時刻（捨てたものも含む）
        double filteredSampleSec;                           // 最後にフィルタへ入れたサンプルの撮影時刻
        double lastAcceptedArrivalSec;                      // そのサンプルを受け取った現在時刻
        Vector3 lastRawM;
        int consecutiveRejects;

        public bool IsTracking { get; private set; }
        public Vector3 EyePositionScreenSpace { get; private set; }
        public double TimestampSec { get; private set; }
        public float Confidence { get; private set; }

        public EyePoseFilterSettings Settings => settings;
        public IHeadTracker Source => sourceTracker;
        public int RejectedSampleCount { get; private set; }

        /// <summary>入力元を差し替える（デバッグ画面でのトラッキング方式切替用）。</summary>
        public void SetSource(MonoBehaviour newSource)
        {
            source = newSource;
            sourceTracker = HeadTrackerUtil.Resolve(source, this);
            lastSeenSampleSec = double.NegativeInfinity;
            MarkLost();
        }

        void Awake()
        {
            sourceTracker = HeadTrackerUtil.Resolve(source, this);
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<EyePoseFilterSettings>();
                Debug.LogWarning("EyePoseFilterSettings が未設定なので既定値を使います", this);
            }
        }

        void LateUpdate()
        {
            double now = Time.realtimeSinceStartupAsDouble;

            if (sourceTracker == null || !sourceTracker.IsTracking)
            {
                MarkLost();
                return;
            }

            filter.MinCutoffHz = settings.minCutoffHz;
            filter.Beta = settings.beta;
            filter.DCutoffHz = settings.dCutoffHz;

            double sampleSec = sourceTracker.TimestampSec;
            if (sampleSec > lastSeenSampleSec)
            {
                lastSeenSampleSec = sampleSec;
                Vector3 rawM = sourceTracker.EyePositionScreenSpace;
                if (!filter.Initialized) Restart(rawM, sampleSec, now); // 初回 / 見失い明け
                else AcceptOrReject(rawM, sampleSec, now);
            }

            // 新しいサンプルが途絶えたら見失い扱い（次の新サンプルで再開）
            if (!filter.Initialized || now - lastAcceptedArrivalSec > settings.staleTimeoutSec)
            {
                MarkLost();
                return;
            }

            float aheadSec = (float)(now - filteredSampleSec) + settings.predictionSec;
            aheadSec = Mathf.Clamp(aheadSec, 0f, settings.maxExtrapolationSec);

            EyePositionScreenSpace = filter.Value + filter.Derivative * aheadSec;
            TimestampSec = filteredSampleSec;
            Confidence = sourceTracker.Confidence;
            IsTracking = true;
        }

        void AcceptOrReject(Vector3 rawM, double sampleSec, double now)
        {
            float jumpM = Vector3.Distance(rawM, lastRawM);
            if (jumpM > settings.maxJumpM)
            {
                if (consecutiveRejects < settings.maxConsecutiveRejects)
                {
                    consecutiveRejects++;
                    RejectedSampleCount++;
                    return;
                }
                // 跳んだ先が続いた → 本当に移動した（または別人）とみなして作り直す
                Restart(rawM, sampleSec, now);
                return;
            }

            float dtSec = (float)(sampleSec - filteredSampleSec);
            filter.Filter(rawM, Mathf.Max(1e-3f, dtSec));
            consecutiveRejects = 0;
            lastRawM = rawM;
            filteredSampleSec = sampleSec;
            lastAcceptedArrivalSec = now;
        }

        void Restart(Vector3 rawM, double sampleSec, double now)
        {
            filter.Reset(rawM);
            consecutiveRejects = 0;
            lastRawM = rawM;
            filteredSampleSec = sampleSec;
            lastAcceptedArrivalSec = now;
        }

        void MarkLost()
        {
            IsTracking = false;
            Confidence = 0f;
            filter.Reset();
        }
    }
}
