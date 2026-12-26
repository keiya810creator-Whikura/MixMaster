#if UNITY_EDITOR && UNITY_IOS
using System.IO;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.iOS.Xcode;

namespace MixMaster.EditorTools
{
    internal static class IosStorePromptsPostprocessor
    {
        [PostProcessBuild]
        private static void ConfigureXcodeProject(BuildTarget target, string buildPath)
        {
            if (target != BuildTarget.iOS) return;

            string plistPath = Path.Combine(buildPath, "Info.plist");
            var plist = new PlistDocument();
            plist.ReadFromFile(plistPath);
            // Change only the user-facing Home Screen name; keep the bundle ID and internal product name.
            plist.root.SetString("CFBundleDisplayName", MobileAppDisplayName.Value);
            plist.root.SetString("NSUserTrackingUsageDescription",
                "関連性の高い広告を表示し、広告の効果を測定するために、端末の広告識別子を使用します。");
            plist.WriteToFile(plistPath);

            string projectPath = PBXProject.GetPBXProjectPath(buildPath);
            var project = new PBXProject();
            project.ReadFromFile(projectPath);
            string frameworkTarget = project.GetUnityFrameworkTargetGuid();
            project.AddFrameworkToProject(frameworkTarget, "AppTrackingTransparency.framework", false);
            project.AddFrameworkToProject(frameworkTarget, "StoreKit.framework", false);
            project.WriteToFile(projectPath);
        }
    }
}
#endif
