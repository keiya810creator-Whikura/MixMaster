#if UNITY_EDITOR && UNITY_ANDROID
using UnityEditor.Android;
using UnityEngine;

namespace MixMaster.EditorTools
{
    // Runs for direct APK/AAB builds and exported Gradle projects.
    internal sealed class AndroidAppDisplayNamePostprocessor : IPostGenerateGradleAndroidProject
    {
        public int callbackOrder => 1000;

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            AndroidGeneratedAppLabel.Apply(path, MobileAppDisplayName.Value);
            Debug.Log("[MixMaster] Android ホーム画面の表示名: " + MobileAppDisplayName.Value);
        }
    }
}
#endif
