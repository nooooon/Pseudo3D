using System.Linq;
using Pseudo3D.Calibration;
using Pseudo3D.Content;
using Pseudo3D.DebugTools;
using Pseudo3D.Fallback;
using Pseudo3D.Filtering;
using Pseudo3D.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Pseudo3D.EditorTools
{
    /// <summary>
    /// テスト用コンテンツ（グリッドの箱／浮遊する物体）と、その切り替え・光・フォグをシーンに組み込む。何度実行してもよい。
    ///   Unity -batchmode -quit -projectPath . -executeMethod Pseudo3D.EditorTools.ContentSetup.Run
    /// </summary>
    public static class ContentSetup
    {
        const string ScenePath = "Assets/Pseudo3D/Scenes/OffAxisTest.unity";
        const string SettingsDir = "Assets/Pseudo3D/Settings";
        const string LitMatPath = SettingsDir + "/FloatingLit.mat";
        const string UnlitMatPath = SettingsDir + "/FloatingUnlit.mat";
        const string ViewSettingsPath = SettingsDir + "/ViewSettings.asset";
        const string FallbackSettingsPath = SettingsDir + "/FallbackSettings.asset";

        [MenuItem("Pseudo3D/Setup Content")]
        public static void Run()
        {
            var lit = GetOrCreateMaterial(LitMatPath, "Universal Render Pipeline/Lit");
            var unlit = GetOrCreateMaterial(UnlitMatPath, "Universal Render Pipeline/Unlit");
            var view = AssetDatabase.LoadAssetAtPath<ViewSettings>(ViewSettingsPath);
            if (view == null)
            {
                view = ScriptableObject.CreateInstance<ViewSettings>();
                AssetDatabase.CreateAsset(view, ViewSettingsPath);
            }

            var fallbackSettings = AssetDatabase.LoadAssetAtPath<FallbackSettings>(FallbackSettingsPath);
            if (fallbackSettings == null)
            {
                fallbackSettings = ScriptableObject.CreateInstance<FallbackSettings>();
                AssetDatabase.CreateAsset(fallbackSettings, FallbackSettingsPath);
            }

            ConfigurePipelineAssets();
            SetupScene(lit, unlit, view, fallbackSettings);
            AssetDatabase.SaveAssets();
            Debug.Log("[ContentSetup] done");
        }

        static Material GetOrCreateMaterial(string path, string shaderName)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;
            mat = new Material(Shader.Find(shaderName));
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        static void ConfigurePipelineAssets()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:UniversalRenderPipelineAsset"))
            {
                var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(AssetDatabase.GUIDToAssetPath(guid));
                if (asset == null) continue;
                // 空間は目から 2m 程度まで。影の距離を詰めて影の解像度を上げる（既定の 50m だと影がぼやける）
                asset.shadowDistance = 2.0f;
                // 影のギザギザ対策: 2048 のシャドウマップ＋ソフトシャドウ（実機で 90fps への影響はほぼなし, 2026-12-10）
                asset.mainLightShadowmapResolution = 2048;
                var so = new SerializedObject(asset);
                so.FindProperty("m_SoftShadowsSupported").boolValue = true; // setter が internal のため
                so.ApplyModifiedPropertiesWithoutUndo();
                if (asset.name.StartsWith("Mobile"))
                {
                    // K11 Plus（Adreno 610）で 90fps を安定して出せた組み合わせ（2026-12-10 実測）:
                    // MSAA なし・レンダースケール 0.7・リアルタイムの影あり → GPU 約 15ms、フレーム間隔 11.1ms で一定。
                    // MSAA 2x やスケール 0.8 だと GPU 20ms 超で、11/22ms が混ざりカクついて見える
                    asset.msaaSampleCount = 1;
                    asset.renderScale = 0.7f;
                    // HDR の中間バッファと最後のコピーは重い。暗い場面でポストエフェクトもないので使わない
                    asset.supportsHDR = false;
                }
                EditorUtility.SetDirty(asset);
            }
        }

        static void SetupScene(Material lit, Material unlit, ViewSettings view, FallbackSettings fallbackSettings)
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            // シーンを開くと未参照のアセットがアンロードされ、作ったばかりの参照が null になることがあるので読み直す
            lit = AssetDatabase.LoadAssetAtPath<Material>(LitMatPath);
            unlit = AssetDatabase.LoadAssetAtPath<Material>(UnlitMatPath);
            view = AssetDatabase.LoadAssetAtPath<ViewSettings>(ViewSettingsPath);
            fallbackSettings = AssetDatabase.LoadAssetAtPath<FallbackSettings>(FallbackSettingsPath);

            var offAxis = Object.FindAnyObjectByType<OffAxisCamera>();
            var gridBox = Object.FindAnyObjectByType<GridBox>(FindObjectsInactive.Include);
            var hud = Object.FindAnyObjectByType<DebugHud>();
            var calibration = AssetDatabase.FindAssets("t:DeviceCalibration")
                .Select(g => AssetDatabase.LoadAssetAtPath<DeviceCalibration>(AssetDatabase.GUIDToAssetPath(g)))
                .FirstOrDefault();
            if (offAxis == null || gridBox == null || calibration == null)
            {
                Debug.LogError("[ContentSetup] OffAxisCamera / GridBox / DeviceCalibration が見つかりません");
                return;
            }

            // 見え方の調整（運動視差の強調）
            Set(offAxis, "viewSettings", view);

            // 環境: フォグは Linear（ビルドで Linear フォグのシェーダーが残るよう、シーンでも有効にする）。
            // 開始・終了の距離は実行中に ContentEnvironment が目の距離から決める
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = Color.black;
            RenderSettings.fogStartDistance = 0.75f;
            RenderSettings.fogEndDistance = 1.8f;
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.06f, 0.06f, 0.08f);
            RenderSettings.reflectionIntensity = 0.3f;

            // キーライト（リアルタイム 1 灯、ソフトシャドウ）。左上手前の高めの位置から。
            // 高めにすると影が物体の真下寄りに落ちて浮いている高さが分かりやすく、床で影が引き伸ばされにくい
            var lightGo = GameObject.Find("Key Light") ?? new GameObject("Key Light", typeof(Light));
            var light = lightGo.GetComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1f, 0.96f, 0.9f);
            light.intensity = 1.4f;
            light.shadows = LightShadows.Soft;
            light.shadowStrength = 0.85f;
            light.lightmapBakeType = LightmapBakeType.Realtime;
            lightGo.transform.SetPositionAndRotation(new Vector3(0f, 0.5f, -0.3f), Quaternion.Euler(60f, 25f, 0f));
            RenderSettings.sun = light;

            // グリッドの箱: Unlit なのでライトは消す。フォグは控えめ
            var gridEnv = GetOrAdd<ContentEnvironment>(gridBox.gameObject);
            Set(gridEnv, "offAxisCamera", offAxis);
            Set(gridEnv, "keyLight", light);
            SetBool(gridEnv, "useKeyLight", false);
            SetFloat(gridEnv, "fogStartDepthM", 0.0f);
            SetFloat(gridEnv, "fogEndDepthM", 1.2f);

            // 浮遊する物体
            var floating = Object.FindAnyObjectByType<FloatingObjects>(FindObjectsInactive.Include);
            if (floating == null)
            {
                var go = new GameObject("FloatingSpace", typeof(FloatingObjects));
                floating = go.GetComponent<FloatingObjects>();
            }
            floating.transform.SetPositionAndRotation(offAxis.transform.position, offAxis.transform.rotation);
            Set(floating, "calibration", calibration);
            Set(floating, "litMaterial", lit);
            Set(floating, "unlitMaterial", unlit);
            var floatEnv = GetOrAdd<ContentEnvironment>(floating.gameObject);
            Set(floatEnv, "offAxisCamera", offAxis);
            Set(floatEnv, "keyLight", light);
            SetBool(floatEnv, "useKeyLight", true);
            SetFloat(floatEnv, "fogStartDepthM", 0.05f);
            SetFloat(floatEnv, "fogEndDepthM", 1.1f);

            // 切り替え（0: グリッドの箱, 1: 浮遊する物体。既定は浮遊する物体）
            var switcherGo = GameObject.Find("Content Switcher") ?? new GameObject("Content Switcher");
            var switcher = GetOrAdd<ContentSwitcher>(switcherGo);
            var so = new SerializedObject(switcher);
            var arr = so.FindProperty("contents");
            arr.arraySize = 2;
            arr.GetArrayElementAtIndex(0).objectReferenceValue = gridBox.gameObject;
            arr.GetArrayElementAtIndex(1).objectReferenceValue = floating.gameObject;
            so.FindProperty("defaultIndex").intValue = 1;
            so.ApplyModifiedPropertiesWithoutUndo();

            if (hud != null) Set(hud, "contentSwitcher", switcher);

            // フェイルセーフ: EyePoseFilter → FallbackController → OffAxisCamera
            var filter = Object.FindAnyObjectByType<EyePoseFilter>();
            if (filter != null)
            {
                var fallback = GetOrAdd<FallbackController>(filter.gameObject);
                Set(fallback, "source", filter);
                Set(fallback, "calibration", calibration);
                Set(fallback, "settings", fallbackSettings);
                Set(offAxis, "eyeSource", fallback);
                if (hud != null) Set(hud, "fallback", fallback);
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[ContentSetup] scene updated: {ScenePath}");
        }

        static T GetOrAdd<T>(GameObject go) where T : Component =>
            go.TryGetComponent(out T c) ? c : go.AddComponent<T>();

        static void Set(Object target, string prop, Object value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(prop).objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetBool(Object target, string prop, bool value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(prop).boolValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetFloat(Object target, string prop, float value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(prop).floatValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
