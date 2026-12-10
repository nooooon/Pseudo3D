using Pseudo3D.Calibration;
using Pseudo3D.Content;
using Pseudo3D.Fallback;
using Pseudo3D.Filtering;
using Pseudo3D.Rendering;
using Pseudo3D.Tracking;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Pseudo3D.DebugTools
{
    /// <summary>
    /// 隠しデバッグ画面（暫定の IMGUI 版）。既定は非表示（表示すると GPU が約 13ms 重くなるため）。
    /// 開閉: 3本指タップ / F1 キー。
    /// 目の位置・FPS・フィルタのパラメータ調整・Mock の設定を表示する。
    /// 調整値（キャリブレーションの反転・depthScale、フィルタ、Fallback、parallaxGain）は Save で端末内に保存し、起動時に読み込む。
    /// IMGUI の既定フォントは端末によって日本語が出ないので、画面上の表記は英語にしている。
    /// </summary>
    public class DebugHud : MonoBehaviour
    {
        [SerializeField] EyePoseFilter eyeFilter;
        [SerializeField] OffAxisCamera offAxisCamera;
        [SerializeField] MockTracker mockTracker;
        [SerializeField] TrackerSwitcher trackerSwitcher;
        [SerializeField] ContentSwitcher contentSwitcher;
        [SerializeField] FallbackController fallback;
        [SerializeField] bool visible = true;
        [Tooltip("基準解像度の高さ。端末の解像度に合わせて GUI を拡大する")]
        [SerializeField] float referenceHeightPx = 900f;
        [Tooltip("性能のログを出す間隔（秒）。0 で出さない")]
        [SerializeField] float perfLogIntervalSec = 5f;

        float smoothedDeltaSec = 1f / 60f;
        // フレーム間隔のばらつき（カクつきの目安）。直近 1 秒の最大・最小
        float windowMaxDeltaSec, windowMinDeltaSec = float.MaxValue, windowElapsedSec;
        float shownMaxDeltaMs, shownMinDeltaMs;
        readonly FrameTiming[] frameTimings = new FrameTiming[1];
        FrameTiming lastTiming;
        float perfLogElapsedSec;
        Vector2 scroll;
        int prevTouchCount;
        TuningStore tuning;

        void Awake()
        {
            // 保存した調整値を読み込む（各コンポーネントは毎フレーム設定値を読むので、Awake で上書きすれば反映される）
            tuning = new TuningStore();
            var cal = offAxisCamera != null ? offAxisCamera.Calibration : null;
            if (cal != null) tuning.Register("calibration", cal, cal.ToTuningJson);
            if (offAxisCamera != null) tuning.Register("view", offAxisCamera.ViewSettings);
            if (eyeFilter != null) tuning.Register("filter", eyeFilter.Settings);
            if (fallback != null) tuning.Register("fallback", fallback.Settings);
            tuning.Load();
        }

#if UNITY_EDITOR
        // エディタでは Play 中の変更がアセットに残るので、終了時にアセットの値へ戻す（残したい値は Save で保存する）
        void OnDestroy() => tuning?.RestoreOriginals();
#endif

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            smoothedDeltaSec = Mathf.Lerp(smoothedDeltaSec, dt, 0.05f);
            windowMaxDeltaSec = Mathf.Max(windowMaxDeltaSec, dt);
            windowMinDeltaSec = Mathf.Min(windowMinDeltaSec, dt);
            windowElapsedSec += dt;
            if (windowElapsedSec >= 1f)
            {
                shownMaxDeltaMs = windowMaxDeltaSec * 1000f;
                shownMinDeltaMs = windowMinDeltaSec * 1000f;
                windowMaxDeltaSec = 0f;
                windowMinDeltaSec = float.MaxValue;
                windowElapsedSec = 0f;
            }

            // CPU / GPU の処理時間（Player Settings の Frame Timing Stats が有効なとき）
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, frameTimings) > 0) lastTiming = frameTimings[0];

            // 画面を閉じていても性能を追えるよう、ログにも定期的に出す（adb logcat -s Unity で見る）
            perfLogElapsedSec += dt;
            if (perfLogElapsedSec >= perfLogIntervalSec && perfLogIntervalSec > 0f)
            {
                perfLogElapsedSec = 0f;
                Debug.Log($"[Perf] fps={1f / smoothedDeltaSec:F1} dtMin={shownMinDeltaMs:F1} dtMax={shownMaxDeltaMs:F1} " +
                          $"cpuMain={lastTiming.cpuMainThreadFrameTime:F1} cpuRender={lastTiming.cpuRenderThreadFrameTime:F1} gpu={lastTiming.gpuFrameTime:F1} hud={visible} {RenderStateText()}");
            }

            var kb = Keyboard.current;
            if (kb != null && kb.f1Key.wasPressedThisFrame) visible = !visible;

            // 3本指になった瞬間に開閉
            var ts = Touchscreen.current;
            int touches = ts != null ? CountActiveTouches(ts) : 0;
            if (touches >= 3 && prevTouchCount < 3) visible = !visible;
            prevTouchCount = touches;
        }

        static int CountActiveTouches(Touchscreen ts)
        {
            int n = 0;
            foreach (TouchControl t in ts.touches) if (t.isInProgress) n++;
            return n;
        }

        void OnGUI()
        {
            if (!visible) return;

            float s = Mathf.Max(1f, Screen.height / referenceHeightPx);
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));

            GUILayout.BeginArea(new Rect(10, 10, 420, Screen.height / s - 20), GUI.skin.box);
            scroll = GUILayout.BeginScrollView(scroll);

            GUILayout.Label($"FPS: {1f / smoothedDeltaSec:F1}  ({smoothedDeltaSec * 1000f:F1} ms, 1s min {shownMinDeltaMs:F1} / max {shownMaxDeltaMs:F1})");
            GUILayout.Label($"CPU main {lastTiming.cpuMainThreadFrameTime:F1} / render {lastTiming.cpuRenderThreadFrameTime:F1} / GPU {lastTiming.gpuFrameTime:F1} ms");

            GUILayout.BeginHorizontal();
            GUILayout.Label($"Target fps: {Application.targetFrameRate}", GUILayout.Width(120));
            foreach (int fps in new[] { 45, 60, 90 })
                if (GUILayout.Button(fps.ToString())) Application.targetFrameRate = fps;
            GUILayout.EndHorizontal();

            if (tuning != null)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("Tuning:", GUILayout.Width(70));
                if (GUILayout.Button("Save")) tuning.Save();
                if (GUILayout.Button("Reset")) tuning.ResetToDefaults();
                GUILayout.EndHorizontal();
                GUILayout.Label($"  {tuning.Status}");
            }

            DrawRenderControls();

            if (trackerSwitcher != null && trackerSwitcher.Count > 0)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("Tracker:", GUILayout.Width(70));
                for (int i = 0; i < trackerSwitcher.Count; i++)
                {
                    bool on = GUILayout.Toggle(i == trackerSwitcher.CurrentIndex, trackerSwitcher.NameOf(i), GUI.skin.button);
                    if (on && i != trackerSwitcher.CurrentIndex) trackerSwitcher.Select(i);
                }
                GUILayout.EndHorizontal();
            }

            if (contentSwitcher != null && contentSwitcher.Count > 0)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("Scene:", GUILayout.Width(70));
                for (int i = 0; i < contentSwitcher.Count; i++)
                {
                    bool on = GUILayout.Toggle(i == contentSwitcher.CurrentIndex, contentSwitcher.NameOf(i), GUI.skin.button);
                    if (on && i != contentSwitcher.CurrentIndex) contentSwitcher.Select(i);
                }
                GUILayout.EndHorizontal();
            }

            if (eyeFilter != null && eyeFilter.Source is ITrackerDiagnostics diag)
            {
                GUILayout.Label(diag.DiagnosticsText);
            }

            if (eyeFilter != null)
            {
                IHeadTracker src = eyeFilter.Source;
                if (src != null)
                    GUILayout.Label($"Raw   : {Fmt(src.EyePositionScreenSpace)}  {(src.IsTracking ? "TRACK" : "LOST")}");
                GUILayout.Label($"Filter: {Fmt(eyeFilter.EyePositionScreenSpace)}  {(eyeFilter.IsTracking ? "TRACK" : "LOST")}");
                GUILayout.Label($"Rejected samples: {eyeFilter.RejectedSampleCount}");
                var vl = eyeFilter.ViewerLock;
                double nowSec = Time.realtimeSinceStartupAsDouble;
                GUILayout.Label(vl.HasLock
                    ? $"Viewer lock: {Fmt(vl.LockedPositionM)} seen {vl.SecondsSinceSeen(nowSec):F1}s ago  last {vl.LastResult}"
                    : "Viewer lock: none");
                GUILayout.Label($"  ignored other {vl.IgnoredOtherCount} / far {vl.IgnoredFarCount}");
            }
            if (offAxisCamera != null)
            {
                GUILayout.Label($"Eye(used): {Fmt(offAxisCamera.CurrentEyeScreenSpaceM)}");
                offAxisCamera.ForceDefaultEye = GUILayout.Toggle(offAxisCamera.ForceDefaultEye, "Force default eye");

                var view = offAxisCamera.ViewSettings;
                if (view != null)
                    view.parallaxGain = Slider("parallaxGain", view.parallaxGain, 1f, 2.5f);

                var cal = offAxisCamera.Calibration;
                if (cal != null)
                {
                    GUILayout.Space(8);
                    GUILayout.Label("-- Calibration --");
                    GUILayout.BeginHorizontal();
                    cal.mirrorX = GUILayout.Toggle(cal.mirrorX, "Mirror X");
                    cal.mirrorY = GUILayout.Toggle(cal.mirrorY, "Mirror Y");
                    GUILayout.EndHorizontal();
                    cal.depthScale = Slider("depthScale", cal.depthScale, 0.5f, 1.5f);
                }
            }

            if (fallback != null)
            {
                GUILayout.Space(8);
                GUILayout.Label($"-- Fallback --  {fallback.CurrentState}  lost {fallback.SecondsInLostState:F1}s");
                var fb = fallback.Settings;
                if (fb != null)
                {
                    fb.coastSec = Slider("coast (s)", fb.coastSec, 0f, 1f);
                    fb.holdSec = Slider("hold (s)", fb.holdSec, 0f, 5f);
                    fb.returnSmoothTimeSec = Slider("returnSmooth (s)", fb.returnSmoothTimeSec, 0.05f, 1.5f);
                    fb.attractDelaySec = Slider("attractDelay (s)", fb.attractDelaySec, 0.5f, 20f);
                    fb.attractAmplitudeM.x = Slider("attractAmpX (m)", fb.attractAmplitudeM.x, 0f, 0.25f);
                    fb.attractPeriodSec = Slider("attractPeriod (s)", fb.attractPeriodSec, 3f, 30f);
                    fb.reacquireSpeedMps = Slider("reacqSpeed (m/s)", fb.reacquireSpeedMps, 0.05f, 2f);
                    fb.reacquireMaxSec = Slider("reacqMax (s)", fb.reacquireMaxSec, 0.05f, 2f);
                }
            }

            var fs = eyeFilter != null ? eyeFilter.Settings : null;
            if (fs != null)
            {
                GUILayout.Space(8);
                GUILayout.Label("-- Filter --");
                fs.minCutoffHz = Slider("minCutoff (Hz)", fs.minCutoffHz, 0.05f, 10f);
                fs.beta = Slider("beta", fs.beta, 0f, 20f);
                fs.dCutoffHz = Slider("dCutoff (Hz)", fs.dCutoffHz, 0.1f, 10f);
                fs.maxLatencyCompensationSec = Slider("latencyComp (s)", fs.maxLatencyCompensationSec, 0f, 0.25f);
                fs.predictionSec = Slider("prediction (s)", fs.predictionSec, 0f, 0.15f);
                fs.maxExtrapolationSec = Slider("maxExtrap (s)", fs.maxExtrapolationSec, 0.05f, 0.5f);
                fs.outputSmoothingSec = Slider("outSmooth (s)", fs.outputSmoothingSec, 0f, 0.15f);
                fs.maxJumpM = Slider("maxJump (m)", fs.maxJumpM, 0.02f, 0.5f);
                fs.maxViewerDistanceM = Slider("maxViewerDist (m)", fs.maxViewerDistanceM, 0f, 3f);
                fs.viewerSwitchDistanceM = Slider("switchDist (m)", fs.viewerSwitchDistanceM, 0.05f, 0.5f);
                fs.viewerSwitchDelaySec = Slider("switchDelay (s)", fs.viewerSwitchDelaySec, 0f, 5f);
            }

            if (mockTracker != null && mockTracker.isActiveAndEnabled && (eyeFilter == null || ReferenceEquals(eyeFilter.Source, mockTracker)))
            {
                GUILayout.Space(8);
                GUILayout.Label("-- Mock --  M:mouse O:sway I:intruder Space:lost R:reset");
                mockTracker.FollowMouse = GUILayout.Toggle(mockTracker.FollowMouse, "Follow mouse");
                mockTracker.AutoSway = GUILayout.Toggle(mockTracker.AutoSway, "Auto sway");
                mockTracker.Intruder = GUILayout.Toggle(mockTracker.Intruder, "Intruder (other person)");
                mockTracker.SampleRateHz = Slider("sampleRate (Hz)", mockTracker.SampleRateHz, 0f, 60f);
                mockTracker.LatencySec = Slider("latency (s)", mockTracker.LatencySec, 0f, 0.2f);
                mockTracker.NoiseStdDevM = Slider("noise (m)", mockTracker.NoiseStdDevM, 0f, 0.02f);
            }

            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        /// <summary>
        /// 描画の負荷の調整（実験用）。URP アセットを実行中に書き換えるので、エディタでは値がアセットに残る点に注意。
        /// </summary>
        static string RenderStateText()
        {
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            var sun = RenderSettings.sun;
            return urp == null ? "" : $"msaa={urp.msaaSampleCount} scale={urp.renderScale:0.##} shadows={(sun != null ? sun.shadows : LightShadows.None)} res={urp.mainLightShadowmapResolution} dist={urp.shadowDistance:0.#} pitch={(sun != null ? sun.transform.eulerAngles.x : 0f):0} target={Application.targetFrameRate}";
        }

        static void DrawRenderControls()
        {
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp == null) return;

            GUILayout.BeginHorizontal();
            GUILayout.Label($"MSAA: {urp.msaaSampleCount}x", GUILayout.Width(120));
            foreach (int n in new[] { 1, 2, 4 })
                if (GUILayout.Button(n + "x")) urp.msaaSampleCount = n;
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label($"Scale: {urp.renderScale:0.##}", GUILayout.Width(120));
            foreach (float sc in new[] { 0.6f, 0.7f, 0.8f, 1f })
                if (GUILayout.Button(sc.ToString("0.#"))) urp.renderScale = sc;
            GUILayout.EndHorizontal();

            var sun = RenderSettings.sun;
            if (sun != null)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label($"Shadow: {sun.shadows}", GUILayout.Width(120));
                if (GUILayout.Button("Off")) sun.shadows = LightShadows.None;
                if (GUILayout.Button("Hard")) sun.shadows = LightShadows.Hard;
                if (GUILayout.Button("Soft")) sun.shadows = LightShadows.Soft;
                GUILayout.EndHorizontal();

                GUILayout.BeginHorizontal();
                GUILayout.Label($"ShadowRes: {urp.mainLightShadowmapResolution}", GUILayout.Width(120));
                foreach (int res in new[] { 512, 1024, 2048 })
                    if (GUILayout.Button(res.ToString())) urp.mainLightShadowmapResolution = res;
                GUILayout.EndHorizontal();

                GUILayout.BeginHorizontal();
                GUILayout.Label($"ShadowDist: {urp.shadowDistance:0.#}", GUILayout.Width(120));
                foreach (float d in new[] { 1.5f, 2f, 2.5f })
                    if (GUILayout.Button(d.ToString("0.#"))) urp.shadowDistance = d;
                GUILayout.EndHorizontal();

                GUILayout.BeginHorizontal();
                float pitch = sun.transform.eulerAngles.x;
                GUILayout.Label($"LightPitch: {pitch:0}", GUILayout.Width(120));
                foreach (float p in new[] { 40f, 60f, 75f })
                    if (GUILayout.Button(p.ToString("0")))
                    {
                        var e = sun.transform.eulerAngles;
                        sun.transform.rotation = Quaternion.Euler(p, e.y, e.z);
                    }
                GUILayout.EndHorizontal();
            }
        }

        static float Slider(string label, float value, float min, float max)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label($"{label}: {value:0.###}", GUILayout.Width(170));
            value = GUILayout.HorizontalSlider(value, min, max);
            GUILayout.EndHorizontal();
            return value;
        }

        static string Fmt(Vector3 v) => $"({v.x:+0.000;-0.000}, {v.y:+0.000;-0.000}, {v.z:0.000})";
    }
}
