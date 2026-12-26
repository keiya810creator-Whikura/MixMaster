#if UNITY_EDITOR || MIXMASTER_BUILD_NAME_TEST
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace MixMaster.EditorTools
{
    // Edit the generated Gradle project only, never the source project settings.
    // Unity 6.1 supplies the unityLibrary module path to the build callback.
    // A root path is accepted as well to make exported project verification easy.
    internal static class AndroidGeneratedAppLabel
    {
        private static readonly XNamespace Android = "http://schemas.android.com/apk/res/android";
        private const string Launcher = "android.intent.category.LAUNCHER";
        private const string LeanbackLauncher = "android.intent.category.LEANBACK_LAUNCHER";
        private const string Main = "android.intent.action.MAIN";

        internal static void Apply(string generatedPath, string displayName)
        {
            string normalizedPath = Path.GetFullPath(generatedPath)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var root = Directory.Exists(Path.Combine(normalizedPath, "launcher"))
                ? normalizedPath
                : Path.GetDirectoryName(normalizedPath);
            var launcherMain = Path.Combine(root, "launcher", "src", "main");
            var libraryMain = Path.Combine(root, "unityLibrary", "src", "main");
            var launcherManifest = Path.Combine(launcherMain, "AndroidManifest.xml");
            var libraryManifest = Path.Combine(libraryMain, "AndroidManifest.xml");
            if (!File.Exists(launcherManifest) || !File.Exists(libraryManifest))
                throw new InvalidOperationException("Unity の Android 生成マニフェストが見つかりません。");

            var launcher = XDocument.Load(launcherManifest, LoadOptions.PreserveWhitespace);
            var library = XDocument.Load(libraryManifest, LoadOptions.PreserveWhitespace);
            var launcherApp = launcher.Root?.Element("application");
            var libraryApp = library.Root?.Element("application");
            if (launcherApp == null || libraryApp == null)
                throw new InvalidOperationException("Android の application 要素が見つかりません。");

            // Normally Unity generates android:label="@string/app_name" on the
            // launcher application. Keep resource references (and manifest merge
            // instructions) intact; set the actual value in resources instead.
            if (launcherApp.Attribute(Android + "label") == null &&
                libraryApp.Attribute(Android + "label") == null)
                launcherApp.SetAttributeValue(Android + "label", "@string/app_name");

            var names = new HashSet<string>(StringComparer.Ordinal);
            PatchApplication(launcherApp, displayName, names);
            PatchApplication(libraryApp, displayName, names);

            foreach (string name in names)
            {
                // Preserve the existing locale variants; all of the app's own
                // launcher labels should use the same Japanese product name.
                RewriteStrings(Path.Combine(libraryMain, "res"), name, displayName);
                string launcherRes = Path.Combine(launcherMain, "res");
                bool hasDefault = RewriteStrings(launcherRes, name, displayName);
                if (!hasDefault)
                {
                    string folder = Path.Combine(launcherRes, "values");
                    Directory.CreateDirectory(folder);
                    string file = Path.Combine(folder, "mixmaster_display_name.xml");
                    var doc = File.Exists(file) ? XDocument.Load(file) :
                        new XDocument(new XElement("resources"));
                    doc.Root.Add(new XElement("string", new XAttribute("name", name), displayName));
                    doc.Save(file);
                }
            }
            launcher.Save(launcherManifest, SaveOptions.DisableFormatting);
            library.Save(libraryManifest, SaveOptions.DisableFormatting);
        }

        private static void PatchApplication(XElement app, string displayName, HashSet<string> names)
        {
            PatchLabel(app, displayName, names);
            foreach (var activity in app.Elements().Where(e => e.Name.LocalName == "activity" ||
                         e.Name.LocalName == "activity-alias"))
            {
                var filters = activity.Elements("intent-filter").Where(IsLauncher).ToArray();
                if (filters.Length == 0) continue;
                // Absent labels inherit the application/parent activity label.
                // Explicit labels must also become the display name.
                PatchLabel(activity, displayName, names);
                foreach (var filter in filters)
                    PatchLabel(filter, displayName, names);
            }
        }

        private static bool IsLauncher(XElement filter) =>
            filter.Elements("action").Any(a => (string)a.Attribute(Android + "name") == Main) &&
            filter.Elements("category").Any(c =>
                (string)c.Attribute(Android + "name") == Launcher ||
                (string)c.Attribute(Android + "name") == LeanbackLauncher);

        private static void PatchLabel(XElement element, string displayName, HashSet<string> names)
        {
            var attribute = element.Attribute(Android + "label");
            if (attribute == null) return;
            const string prefix = "@string/";
            if (attribute.Value.StartsWith(prefix, StringComparison.Ordinal))
            {
                string name = attribute.Value.Substring(prefix.Length);
                if (name.Length == 0 || name.Any(c => !char.IsLetterOrDigit(c) && c != '_'))
                    throw new InvalidOperationException("Android の表示名リソースが不正です: " + name);
                names.Add(name);
            }
            else
            {
                // Also handle literal names on older generated projects.
                attribute.Value = displayName;
            }
        }

        private static bool RewriteStrings(string resDirectory, string name, string displayName)
        {
            if (!Directory.Exists(resDirectory)) return false;
            bool hasDefault = false;
            foreach (string folder in Directory.GetDirectories(resDirectory, "values*"))
            {
                string folderName = Path.GetFileName(folder);
                if (folderName != "values" && !folderName.StartsWith("values-", StringComparison.Ordinal))
                    continue;
                foreach (string file in Directory.GetFiles(folder, "*.xml"))
                {
                    var doc = XDocument.Load(file, LoadOptions.PreserveWhitespace);
                    if (doc.Root?.Name != "resources") continue;
                    bool changed = false;
                    foreach (var str in doc.Root.Elements().Where(e =>
                        (e.Name == "string" || (e.Name == "item" && (string)e.Attribute("type") == "string")) &&
                        (string)e.Attribute("name") == name))
                    {
                        if (folderName == "values") hasDefault = true;
                        if (str.Value == displayName && !str.HasElements) continue;
                        str.Value = displayName;
                        changed = true;
                    }
                    if (changed) doc.Save(file, SaveOptions.DisableFormatting);
                }
            }
            return hasDefault;
        }
    }
}
#endif
