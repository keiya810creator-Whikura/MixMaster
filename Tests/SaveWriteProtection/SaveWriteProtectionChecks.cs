using System;
using System.IO;
using MixMaster.Core;

string directory = Path.Combine(Path.GetTempPath(), "MixMasterSaveTests-" + Guid.NewGuid());
string path = Path.Combine(directory, "save.json");
int checks = 0;

void Check(bool condition, string label)
{
    if (!condition) throw new InvalidOperationException(label);
    checks++;
}

try
{
    var fresh = new SaveFileWriteGuard();
    Check(fresh.TryWrite(path, "fresh"), "new save allowed");
    Check(File.ReadAllText(path) == "fresh" && !File.Exists(path + ".bak"), "no previous version");
    Check(fresh.TryWrite(path, "second"), "ordinary save allowed");
    Check(File.ReadAllText(path) == "second" && File.ReadAllText(path + ".bak") == "fresh", "normal rotation");

    File.WriteAllText(path, "unreadable primary");
    File.WriteAllText(path + ".bak", "unreadable backup");
    File.WriteAllText(path + ".tmp", "existing temp");
    var corrupted = new SaveFileWriteGuard();
    corrupted.Protect();
    Check(corrupted.IsWriteProtected && !corrupted.TryWrite(path, "default progress"), "write blocked");
    corrupted.OnLoadSucceeded(false);
    Check(!corrupted.TryWrite(path, "another request"), "protection stays latched for the session");
    Check(File.ReadAllText(path) == "unreadable primary", "primary preserved");
    Check(File.ReadAllText(path + ".bak") == "unreadable backup", "backup preserved");
    Check(File.ReadAllText(path + ".tmp") == "existing temp", "temp preserved");

    File.WriteAllText(path + ".bak", "valid fallback");
    var recovered = new SaveFileWriteGuard();
    recovered.OnLoadSucceeded(true);
    // Force the final copy to fail. A subsequent retry must still keep
    // the verified backup, not rotate an invalid primary over it.
    File.Delete(path);
    Directory.CreateDirectory(path);
    bool writeFailed;
    try
    {
        recovered.TryWrite(path, "failed repair");
        writeFailed = false;
    }
    catch (IOException) { writeFailed = true; }
    catch (UnauthorizedAccessException) { writeFailed = true; }
    Check(writeFailed && File.ReadAllText(path + ".bak") == "valid fallback", "backup preserved after failed repair");
    Directory.Delete(path);
    File.WriteAllText(path, "corrupt primary still on disk");
    Check(recovered.TryWrite(path, "recovered"), "repair succeeds on retry");
    Check(File.ReadAllText(path + ".bak") == "valid fallback", "fallback not replaced by corrupt primary");
    Check(recovered.TryWrite(path, "updated"), "later save succeeds");
    Check(File.ReadAllText(path) == "updated" && File.ReadAllText(path + ".bak") == "recovered", "normal rotation resumes");
    Console.WriteLine($"Save write protection: {checks} checks passed.");
}
finally
{
    Directory.Delete(directory, true);
}
