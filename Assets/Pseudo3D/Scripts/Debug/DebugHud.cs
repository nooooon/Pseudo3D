using Pseudo3D.Filtering;
using Pseudo3D.Rendering;
using Pseudo3D.Tracking;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace Pseudo3D.DebugTools
{
    /// <summary>
    /// 隠しデバッグ画面（暫定の IMGUI 版）。
    /// 開閉: 3本指タップ / F1 キー。
    /// 目の位置・FPS・フィルタのパラメータ調整・Mock の設定を表示する。
    /// IMGUI の既定フォントは端末によって日本語が出ないので、画面上の表記は英語にしている。
    /// </summary>
    public class DebugHud : MonoBehaviour
    {
        [SerializeField] EyePoseFilter eyeFilter;
        [SerializeField] OffAxisCamera offAxisCamera;
        [SerializeField] MockTracker mockTracker;
        [SerializeField] bool visible = true;
        [Tooltip("基準解像度の高さ。端末の解像度に合わせて GUI を拡大する")]
        [SerializeField] float referenceHeightPx = 900f;

        float smoothedDeltaSec = 1f / 60f;
        Vector2 scroll;
        int prevTouchCount;

        void Update()
        {
            smoothedDeltaSec = Mathf.Lerp(smoothedDeltaSec, Time.unscaledDeltaTime, 0.05f);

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

            GUILayout.BeginArea(new Rect(10, 10, 360, Screen.height / s - 20), GUI.skin.box);
            scroll = GUILayout.BeginScrollView(scroll);

            GUILayout.Label($"FPS: {1f / smoothedDeltaSec:F1}  ({smoothedDeltaSec * 1000f:F1} ms)");

            if (eyeFilter != null)
            {
                IHeadTracker src = eyeFilter.Source;
                if (src != null)
                    GUILayout.Label($"Raw   : {Fmt(src.EyePositionScreenSpace)}  {(src.IsTracking ? "TRACK" : "LOST")}");
                GUILayout.Label($"Filter: {Fmt(eyeFilter.EyePositionScreenSpace)}  {(eyeFilter.IsTracking ? "TRACK" : "LOST")}");
                GUILayout.Label($"Rejected samples: {eyeFilter.RejectedSampleCount}");
            }
            if (offAxisCamera != null)
            {
                GUILayout.Label($"Eye(used): {Fmt(offAxisCamera.CurrentEyeScreenSpaceM)}");
                offAxisCamera.ForceDefaultEye = GUILayout.Toggle(offAxisCamera.ForceDefaultEye, "Force default eye");
            }

            var fs = eyeFilter != null ? eyeFilter.Settings : null;
            if (fs != null)
            {
                GUILayout.Space(8);
                GUILayout.Label("-- Filter --");
                fs.minCutoffHz = Slider("minCutoff (Hz)", fs.minCutoffHz, 0.05f, 10f);
                fs.beta = Slider("beta", fs.beta, 0f, 20f);
                fs.dCutoffHz = Slider("dCutoff (Hz)", fs.dCutoffHz, 0.1f, 10f);
                fs.predictionSec = Slider("prediction (s)", fs.predictionSec, 0f, 0.15f);
                fs.maxJumpM = Slider("maxJump (m)", fs.maxJumpM, 0.02f, 0.5f);
            }

            if (mockTracker != null && mockTracker.isActiveAndEnabled)
            {
                GUILayout.Space(8);
                GUILayout.Label("-- Mock --  M:mouse O:sway Space:lost R:reset");
                mockTracker.FollowMouse = GUILayout.Toggle(mockTracker.FollowMouse, "Follow mouse");
                mockTracker.AutoSway = GUILayout.Toggle(mockTracker.AutoSway, "Auto sway");
                mockTracker.SampleRateHz = Slider("sampleRate (Hz)", mockTracker.SampleRateHz, 0f, 60f);
                mockTracker.LatencySec = Slider("latency (s)", mockTracker.LatencySec, 0f, 0.2f);
                mockTracker.NoiseStdDevM = Slider("noise (m)", mockTracker.NoiseStdDevM, 0f, 0.02f);
            }

            GUILayout.EndScrollView();
            GUILayout.EndArea();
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
