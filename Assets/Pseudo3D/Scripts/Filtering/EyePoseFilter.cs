using Pseudo3D.Tracking;
using UnityEngine;

namespace Pseudo3D.Filtering
{
    /// <summary>
    /// 生のトラッカー出力に「鑑賞者のロック → 外れ値除去 → One Euro Filter → 予測」をかけて、自身も IHeadTracker として公開する。
    /// 鑑賞者のロック（ViewerLock）は、後ろから覗いた人などの顔に乗り換えないためのもの。見失っても一定時間は保つ。
    /// カメラ（約20〜30fps）と描画（60〜90fps）の差は、サンプルを受け取ってからの経過時間ぶん速度で外挿して埋め、
    /// さらに描画フレームごとの指数平滑で、サンプルが届くたびの段差をならす。
    /// カメラの遅れ（撮影から受け取りまで）は maxLatencyCompensationSec まで先読みで取り戻す。
    ///
    /// 実行順: トラッカーの Update → 本クラスの LateUpdate(-100) → OffAxisCamera の LateUpdate(+100)
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class EyePoseFilter : MonoBehaviour, IHeadTracker, ITrackDiscontinuity
    {
        [Tooltip("入力元（IHeadTracker を実装した MonoBehaviour）")]
        [SerializeField] MonoBehaviour source;
        [SerializeField] EyePoseFilterSettings settings;

        readonly OneEuroFilterVector3 filter = new OneEuroFilterVector3();
        readonly ViewerLock viewerLock = new ViewerLock();
        IHeadTracker sourceTracker;
        double lastSeenSampleSec = double.NegativeInfinity; // 最後に評価したサンプルの撮影時刻（捨てたものも含む）
        double filteredSampleSec;                           // 最後にフィルタへ入れたサンプルの撮影時刻
        double lastAcceptedArrivalSec;                      // そのサンプルを受け取った現在時刻
        float sampleAgeAtArrivalSec;                        // そのサンプルの受け取り時点での古さ（撮影からの経過）
        Vector3 smoothedOutputM;
        bool hasSmoothedOutput;
        Vector3 lastRawM;
        int consecutiveRejects;

        public bool IsTracking { get; private set; }
        public Vector3 EyePositionScreenSpace { get; private set; }
        public double TimestampSec { get; private set; }
        public float Confidence { get; private set; }

        public EyePoseFilterSettings Settings => settings;
        public IHeadTracker Source => sourceTracker;
        public int RejectedSampleCount { get; private set; }
        public ViewerLock ViewerLock => viewerLock;
        /// <summary>追跡中に作り直した（出力が跳んだ）回数。FallbackController がこれを見て補間する。</summary>
        public int DiscontinuityCount { get; private set; }

        /// <summary>入力元を差し替える（デバッグ画面でのトラッキング方式切替用）。</summary>
        public void SetSource(MonoBehaviour newSource)
        {
            source = newSource;
            sourceTracker = HeadTrackerUtil.Resolve(source, this);
            lastSeenSampleSec = double.NegativeInfinity;
            viewerLock.Clear();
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
                // 別の人・遠すぎる顔は捨てる（フィルタにも入れない。続けば見失い扱いになり、Fallback が視点を保持する）
                if (viewerLock.Evaluate(rawM, now, settings) == ViewerLock.Result.Accept)
                {
                    if (!filter.Initialized) Restart(rawM, sampleSec, now); // 初回 / 見失い明け
                    else AcceptOrReject(rawM, sampleSec, now);
                }
            }

            // 新しいサンプルが途絶えたら見失い扱い（次の新サンプルで再開）
            if (!filter.Initialized || now - lastAcceptedArrivalSec > settings.staleTimeoutSec)
            {
                MarkLost();
                return;
            }

            // 先読み量 = 取り戻す遅れ（サンプルごとに一定）＋受け取ってからの経過（連続的に増える）＋表示までの遅延。
            // 撮影からの経過そのままを使うと、カメラの遅れ（約 0.2 秒）が上限に掛かって外挿が止まり、サンプルの間で静止してカクつく
            float latencyCompSec = Mathf.Clamp(sampleAgeAtArrivalSec, 0f, settings.maxLatencyCompensationSec);
            float aheadSec = latencyCompSec + (float)(now - lastAcceptedArrivalSec) + settings.predictionSec;
            aheadSec = Mathf.Clamp(aheadSec, 0f, settings.maxExtrapolationSec);
            Vector3 targetM = filter.Value + filter.Derivative * aheadSec;

            if (!hasSmoothedOutput || settings.outputSmoothingSec <= 0f)
            {
                smoothedOutputM = targetM;
                hasSmoothedOutput = true;
            }
            else
            {
                float k = 1f - Mathf.Exp(-Time.unscaledDeltaTime / settings.outputSmoothingSec);
                smoothedOutputM = Vector3.Lerp(smoothedOutputM, targetM, k);
            }

            EyePositionScreenSpace = smoothedOutputM;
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
                // 跳んだ先が続いた → 本当に移動した（または別人）とみなして作り直す。
                // 出力が跳ぶので、FallbackController に知らせて補間させる
                DiscontinuityCount++;
                Restart(rawM, sampleSec, now);
                return;
            }

            float dtSec = (float)(sampleSec - filteredSampleSec);
            filter.Filter(rawM, Mathf.Max(1e-3f, dtSec));
            consecutiveRejects = 0;
            lastRawM = rawM;
            filteredSampleSec = sampleSec;
            lastAcceptedArrivalSec = now;
            sampleAgeAtArrivalSec = (float)(now - sampleSec);
        }

        void Restart(Vector3 rawM, double sampleSec, double now)
        {
            filter.Reset(rawM);
            consecutiveRejects = 0;
            lastRawM = rawM;
            filteredSampleSec = sampleSec;
            lastAcceptedArrivalSec = now;
            sampleAgeAtArrivalSec = (float)(now - sampleSec);
            hasSmoothedOutput = false;
        }

        void MarkLost()
        {
            IsTracking = false;
            Confidence = 0f;
            filter.Reset();
            hasSmoothedOutput = false;
        }
    }
}
