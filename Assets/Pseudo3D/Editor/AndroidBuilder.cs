using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Pseudo3D.EditorTools
{
    /// <summary>
    /// Android の APK を作る。メニューからも、コマンドラインからも使える。
    ///   Unity -batchmode -quit -projectPath . -executeMethod Pseudo3D.EditorTools.AndroidBuilder.BuildDevelopment
    /// 出力: Builds/Android/Pseudo3D.apk（Git 管理外）
    /// </summary>
    public static class AndroidBuilder
    {
        const string OutputPath = "Builds/Android/Pseudo3D.apk";

        [MenuItem("Pseudo3D/Build Android (Development)")]
        public static void BuildDevelopment() => Build(BuildOptions.Development);

        [MenuItem("Pseudo3D/Build Android (Release)")]
        public static void BuildRelease() => Build(BuildOptions.None);

        static void Build(BuildOptions options)
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            {
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
            }
            EditorUserBuildSettings.buildAppBundle = false;

            string[] scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (scenes.Length == 0) throw new InvalidOperationException("Build Settings に有効なシーンがありません");

            Directory.CreateDirectory(Path.GetDirectoryName(OutputPath));
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = OutputPath,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = options,
            });

            var summary = report.summary;
            Debug.Log($"[AndroidBuilder] {summary.result} {summary.outputPath} " +
                      $"{summary.totalSize / (1024f * 1024f):F1} MB, {summary.totalTime.TotalSeconds:F0} s, errors={summary.totalErrors}");

            if (Application.isBatchMode)
            {
                EditorApplication.Exit(summary.result == BuildResult.Succeeded ? 0 : 1);
            }
        }
    }
}
