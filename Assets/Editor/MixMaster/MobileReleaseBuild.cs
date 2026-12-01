#if UNITY_EDITOR
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace MixMaster.EditorTools
{
    internal static class MobileReleaseBuild
    {
        [MenuItem("MixMaster/ビルド/Android Google Play用AAB")]
        private static void BuildAndroid()
        {
            if (!CanBuild(BuildTargetGroup.Android, BuildTarget.Android, "Android")) return;
            if (!PlayerSettings.Android.useCustomKeystore ||
                string.IsNullOrWhiteSpace(PlayerSettings.Android.keystoreName) ||
                string.IsNullOrWhiteSpace(PlayerSettings.Android.keyaliasName) ||
                string.IsNullOrEmpty(PlayerSettings.Android.keystorePass) ||
                string.IsNullOrEmpty(PlayerSettings.Android.keyaliasPass))
            {
                Debug.LogError("Player Settings → Android → Publishing Settings で、Google Play用のアップロード鍵とパスワードを設定してください。");
                return;
            }

            bool previousBundle = EditorUserBuildSettings.buildAppBundle;
            bool previousExport = EditorUserBuildSettings.exportAsGoogleAndroidProject;
            try
            {
                EditorUserBuildSettings.buildAppBundle = true;
                EditorUserBuildSettings.exportAsGoogleAndroidProject = false;
                BuildRelease(BuildTargetGroup.Android, BuildTarget.Android, "Android", "MixMaster.aab");
            }
            finally
            {
                EditorUserBuildSettings.buildAppBundle = previousBundle;
                EditorUserBuildSettings.exportAsGoogleAndroidProject = previousExport;
            }
        }

        [MenuItem("MixMaster/ビルド/iOS Xcodeプロジェクト")]
        private static void ExportIOS()
        {
            if (!CanBuild(BuildTargetGroup.iOS, BuildTarget.iOS, "iOS")) return;
            BuildRelease(BuildTargetGroup.iOS, BuildTarget.iOS, "iOS", null);
        }

        private static bool CanBuild(BuildTargetGroup group, BuildTarget target, string platformName)
        {
            if (!BuildPipeline.IsBuildTargetSupported(group, target))
            {
                Debug.LogError($"Unity Hubから現在のエディターに{platformName}のBuild Supportを追加してください。");
                return false;
            }

            // Unity must reimport assets and recompile for the platform before invoking BuildPlayer.
            if (EditorUserBuildSettings.activeBuildTarget != target)
            {
                Debug.LogError($"File → Build Profiles で{platformName}をアクティブにしてから実行してください。");
                return false;
            }

            return true;
        }

        private static void BuildRelease(BuildTargetGroup group, BuildTarget target, string platformName,
            string fileName)
        {
            string[] scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled)
                .Select(scene => scene.path).ToArray();
            if (scenes.Length == 0)
            {
                Debug.LogError("Build ProfilesのScene Listでビルド対象のシーンを有効にしてください。");
                return;
            }

            string timestamp = DateTime.Now.ToString("yyyyMMdd-HHmmssfff", CultureInfo.InvariantCulture);
            string project = Path.GetDirectoryName(Application.dataPath);
            string directory = Path.Combine(project, "Builds", platformName, timestamp);
            Directory.CreateDirectory(directory);
            string output = fileName == null ? directory : Path.Combine(directory, fileName);

            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                targetGroup = group,
                target = target,
                scenes = scenes,
                locationPathName = output,
                options = BuildOptions.None
            });

            BuildResult result = report != null ? report.summary.result : BuildResult.Failed;
            if (result == BuildResult.Succeeded)
            {
                Debug.Log($"ビルドを出力しました。 {output}");
                EditorUtility.RevealInFinder(output);
            }
            else if (result == BuildResult.Failed)
            {
                Debug.LogError($"ビルドに失敗しました。Unity Consoleで{platformName}のビルドエラーを確認してください。");
            }
        }
    }
}
#endif
