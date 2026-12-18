using System.IO;

namespace MixMaster.Core
{
    /// <summary>
    /// Fails closed for the lifetime of a manager after an existing save
    /// cannot be restored. All save entry points share this file write gate.
    /// </summary>
    internal sealed class SaveFileWriteGuard
    {
        private bool preserveBackup;
        internal bool IsWriteProtected { get; private set; }

        internal void Protect() => IsWriteProtected = true;

        internal void OnLoadSucceeded(bool recoveredFromBackup) =>
            preserveBackup = recoveredFromBackup;

        internal bool TryWrite(string path, string json)
        {
            if (IsWriteProtected)
                return false;

            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + ".tmp";
            File.WriteAllText(temp, json);

            // The old primary can be invalid after fallback. Retain the
            // known recovery files until a new primary has been saved.
            if (!preserveBackup && File.Exists(path))
                File.Copy(path, path + ".bak", true);

            File.Copy(temp, path, true);
            preserveBackup = false;
            return true;
        }
    }
}
