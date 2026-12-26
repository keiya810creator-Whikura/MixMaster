#if UNITY_EDITOR || MIXMASTER_BUILD_NAME_TEST
namespace MixMaster.EditorTools
{
    internal static class MobileAppDisplayName
    {
        // Keep PlayerSettings.productName and companyName unchanged: both affect
        // the Editor's persistentDataPath and PlayerPrefs locations.
        internal const string Value = "ミックステイマー";
    }
}
#endif
