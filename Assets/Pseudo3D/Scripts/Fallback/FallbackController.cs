using Pseudo3D.Calibration;
using Pseudo3D.Tracking;
using UnityEngine;

namespace Pseudo3D.Fallback
{
    /// <summary>
    /// 顔を見失ったときの挙動（フェイルセーフ）。入力の IHeadTracker（通常は EyePoseFilter）を受けて、
    /// 常に何かしらの視点を返す IHeadTracker として OffAxisCamera に渡す。
    ///
    ///   追跡中   : 入力をそのまま返す（再検出の直後と、入力が追跡中に跳んだとき（ITrackDiscontinuity）は、距離に応じた時間をかけて移る）
    ///   惰性     : 見失った直後 coastSec は、直前の動きの勢いのまま減速する
    ///   保持     : 見失ってから holdSec まではその場に留まる（一瞬の検出漏れで既定視点へ動き出さない）
    ///   戻り     : 既定視点（DeviceCalibration.defaultEyePosM）へなめらかに戻す
    ///   アトラクト: 誰もいない状態が attractDelaySec 続いたら、仮想の視点を 8 の字にゆっくり揺らして立体感を見せる
    ///
    /// 視点が急に止まったり跳んだりしないよう、位置と速度を連続に保つ（SmoothDamp）。
    /// 実行順: EyePoseFilter（-100）→ 本クラス（-50）→ OffAxisCamera（+100）
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class FallbackController : MonoBehaviour, IHeadTracker
    {
        public enum State { Tracking, Coasting, Holding, Returning, Attract }

        [Tooltip("入力元（通常は EyePoseFilter）")]
        [SerializeField] MonoBehaviour source;
        [SerializeField] DeviceCalibration calibration;
        [SerializeField] FallbackSettings settings;
        [SerializeField] bool logStateChanges = true;

        IHeadTracker sourceTracker;
        ITrackDiscontinuity sourceDiscontinuity;
        int lastDiscontinuityCount;
        Vector3 output;
        Vector3 velocity;          // 出力の速度（m/s）。追跡中は推定、見失い中は SmoothDamp が更新する
        Vector3 follower;          // 再検出のブレンドで使う、トラッカーの値を追いかける点
        Vector3 followerVelocity;
        float reacquireWeight = 1f;
        float reacquireDurationSec;
        double lostSinceSec;
        bool initialized;

        State currentState = State.Returning;
        public State CurrentState
        {
            get => currentState;
            private set
            {
                if (currentState == value) return;
                currentState = value;
                if (logStateChanges) Debug.Log($"[Fallback] {value}");
            }
        }
        public float SecondsInLostState => CurrentState == State.Tracking ? 0f : (float)(Time.realtimeSinceStartupAsDouble - lostSinceSec);
        public FallbackSettings Settings => settings;

        public bool IsTracking => initialized;
        public Vector3 EyePositionScreenSpace => output;
        public double TimestampSec { get; private set; }
        public float Confidence { get; private set; }

        Vector3 DefaultEye => calibration != null ? calibration.defaultEyePosM : new Vector3(0f, 0f, 0.7f);

        void Awake()
        {
            sourceTracker = HeadTrackerUtil.Resolve(source, this);
            sourceDiscontinuity = source as ITrackDiscontinuity;
            if (sourceDiscontinuity != null) lastDiscontinuityCount = sourceDiscontinuity.DiscontinuityCount;
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<FallbackSettings>();
                Debug.LogWarning("FallbackSettings が未設定なので既定値を使います", this);
            }
        }

        void LateUpdate()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            float dt = Mathf.Max(1e-4f, Time.unscaledDeltaTime);

            if (!initialized)
            {
                // 起動直後は誰もいない扱い（既定視点から始め、しばらくしてアトラクトへ）
                output = follower = DefaultEye;
                velocity = Vector3.zero;
                lostSinceSec = now;
                CurrentState = State.Returning;
                initialized = true;
            }

            bool tracking = sourceTracker != null && sourceTracker.IsTracking;
            if (tracking) UpdateTracking(dt);
            else UpdateLost(now, dt);

