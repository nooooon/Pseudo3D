using System.Linq;
using Pseudo3D.DebugTools;
using Pseudo3D.Filtering;
using Pseudo3D.Calibration;
using Pseudo3D.Tracking;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.XR.ARCore;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace Pseudo3D.EditorTools
{
    /// <summary>
    /// ARCore（インカメラの顔トラッキング）の設定とシーンへの組み込みを行う。何度実行してもよい。
    ///   Unity -batchmode -quit -projectPath . -executeMethod Pseudo3D.EditorTools.ArCoreSetup.Run
    /// 1. XR Plug-in Management: Android で ARCore を有効化（ARCore の要求は Optional）
    /// 2. OffAxisTest シーンに AR Session / XR Origin（AR カメラは描画しない）と ArCoreFaceTracker、TrackerSwitcher を追加
    /// </summary>
    public static class ArCoreSetup
    {
        const string ScenePath = "Assets/Pseudo3D/Scenes/OffAxisTest.unity";
        const string XrSettingsPath = "Assets/XR/XRGeneralSettingsPerBuildTarget.asset";
        const string ArCoreLoaderType = "UnityEngine.XR.ARCore.ARCoreLoader";

        [MenuItem("Pseudo3D/Setup ARCore")]
        public static void Run()
        {
            ConfigureXrManagement();
            ConfigureArCoreSettings();
            SetupScene();
            AssetDatabase.SaveAssets();
            Debug.Log("[ArCoreSetup] done");
        }

        static void ConfigureXrManagement()
        {
            if (!EditorBuildSettings.TryGetConfigObject(UnityEngine.XR.Management.XRGeneralSettings.k_SettingsKey, out XRGeneralSettingsPerBuildTarget perTarget) || perTarget == null)
            {
                perTarget = AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>(XrSettingsPath);
                if (perTarget == null)
                {
                    System.IO.Directory.CreateDirectory("Assets/XR");
                    perTarget = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                    AssetDatabase.CreateAsset(perTarget, XrSettingsPath);
                }
                EditorBuildSettings.AddConfigObject(UnityEngine.XR.Management.XRGeneralSettings.k_SettingsKey, perTarget, true);
            }

            if (!perTarget.HasManagerSettingsForBuildTarget(BuildTargetGroup.Android))
                perTarget.CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup.Android);

            var general = perTarget.SettingsForBuildTarget(BuildTargetGroup.Android);
            general.InitManagerOnStart = true;
            EditorUtility.SetDirty(general);

            var manager = perTarget.ManagerSettingsForBuildTarget(BuildTargetGroup.Android);
            bool assigned = XRPackageMetadataStore.IsLoaderAssigned(ArCoreLoaderType, BuildTargetGroup.Android)
                            || XRPackageMetadataStore.AssignLoader(manager, ArCoreLoaderType, BuildTargetGroup.Android);
            Debug.Log($"[ArCoreSetup] ARCore loader assigned: {assigned}");
            EditorUtility.SetDirty(manager);
            EditorUtility.SetDirty(perTarget);
        }

        static void ConfigureArCoreSettings()
        {
            var settings = ARCoreSettings.GetOrCreateSettings();
            // ARCore が使えない端末でも Mock で起動できるよう Optional にする
            settings.requirement = ARCoreSettings.Requirement.Optional;
            EditorUtility.SetDirty(settings);
        }

        static void SetupScene()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            var filter = Object.FindAnyObjectByType<EyePoseFilter>();
            var mock = Object.FindAnyObjectByType<MockTracker>();
            var hud = Object.FindAnyObjectByType<DebugHud>();
            if (filter == null || mock == null)
            {
                Debug.LogError("[ArCoreSetup] EyePoseFilter / MockTracker がシーンにありません");
                return;
            }
            var calibration = AssetDatabase.FindAssets("t:DeviceCalibration")
                .Select(g => AssetDatabase.LoadAssetAtPath<DeviceCalibration>(AssetDatabase.GUIDToAssetPath(g)))
                .FirstOrDefault();

            // AR Session
            var session = Object.FindAnyObjectByType<ARSession>();
            if (session == null)
            {
                var go = new GameObject("AR Session", typeof(ARSession), typeof(ARInputManager));
                session = go.GetComponent<ARSession>();
            }

            // Match Frame Rate を切る（有効だとカメラの新フレームまで毎フレーム待ち、targetFrameRate もカメラ fps に下げられる）。
            // 描画は AppBootstrap の targetFrameRate で回し、カメラとの差は EyePoseFilter の予測で埋める
            session.matchFrameRateRequested = false;
            EditorUtility.SetDirty(session);

            // XR Origin（AR カメラはインカメラの姿勢を受け取るだけで、描画はしない）
            var origin = Object.FindAnyObjectByType<XROrigin>();
            if (origin == null)
            {
                var originGo = new GameObject("XR Origin (AR, not rendered)", typeof(XROrigin), typeof(ARFaceManager));
                origin = originGo.GetComponent<XROrigin>();
                var offset = new GameObject("Camera Offset");
                offset.transform.SetParent(originGo.transform, false);

                var camGo = new GameObject("AR Camera (front)", typeof(Camera), typeof(ARCameraManager), typeof(TrackedPoseDriver));
                camGo.transform.SetParent(offset.transform, false);
                var cam = camGo.GetComponent<Camera>();
                cam.enabled = false; // 描画は OffAxisCamera の Main Camera が担当
                cam.tag = "Untagged";

                var tpd = camGo.GetComponent<TrackedPoseDriver>();
                tpd.positionInput = new InputActionProperty(new InputAction("Position", binding: "<HandheldARInputDevice>/devicePosition"));
                tpd.rotationInput = new InputActionProperty(new InputAction("Rotation", binding: "<HandheldARInputDevice>/deviceRotation"));

                origin.Camera = cam;
                origin.CameraFloorOffsetObject = offset;
            }

            var cameraManager = origin.Camera.GetComponent<ARCameraManager>();
            cameraManager.requestedFacingDirection = CameraFacingDirection.User;
            cameraManager.autoFocusRequested = false;

            var faceManager = origin.GetComponent<ARFaceManager>();
            faceManager.requestedMaximumFaceCount = 1; // ARCore は 1 顔のみ対応（2 以上を指定しても 1）

            // ArCoreFaceTracker（MockTracker と同じ GameObject に置く）
            var trackersGo = mock.gameObject;
            if (!trackersGo.TryGetComponent(out ArCoreFaceTracker arTracker)) arTracker = trackersGo.AddComponent<ArCoreFaceTracker>();
            var so = new SerializedObject(arTracker);
            so.FindProperty("faceManager").objectReferenceValue = faceManager;
            so.FindProperty("cameraManager").objectReferenceValue = cameraManager;
            so.FindProperty("arCameraTransform").objectReferenceValue = origin.Camera.transform;
            so.FindProperty("calibration").objectReferenceValue = calibration;
            so.FindProperty("session").objectReferenceValue = session;
            so.ApplyModifiedPropertiesWithoutUndo();

            // TrackerSwitcher（0: Mock, 1: ARCore。エディタでは Mock、実機では ARCore）
            if (!trackersGo.TryGetComponent(out TrackerSwitcher switcher)) switcher = trackersGo.AddComponent<TrackerSwitcher>();
            var sw = new SerializedObject(switcher);
            sw.FindProperty("eyeFilter").objectReferenceValue = filter;
            var arr = sw.FindProperty("trackers");
            arr.arraySize = 2;
            arr.GetArrayElementAtIndex(0).objectReferenceValue = mock;
            arr.GetArrayElementAtIndex(1).objectReferenceValue = arTracker;
            sw.FindProperty("editorDefaultIndex").intValue = 0;
            sw.FindProperty("deviceDefaultIndex").intValue = 1;
            sw.ApplyModifiedPropertiesWithoutUndo();

            if (hud != null)
            {
                var hs = new SerializedObject(hud);
                hs.FindProperty("trackerSwitcher").objectReferenceValue = switcher;
                hs.ApplyModifiedPropertiesWithoutUndo();
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[ArCoreSetup] scene updated: {ScenePath}");
        }
    }
}
