using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Pseudo3D.Tracking
{
    /// <summary>
    /// エディタ用のダミートラッカー。マウス・キーで目の位置を動かす。
    /// 実カメラを模して、サンプリング周期・遅延・ノイズを付けられる（フィルタの調整用）。
    ///
    /// 操作:
    ///   マウス移動      … 目の X/Y（ゲームビュー中央が画面中心）
    ///   ホイール / W・S … 目の Z（画面からの距離）
    ///   矢印キー        … 目の X/Y を少しずつ動かす（マウス追従を止めたいとき用。M で切替）
    ///   M              … マウス追従の ON/OFF
    ///   O              … 自動で左右に揺れるモード
    ///   Space          … 押している間「見失い」状態にする
    ///   R              … 既定位置に戻す
    ///   I              … 「別の人」の模擬（intruderPeriodSec ごとに、別の位置の顔のサンプルが混ざる）
    /// </summary>
    public class MockTracker : MonoBehaviour, IHeadTracker, ITrackerDiagnostics
    {
        [Header("目の位置の範囲（画面座標系, m）")]
        [SerializeField] Vector3 initialEyePosM = new Vector3(0f, 0f, 0.7f);
        [SerializeField] Vector2 rangeXYM = new Vector2(0.35f, 0.25f);
        [SerializeField] Vector2 rangeZM = new Vector2(0.3f, 1.2f);
        [SerializeField] float zStepM = 0.02f;
        [SerializeField] float keyMoveSpeedMps = 0.3f;

        [Header("入力")]
        [SerializeField] bool followMouse = true;
        [SerializeField] bool autoSway;
        [SerializeField] float autoSwayAmplitudeM = 0.2f;
        [SerializeField] float autoSwayPeriodSec = 4f;

        [Header("実カメラの模擬")]
        [Tooltip("トラッキングのサンプリング周波数（Hz）。0 なら毎フレーム")]
        [SerializeField] float sampleRateHz = 30f;
        [Tooltip("撮影から結果が出るまでの遅延（秒）")]
        [SerializeField] float latencySec = 0.06f;
        [Tooltip("位置ノイズの標準偏差（m）")]
        [SerializeField] float noiseStdDevM = 0.003f;

        [Header("別の人の模擬（鑑賞者のロックの確認用）")]
        [SerializeField] bool intruder;
        [Tooltip("別の人の顔の位置（画面座標系, m）。後ろから覗いている想定")]
        [SerializeField] Vector3 intruderEyePosM = new Vector3(0.25f, 0.08f, 1.1f);
        [Tooltip("この周期（秒）の後半は、トラッカーが別の人の顔を返す")]
        [SerializeField] float intruderPeriodSec = 1.2f;

        Vector3 targetEyePosM;
        double nextSampleTimeSec;
        bool lostHeld;

        // 撮影済み・未公開のサンプル（遅延の模擬）
        readonly Queue<(double captureSec, Vector3 posM)> pending = new Queue<(double, Vector3)>();

        public bool IsTracking { get; private set; }
        public Vector3 EyePositionScreenSpace { get; private set; }
        public double TimestampSec { get; private set; }
        public float Confidence { get; private set; }

        public string DisplayName => "Mock";
        public string DiagnosticsText => $"Mock  sample {sampleRateHz:F0} Hz, latency {latencySec * 1000f:F0} ms";

        public bool FollowMouse { get => followMouse; set => followMouse = value; }
        public bool AutoSway { get => autoSway; set => autoSway = value; }
        public float SampleRateHz { get => sampleRateHz; set => sampleRateHz = Mathf.Max(0f, value); }
        public float LatencySec { get => latencySec; set => latencySec = Mathf.Max(0f, value); }
        public float NoiseStdDevM { get => noiseStdDevM; set => noiseStdDevM = Mathf.Max(0f, value); }
        public bool Intruder { get => intruder; set => intruder = value; }

        void OnEnable()
        {
            targetEyePosM = initialEyePosM;
            EyePositionScreenSpace = initialEyePosM;
            pending.Clear();
        }

        void Update()
        {
            UpdateTargetFromInput();

            double now = Time.realtimeSinceStartupAsDouble;

            // 撮影（サンプリング）
            if (sampleRateHz <= 0f || now >= nextSampleTimeSec)
            {
                if (sampleRateHz > 0f)
                {
                    double period = 1.0 / sampleRateHz;
                    nextSampleTimeSec = now - nextSampleTimeSec > period ? now + period : nextSampleTimeSec + period;
                }
                if (!lostHeld)
                {
                    bool intruderSample = intruder && Mathf.Repeat((float)now, intruderPeriodSec) >= intruderPeriodSec * 0.5f;
                    Vector3 pos = intruderSample ? intruderEyePosM : targetEyePosM;
                    pending.Enqueue((now, pos + GaussianNoise() * noiseStdDevM));
                }
            }

            // 遅延後に公開
            while (pending.Count > 0 && now - pending.Peek().captureSec >= latencySec)
            {
                var s = pending.Dequeue();
                EyePositionScreenSpace = s.posM;
                TimestampSec = s.captureSec;
            }

            IsTracking = !lostHeld;
            Confidence = lostHeld ? 0f : 1f;
        }

        void UpdateTargetFromInput()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            float dt = Time.unscaledDeltaTime;

            if (kb != null)
            {
                if (kb.mKey.wasPressedThisFrame) followMouse = !followMouse;
                if (kb.oKey.wasPressedThisFrame) autoSway = !autoSway;
                if (kb.rKey.wasPressedThisFrame) targetEyePosM = initialEyePosM;
                if (kb.iKey.wasPressedThisFrame) intruder = !intruder;
                lostHeld = kb.spaceKey.isPressed;

                Vector2 move = Vector2.zero;
                if (kb.leftArrowKey.isPressed) move.x -= 1f;
                if (kb.rightArrowKey.isPressed) move.x += 1f;
                if (kb.downArrowKey.isPressed) move.y -= 1f;
                if (kb.upArrowKey.isPressed) move.y += 1f;
                targetEyePosM.x += move.x * keyMoveSpeedMps * dt;
                targetEyePosM.y += move.y * keyMoveSpeedMps * dt;

                if (kb.wKey.isPressed) targetEyePosM.z -= keyMoveSpeedMps * dt;
                if (kb.sKey.isPressed) targetEyePosM.z += keyMoveSpeedMps * dt;
            }

            if (mouse != null)
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f) targetEyePosM.z -= Mathf.Sign(scroll) * zStepM;

                if (followMouse && !autoSway && Screen.width > 0 && Screen.height > 0)
                {
                    Vector2 p = mouse.position.ReadValue();
                    float nx = Mathf.Clamp(p.x / Screen.width * 2f - 1f, -1f, 1f);
                    float ny = Mathf.Clamp(p.y / Screen.height * 2f - 1f, -1f, 1f);
                    targetEyePosM.x = nx * rangeXYM.x;
                    targetEyePosM.y = ny * rangeXYM.y;
                }
            }

            if (autoSway)
            {
                float phase = (float)(Time.realtimeSinceStartupAsDouble * 2.0 * Mathf.PI / Mathf.Max(0.1f, autoSwayPeriodSec));
                targetEyePosM.x = Mathf.Sin(phase) * autoSwayAmplitudeM;
                targetEyePosM.y = 0f;
            }

            targetEyePosM.x = Mathf.Clamp(targetEyePosM.x, -rangeXYM.x, rangeXYM.x);
            targetEyePosM.y = Mathf.Clamp(targetEyePosM.y, -rangeXYM.y, rangeXYM.y);
            targetEyePosM.z = Mathf.Clamp(targetEyePosM.z, rangeZM.x, rangeZM.y);
        }

        static Vector3 GaussianNoise()
        {
            return new Vector3(Gaussian(), Gaussian(), Gaussian());
        }

        static float Gaussian()
        {
            // Box-Muller
            float u1 = 1f - Random.value;
            float u2 = Random.value;
            return Mathf.Sqrt(-2f * Mathf.Log(u1)) * Mathf.Sin(2f * Mathf.PI * u2);
        }
    }
}