            TimestampSec = now;
            Confidence = tracking ? sourceTracker.Confidence : 0f;
        }

        void UpdateTracking(float dt)
        {
            Vector3 target = sourceTracker.EyePositionScreenSpace;

            // 入力が追跡中のまま跳んだ（フィルタの作り直し）
            bool jumped = false;
            if (sourceDiscontinuity != null && sourceDiscontinuity.DiscontinuityCount != lastDiscontinuityCount)
            {
                lastDiscontinuityCount = sourceDiscontinuity.DiscontinuityCount;
                jumped = true;
            }

            if (CurrentState != State.Tracking || jumped)
            {
                // 再検出・跳び: 今の視点から、トラッカーの値へ移っていく
                CurrentState = State.Tracking;
                BeginBlend(target);
            }

            Vector3 prev = output;
            if (reacquireWeight < 1f)
            {
                reacquireWeight = reacquireDurationSec > 0f ? Mathf.Min(1f, reacquireWeight + dt / reacquireDurationSec) : 1f;
                // follower は速度を保ったままトラッカーの値へ寄っていき、最後は重みで完全に一致させる
                follower = Vector3.SmoothDamp(follower, target, ref followerVelocity, reacquireDurationSec * 0.3f, Mathf.Infinity, dt);
                float w = Mathf.SmoothStep(0f, 1f, reacquireWeight);
                output = Vector3.Lerp(follower, target, w);
            }
            else
            {
                output = target;
            }

            // 見失ったときに勢いを引き継げるよう、速度を推定しておく（ノイズを抑えるため軽く平滑化）
            Vector3 v = (output - prev) / dt;
            velocity = Vector3.Lerp(velocity, v, 0.3f);
        }

        void BeginBlend(Vector3 target)
        {
            reacquireWeight = 0f;
            follower = output;
            followerVelocity = velocity;
            // 移る時間は距離に比例させる（その場に留まっていた短い見失いなら、ほぼすぐ追跡に戻る）
            float distM = Vector3.Distance(output, target);
            reacquireDurationSec = Mathf.Clamp(distM / Mathf.Max(1e-3f, settings.reacquireSpeedMps),
                settings.reacquireMinSec, Mathf.Max(settings.reacquireMinSec, settings.reacquireMaxSec));
        }

        void UpdateLost(double now, float dt)
        {
            if (CurrentState == State.Tracking)
            {
                CurrentState = State.Coasting;
                lostSinceSec = now;
                velocity = Vector3.ClampMagnitude(velocity, settings.maxCoastSpeedMps);
            }

            float lostSec = (float)(now - lostSinceSec);

            if (CurrentState == State.Coasting)
            {
                if (lostSec < settings.coastSec)
                {
                    velocity *= Mathf.Exp(-dt / Mathf.Max(1e-3f, settings.coastDecaySec));
                    output += velocity * dt;
                    return;
                }
                CurrentState = State.Holding;
                velocity = Vector3.zero;
            }

            if (CurrentState == State.Holding)
            {
                if (lostSec < settings.holdSec) return;
                CurrentState = State.Returning;
            }

            Vector3 target = DefaultEye;
            if (lostSec >= settings.attractDelaySec)
            {
                CurrentState = State.Attract;
                float attractSec = lostSec - settings.attractDelaySec;
                float fade = settings.attractFadeInSec > 0f ? Mathf.SmoothStep(0f, 1f, attractSec / settings.attractFadeInSec) : 1f;
                float phase = 2f * Mathf.PI * attractSec / Mathf.Max(1f, settings.attractPeriodSec);
                target += new Vector3(
                    settings.attractAmplitudeM.x * Mathf.Sin(phase),
                    settings.attractAmplitudeM.y * Mathf.Sin(2f * phase),
                    0f) * fade;
            }

            output = Vector3.SmoothDamp(output, target, ref velocity, settings.returnSmoothTimeSec, Mathf.Infinity, dt);
        }
    }
}
