using Pseudo3D.Calibration;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace Pseudo3D.Tracking
{
    /// <summary>
    /// AR Foundation（ARCore Augmented Faces, インカメラ）で目の位置を求める IHeadTracker。
    ///
    /// 1. 顔メッシュ（ARCore は MediaPipe と同じ 468 頂点のトポロジー）の目尻・目頭の頂点から左右の目の中心を求める。
    /// 2. AR カメラ（インカメラ）座標系に変換し、鏡像・奥行き補正をかけてから、
    ///    カメラのオフセットを足して画面座標系（原点＝画面中心, +X右, +Y上, +Z鑑賞者側, m）にする。
    ///
    /// カメラ映像は保存も送信もしない（ARCore に顔の位置を求めさせるだけ）。
    ///
    /// このコンポーネントを無効にすると AR Session も止める（Mock を選んでいる間はインカメラを使わない）。
    /// ARCore（の Unity プラグイン）が同時に追える顔は 1 つだけ（supportedFaceCount = 1）。
    /// </summary>
    public class ArCoreFaceTracker : MonoBehaviour, IHeadTracker, ITrackerDiagnostics
    {
        // ARCore 顔メッシュ（MediaPipe canonical face mesh）の目の頂点
        const int EyeAOuter = 33, EyeAInner = 133, EyeBInner = 362, EyeBOuter = 263;
        const int RequiredVertexCount = 468;

        [Tooltip("このトラッカーの有効・無効に合わせて開始・停止する AR Session。未指定ならシーンから探す")]
        [SerializeField] ARSession session;
        [SerializeField] ARFaceManager faceManager;
        [SerializeField] ARCameraManager cameraManager;
        [Tooltip("インカメラの姿勢を表す Transform（XR Origin の AR カメラ）")]
        [SerializeField] Transform arCameraTransform;
        [SerializeField] DeviceCalibration calibration;
        [SerializeField] EyeSelection eyeSelection = EyeSelection.Center;
        [Tooltip("この時間（秒）顔の更新がなければ見失いとみなす")]
        [SerializeField] float lostTimeoutSec = 0.25f;

        ARFace currentFace;
        double lastUpdateSec = double.NegativeInfinity;
        double latestCameraAgeSec;
        AndroidJavaClass systemClock;

        public bool IsTracking { get; private set; }
        public Vector3 EyePositionScreenSpace { get; private set; }
        public double TimestampSec { get; private set; }
        public float Confidence { get; private set; }

        public EyeSelection EyeSelection { get => eyeSelection; set => eyeSelection = value; }

        /// <summary>直近のカメラフレームの撮影から受け取りまでの時間（ms）。取れない場合は負。</summary>
        public float CameraFrameAgeMs { get; private set; } = -1f;
        /// <summary>直近 1 秒の顔の更新回数（Hz）。</summary>
        public float FaceUpdateRateHz { get; private set; }
        /// <summary>目の頂点が使えず顔の中心で代用しているか。</summary>
        public bool UsingFaceCenterFallback { get; private set; }
        /// <summary>AR カメラ座標系での目の位置（鏡像補正前, m）。向きの確認用。</summary>
        public Vector3 RawCameraSpaceM { get; private set; }

        int updatesThisSecond;
        double rateWindowStartSec;

        void OnEnable()
        {
            if (session == null) session = FindAnyObjectByType<ARSession>(FindObjectsInactive.Include);
            if (session != null) session.enabled = true;
            if (faceManager != null) faceManager.trackablesChanged.AddListener(OnFacesChanged);
            if (cameraManager != null) cameraManager.frameReceived += OnCameraFrame;
#if UNITY_ANDROID && !UNITY_EDITOR
            systemClock ??= new AndroidJavaClass("android.os.SystemClock");
#endif
        }

        void OnDisable()
        {
            if (faceManager != null) faceManager.trackablesChanged.RemoveListener(OnFacesChanged);
            if (cameraManager != null) cameraManager.frameReceived -= OnCameraFrame;
            // インカメラを止める（Mock を選んでいる間も ARCore がカメラを使い続けないように）
            if (session != null) session.enabled = false;
            currentFace = null;
            IsTracking = false;
            Confidence = 0f;
            FaceUpdateRateHz = 0f;
        }

        void OnDestroy()
        {
            systemClock?.Dispose();
            systemClock = null;
        }

        void OnCameraFrame(ARCameraFrameEventArgs args)
        {
            // ARCore のフレーム時刻は Android の elapsedRealtimeNanos と同じ時計（と想定）。差を撮影からの経過時間として使う
            if (args.timestampNs.HasValue && systemClock != null)
            {
                long nowNs = systemClock.CallStatic<long>("elapsedRealtimeNanos");
                double ageSec = (nowNs - args.timestampNs.Value) * 1e-9;
                if (ageSec >= 0.0 && ageSec < 0.5)
                {
                    latestCameraAgeSec = ageSec;
                    CameraFrameAgeMs = (float)(ageSec * 1000.0);
                    return;
                }
            }
            latestCameraAgeSec = 0.0;
            CameraFrameAgeMs = -1f;
        }

        void OnFacesChanged(ARTrackablesChangedEventArgs<ARFace> args)
        {
            // 追跡対象は 1 人。今の顔がいなくなったら、カメラに一番近い顔を選ぶ
            // （ARCore は 1 顔しか返さないので、実際には ARCore が選んだ顔になる）
            if (currentFace == null || !IsUsable(currentFace))
            {
                currentFace = null;
                float nearestSqr = float.PositiveInfinity;
                foreach (var face in faceManager.trackables)
                {
                    if (!IsUsable(face)) continue;
                    float dSqr = arCameraTransform != null
                        ? (face.transform.position - arCameraTransform.position).sqrMagnitude
                        : 0f;
                    if (dSqr < nearestSqr) { nearestSqr = dSqr; currentFace = face; }
                }
            }
            if (currentFace == null) return;

            bool updated = false;
            foreach (var f in args.added) updated |= f == currentFace;
            foreach (var f in args.updated) updated |= f == currentFace;
            if (updated) Sample(currentFace);
        }

        static bool IsUsable(ARFace face) => face != null && face.trackingState == TrackingState.Tracking;

        void Sample(ARFace face)
        {
            if (arCameraTransform == null || calibration == null) return;

            Vector3 eyeWorld = ComputeEyeWorld(face);
            Vector3 camLocal = arCameraTransform.InverseTransformPoint(eyeWorld);
            RawCameraSpaceM = camLocal;

            // インカメラ座標 → 画面座標系（z は鑑賞者までの距離なので絶対値で扱う）
            Vector3 p = new Vector3(
                calibration.mirrorX ? -camLocal.x : camLocal.x,
                calibration.mirrorY ? -camLocal.y : camLocal.y,
                Mathf.Abs(camLocal.z));
            p *= calibration.depthScale;
            p += calibration.cameraOffsetM;

            double now = Time.realtimeSinceStartupAsDouble;
            EyePositionScreenSpace = p;
            TimestampSec = now - latestCameraAgeSec;
            lastUpdateSec = now;
            Confidence = 1f;

            updatesThisSecond++;
        }

        Vector3 ComputeEyeWorld(ARFace face)
        {
            var v = face.vertices;
            if (!v.IsCreated || v.Length < RequiredVertexCount)
            {
                UsingFaceCenterFallback = true;
                return face.transform.position;
            }
            UsingFaceCenterFallback = false;

            Transform t = face.transform;
            Vector3 eyeA = t.TransformPoint((v[EyeAOuter] + v[EyeAInner]) * 0.5f);
            Vector3 eyeB = t.TransformPoint((v[EyeBOuter] + v[EyeBInner]) * 0.5f);

            if (eyeSelection == EyeSelection.Center) return (eyeA + eyeB) * 0.5f;

            // 画面上の左右で決める（メッシュのどちらが鑑賞者の右目かに依存しない）
            float ax = ScreenX(eyeA), bx = ScreenX(eyeB);
            Vector3 left = ax <= bx ? eyeA : eyeB;
            Vector3 right = ax <= bx ? eyeB : eyeA;
            return eyeSelection == EyeSelection.Left ? left : right;
        }

        float ScreenX(Vector3 world)
        {
            float x = arCameraTransform.InverseTransformPoint(world).x;
            return calibration.mirrorX ? -x : x;
        }

        void Update()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            IsTracking = currentFace != null && IsUsable(currentFace) && now - lastUpdateSec <= lostTimeoutSec;
            if (!IsTracking) Confidence = 0f;

            if (now - rateWindowStartSec >= 1.0)
            {
                FaceUpdateRateHz = (float)(updatesThisSecond / (now - rateWindowStartSec));
                updatesThisSecond = 0;
                rateWindowStartSec = now;
            }
        }

        public string DisplayName => "ARCore";

        public string DiagnosticsText =>
            $"Session: {ARSession.state}  Faces: {(faceManager != null ? faceManager.trackables.count : 0)}\n" +
            $"Face rate: {FaceUpdateRateHz:F1} Hz  Cam age: {(CameraFrameAgeMs >= 0 ? CameraFrameAgeMs.ToString("F0") + " ms" : "n/a")}\n" +
            $"Cam-space: ({RawCameraSpaceM.x:+0.000;-0.000}, {RawCameraSpaceM.y:+0.000;-0.000}, {RawCameraSpaceM.z:+0.000;-0.000})" +
            (UsingFaceCenterFallback ? "  [face center]" : "") +
            $"\nEye: {eyeSelection}";
    }
}
