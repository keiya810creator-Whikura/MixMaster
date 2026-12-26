using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using MixMaster.EditorTools;

internal static class Program
{
    private static readonly XNamespace Android = "http://schemas.android.com/apk/res/android";
    private const string Namespace = "xmlns:android=\"http://schemas.android.com/apk/res/android\"";
    private const string LauncherFilter =
        "<intent-filter><action android:name=\"android.intent.action.MAIN\"/>" +
        "<category android:name=\"android.intent.category.LAUNCHER\"/></intent-filter>";
    private const string Package = "com.whikura.mixmaster";
    private static int checks;

    private static void Main()
    {
        string temp = Path.Combine(Path.GetTempPath(), "MixMaster-app-name-" + Guid.NewGuid().ToString("N"));
        try
        {
            ResourceLabels(Path.Combine(temp, "resources"));
            LiteralLabels(Path.Combine(temp, "literal"));
            MissingLabels(Path.Combine(temp, "missing"));
            Console.WriteLine(checks + " mobile display-name checks passed.");
        }
        finally
        {
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
        }
    }

    private static string MainDir(string root, string module) =>
        Path.Combine(root, module, "src", "main");

    private static void Write(string path, string contents)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, contents);
    }

    private static string Manifest(string module, string appAttributes, string children = "") =>
        "<manifest " + Namespace + " package=\"" + module + "\">" +
        "<uses-permission android:name=\"com.google.android.gms.permission.AD_ID\"/>" +
        "<application " + appAttributes + " android:icon=\"@mipmap/app_icon\">" + children +
        "</application></manifest>";

    private static void ResourceLabels(string root)
    {
        string launcher = MainDir(root, "launcher");
        string library = MainDir(root, "unityLibrary");
        string launchManifest = Path.Combine(launcher, "AndroidManifest.xml");
        string libManifest = Path.Combine(library, "AndroidManifest.xml");
        Write(launchManifest, Manifest(Package, "android:label=\"@string/app_name\""));
        Write(libManifest, Manifest("com.unity3d.player", "",
            "<activity android:name=\"UnityPlayerGameActivity\" android:label=\"@string/game_label\">" +
            LauncherFilter + "</activity><activity android:name=\"PurchaseActivity\" android:label=\"Purchase\"/>" +
            "<meta-data android:name=\"com.google.android.gms.ads.APPLICATION_ID\" android:value=\"test-ad-id\"/>"));
        string launcherStrings = Path.Combine(launcher, "res", "values", "strings.xml");
        string japaneseStrings = Path.Combine(launcher, "res", "values-ja", "strings.xml");
        string libraryStrings = Path.Combine(library, "res", "values", "strings.xml");
        Write(launcherStrings, "<resources><string name=\"app_name\">MixMaster</string>" +
            "<string name=\"other_text\">keep</string></resources>");
        Write(japaneseStrings, "<resources><string name=\"app_name\">ミックスマスター</string></resources>");
        Write(libraryStrings, "<resources><item type=\"string\" name=\"game_label\">MixMaster</item></resources>");

        AndroidGeneratedAppLabel.Apply(Path.Combine(root, "unityLibrary") + Path.DirectorySeparatorChar,
            MobileAppDisplayName.Value);
        Check(Label(launcherStrings, "app_name") == MobileAppDisplayName.Value, "launcher default label");
        Check(Label(japaneseStrings, "app_name") == MobileAppDisplayName.Value, "localized label");
        Check(Label(libraryStrings, "game_label") == MobileAppDisplayName.Value, "library launcher activity label");
        string fallback = Path.Combine(launcher, "res", "values", "mixmaster_display_name.xml");
        Check(Label(fallback, "game_label") == MobileAppDisplayName.Value, "launcher overlay resource");
        Check(Label(launcherStrings, "other_text") == "keep", "unrelated resource");
        var launcherDoc = XDocument.Load(launchManifest);
        var libraryDoc = XDocument.Load(libManifest);
        Check((string)launcherDoc.Root.Attribute("package") == Package, "package unchanged");
        Check((string)launcherDoc.Root.Element("application").Attribute(Android + "icon") ==
            "@mipmap/app_icon", "icon unchanged");
        Check((string)launcherDoc.Root.Element("uses-permission").Attribute(Android + "name") ==
            "com.google.android.gms.permission.AD_ID", "permission unchanged");
        Check((string)launcherDoc.Root.Element("application").Attribute(Android + "label") ==
            "@string/app_name", "manifest resource reference unchanged");
        Check((string)libraryDoc.Descendants("activity").Last().Attribute(Android + "label") ==
            "Purchase", "non-launch activity unchanged");
        Check((string)libraryDoc.Descendants("meta-data").Single().Attribute(Android + "value") ==
            "test-ad-id", "advertising metadata unchanged");

        AndroidGeneratedAppLabel.Apply(root, MobileAppDisplayName.Value);
        Check(XDocument.Load(fallback).Root.Elements("string").Count() == 1, "incremental build does not duplicate");
    }

    private static void LiteralLabels(string root)
    {
        string launcher = Path.Combine(MainDir(root, "launcher"), "AndroidManifest.xml");
        string library = Path.Combine(MainDir(root, "unityLibrary"), "AndroidManifest.xml");
        Write(launcher, Manifest(Package, "android:label=\"MixMaster\""));
        Write(library, Manifest("com.unity3d.player", "android:label=\"MixMaster\"",
            "<activity android:name=\"UnityPlayerActivity\" android:label=\"MixMaster\">" +
            LauncherFilter + "</activity>"));
        AndroidGeneratedAppLabel.Apply(root, MobileAppDisplayName.Value);
        Check((string)XDocument.Load(launcher).Root.Element("application").Attribute(Android + "label") ==
            MobileAppDisplayName.Value, "literal app label");
        Check((string)XDocument.Load(library).Descendants("activity").Single().Attribute(Android + "label") ==
            MobileAppDisplayName.Value, "literal activity label");
    }

    private static void MissingLabels(string root)
    {
        string launcher = Path.Combine(MainDir(root, "launcher"), "AndroidManifest.xml");
        string library = Path.Combine(MainDir(root, "unityLibrary"), "AndroidManifest.xml");
        Write(launcher, Manifest(Package, ""));
        Write(library, Manifest("com.unity3d.player", ""));
        AndroidGeneratedAppLabel.Apply(root, MobileAppDisplayName.Value);
        Check((string)XDocument.Load(launcher).Root.Element("application").Attribute(Android + "label") ==
            "@string/app_name", "application label fallback");
        Check(Label(Path.Combine(MainDir(root, "launcher"), "res", "values", "mixmaster_display_name.xml"),
            "app_name") == MobileAppDisplayName.Value, "default resource created");
    }

    private static string Label(string resource, string name) =>
        XDocument.Load(resource).Root.Elements().Single(e => (string)e.Attribute("name") == name).Value;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        checks++;
    }
}
