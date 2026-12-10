using Pseudo3D.Calibration;
using Pseudo3D.Tracking;
using UnityEngine;

namespace Pseudo3D.Rendering
{
    /// <summary>
    /// 目の位置から Off-axis（非対称視錐台）の投影行列を計算してカメラに設定する。
    /// Kooima "Generalized Perspective Projection" の、カメラの向きを画面に揃えた特殊形。
    ///
    /// このコンポーネントを付けた GameObject（screenWindow 未指定時）が「画面＝窓」の矩形を表す。
    ///   Unity ローカル座標: 原点＝画面中心, +X 右, +Y 上, +Z 画面の奥（シーン側）。スケールは 1 にすること。
    ///   画面座標系（IHeadTracker）: +Z が鑑賞者側なので、Unity ローカルでは z の符号を反転する。
    /// 1 unit = 1 m。画面の実寸は DeviceCalibration から取る。
    /// </summary>
    [DefaultExecutionOrder(100)]
    [ExecuteAlways]
    public class OffAxisCamera : MonoBehaviour
    {
        [SerializeField] Camera targetCamera;
        [Tooltip("画面＝窓を表す Transform。未指定ならこの GameObject")]
        [SerializeField] Transform screenWindow;
        [SerializeField] DeviceCalibration calibration;
        [Tooltip("見え方の調整（運動視差の強調など）。未指定なら強調なし")]
        [SerializeField] ViewSettings viewSettings;

        [Tooltip("目の位置の入力（通常は FallbackController。その入力が EyePoseFilter）")]
        [SerializeField] MonoBehaviour eyeSource;

        [Header("クリップ（m）")]
        [SerializeField] float nearClipM = 0.02f;
        [SerializeField] float farClipM = 20f;
        [Tooltip("目と画面の距離の下限（m）。0 付近で行列が発散するのを防ぐ")]
        [SerializeField] float minEyeDistanceM = 0.1f;

        [Header("デバッグ")]
        [Tooltip("ON のとき、トラッカーを無視して既定視点で描画する")]
        [SerializeField] bool forceDefaultEye;

        IHeadTracker tracker;
        Vector3 currentEyeScreenSpaceM;
        bool hasEye;

        public Vector3 CurrentEyeScreenSpaceM => currentEyeScreenSpaceM;
        public DeviceCalibration Calibration => calibration;
        public ViewSettings ViewSettings => viewSettings;
        public bool ForceDefaultEye { get => forceDefaultEye; set => forceDefaultEye = value; }

        Transform Window => screenWindow != null ? screenWindow : transform;

        public void SetEyeSource(MonoBehaviour source)
        {
            eyeSource = source;
            tracker = HeadTrackerUtil.Resolve(eyeSource, this);
        }

        void OnEnable()
        {
            tracker = HeadTrackerUtil.Resolve(eyeSource, this);
            hasEye = false;
        }

        void OnDisable()
        {
            if (targetCamera != null) targetCamera.ResetProjectionMatrix();
        }

        void OnValidate()
        {
            nearClipM = Mathf.Max(1e-3f, nearClipM);
            farClipM = Mathf.Max(nearClipM + 0.01f, farClipM);
            minEyeDistanceM = Mathf.Max(nearClipM + 1e-3f, minEyeDistanceM);
        }

        void LateUpdate()
        {
            if (targetCamera == null || calibration == null) return;

            Vector3 eye = ResolveEye();
            Apply(eye);
        }

        Vector3 ResolveEye()
        {
            if (!Application.isPlaying || forceDefaultEye)
            {
                currentEyeScreenSpaceM = calibration.defaultEyePosM;
                hasEye = true;
            }
            else if (tracker != null && tracker.IsTracking)
            {
                currentEyeScreenSpaceM = tracker.EyePositionScreenSpace;
                hasEye = true;
            }
            else if (!hasEye)
            {
                currentEyeScreenSpaceM = calibration.defaultEyePosM;
                hasEye = true;
            }
            // 入力が見失い中なら最後の位置を保持（FallbackController を入力にしていれば、常に追跡中として値が来る）
            return currentEyeScreenSpaceM;
        }

        void Apply(Vector3 eyeScreenSpaceM)
        {
            Transform window = Window;
            float halfW = calibration.screenWidthM * 0.5f;
            float halfH = calibration.screenHeightM * 0.5f;

            // 運動視差の強調（左右・上下の移動量だけを拡大する）
            float gain = viewSettings != null ? viewSettings.parallaxGain : 1f;

            // 画面座標系 → Unity ローカル（z 反転）
            float distM = Mathf.Max(minEyeDistanceM, eyeScreenSpaceM.z);
            Vector3 eyeLocal = new Vector3(eyeScreenSpaceM.x * gain, eyeScreenSpaceM.y * gain, -distM);

            Transform camT = targetCamera.transform;
            camT.SetPositionAndRotation(window.TransformPoint(eyeLocal), window.rotation);

            // 近クリップ面上での窓の範囲（相似比 n/d）
            float n = nearClipM;
            float scale = n / distM;
            float left = (-halfW - eyeLocal.x) * scale;
            float right = (halfW - eyeLocal.x) * scale;
            float bottom = (-halfH - eyeLocal.y) * scale;
            float top = (halfH - eyeLocal.y) * scale;

            targetCamera.nearClipPlane = n;
            targetCamera.farClipPlane = farClipM;
            targetCamera.projectionMatrix = Matrix4x4.Frustum(left, right, bottom, top, n, farClipM);
        }

        void OnDrawGizmos()
        {
            if (calibration == null) return;
            Transform window = Window;
            float halfW = calibration.screenWidthM * 0.5f;
            float halfH = calibration.screenHeightM * 0.5f;

            Vector3 bl = window.TransformPoint(new Vector3(-halfW, -halfH, 0f));
            Vector3 br = window.TransformPoint(new Vector3(halfW, -halfH, 0f));
            Vector3 tl = window.TransformPoint(new Vector3(-halfW, halfH, 0f));
            Vector3 tr = window.TransformPoint(new Vector3(halfW, halfH, 0f));

            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(bl, br);
            Gizmos.DrawLine(br, tr);
            Gizmos.DrawLine(tr, tl);
            Gizmos.DrawLine(tl, bl);

            if (targetCamera == null) return;
            Vector3 eye = targetCamera.transform.position;
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(eye, 0.01f);
            Gizmos.DrawLine(eye, bl);
            Gizmos.DrawLine(eye, br);
            Gizmos.DrawLine(eye, tl);
            Gizmos.DrawLine(eye, tr);
        }
    }
}
