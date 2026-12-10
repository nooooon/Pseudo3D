using Pseudo3D.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace Pseudo3D.Content
{
    /// <summary>
    /// コンテンツごとの環境（フォグ・環境光・キーライト）。このコンテンツが有効なあいだ RenderSettings に反映する。
    ///
    /// フォグは「画面の平面からの奥行き」で掛ける: カメラ（目）は画面から 0.6〜1m 手前にあるので、
    /// 目からの距離のままだと画面の平面の物まで暗くなる。毎フレーム目と画面の距離を足して開始・終了の距離を決める。
    /// ビルドでフォグのシェーダーが削られないよう、シーンの Lighting 設定でも Linear フォグを有効にしておくこと
    /// （ContentSetup が設定する）。
    /// </summary>
    [DefaultExecutionOrder(110)] // OffAxisCamera（100）の後
    public class ContentEnvironment : MonoBehaviour
    {
        [SerializeField] OffAxisCamera offAxisCamera;

        [Header("フォグ（画面の平面からの奥行き, m）")]
        [SerializeField] bool fog = true;
        [SerializeField] Color fogColor = Color.black;
        [Tooltip("ここから暗くなり始める")]
        [SerializeField] float fogStartDepthM = 0.05f;
        [Tooltip("ここで完全に fogColor になる")]
        [SerializeField] float fogEndDepthM = 1.0f;

        [Header("光")]
        [SerializeField] Color ambientColor = new Color(0.06f, 0.06f, 0.08f);
        [Tooltip("このコンテンツで使うキーライト（リアルタイム 1 灯）。有効にしたとき useKeyLight に合わせて点灯・消灯する。null なら何もしない")]
        [SerializeField] Light keyLight;
        [SerializeField] bool useKeyLight = true;

        public float FogStartDepthM { get => fogStartDepthM; set => fogStartDepthM = value; }
        public float FogEndDepthM { get => fogEndDepthM; set => fogEndDepthM = Mathf.Max(fogStartDepthM + 0.01f, value); }

        void OnEnable()
        {
            RenderSettings.fog = fog;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = fogColor;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = ambientColor;
            if (keyLight != null) keyLight.enabled = useKeyLight;
            UpdateFogDistance();
        }

        void LateUpdate()
        {
            UpdateFogDistance();
        }

        void UpdateFogDistance()
        {
            if (!fog) return;
            float eyeToScreenM = offAxisCamera != null ? Mathf.Max(0.1f, offAxisCamera.CurrentEyeScreenSpaceM.z) : 0.7f;
            RenderSettings.fogStartDistance = eyeToScreenM + fogStartDepthM;
            RenderSettings.fogEndDistance = eyeToScreenM + Mathf.Max(fogStartDepthM + 0.01f, fogEndDepthM);
        }
    }
}
