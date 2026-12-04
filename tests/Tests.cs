using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UIVault;

static partial class Tests
{
    static int fails;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "PASS " : "FAIL ") + what); if (!ok) fails++; }

    static void Write(string path, string text) { Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllText(path, text); }

    static int Main()
    {
        string root = Path.Combine(Path.GetTempPath(), "uiv-test-" + Guid.NewGuid().ToString("N"));
        string wow = Path.Combine(root, "World of Warcraft");
        string retail = Path.Combine(wow, "_retail_");
        Write(Path.Combine(retail, "Interface/AddOns/WarbandAccountant/WarbandAccountant.toc"), "## Title: WA");
        Write(Path.Combine(retail, "Interface/AddOns/GuildPins/core.lua"), "print('hi')");
        Directory.CreateDirectory(Path.Combine(retail, "Interface/AddOns/EmptyOne"));
        Write(Path.Combine(retail, "WTF/Config.wtf"), "SET gxApi \"D3D12\"");
        Write(Path.Combine(retail, "WTF/Account/HEPH/character-list-order.txt"), "ORDER: Hephaistios, Alt1, Alt2");
        Write(Path.Combine(retail, "WTF/Account/HEPH/character-list-order.txt.old"), "ORDER (old): Alt1, Hephaistios");
        File.SetLastWriteTime(Path.Combine(retail, "WTF/Account/HEPH/character-list-order.txt"), new DateTime(2026, 11, 1, 12, 0, 0));
        Write(Path.Combine(retail, "WTF/Account/HEPH/SavedVariables/WarbandAccountant.lua"), "WA_DB = { gold = 1 }");
        Directory.CreateDirectory(Path.Combine(wow, "_classic_era_", "WTF"));
        Directory.CreateDirectory(Path.Combine(wow, "_retail_", "Cache"));
        Directory.CreateDirectory(Path.Combine(wow, "Data"));

        // Flavor detection
        var fl = BackupEngine.FindFlavors(wow);
        Check(fl.Count == 2 && fl[0].Folder == "_retail_" && fl[1].Folder == "_classic_era_", "FindFlavors finds retail first + classic era, ignores Data: " + string.Join(", ", fl.Select(f => f.Display)));
        var self = BackupEngine.FindFlavors(retail);
        Check(self.Count == 1 && self[0].Folder == "" && self[0].Label == "retail", "Root that IS a game dir is detected as 'this folder'");

        // Backup
        string dest = Path.Combine(root, "backups");
        var skipped = new List<string>();
        string zip = BackupEngine.CreateBackup(retail, "retail", true, true, dest, BackupEngine.Prefix, null, CancellationToken.None, skipped);
        Check(File.Exists(zip) && !File.Exists(zip + ".partial"), "Backup zip created: " + Path.GetFileName(zip));
        using (var z = ZipFile.OpenRead(zip))
        {
            var names = z.Entries.Select(e => e.FullName).ToList();
            Check(names.Contains("Interface/AddOns/GuildPins/core.lua") && names.Contains("WTF/Account/HEPH/SavedVariables/WarbandAccountant.lua"), "Zip has forward-slash relative paths");
            Check(names.Contains("Interface/AddOns/EmptyOne/"), "Empty folders preserved");
            Check(names.Contains("uivault.json") && !names.Any(n => n.StartsWith("Cache")), "Manifest present, Cache excluded");
        }
        var info = BackupEngine.Inspect(zip);
        Check(info.HasInterface && info.HasWtf && info.Label == "retail" && info.FileCount >= 4, "Inspect reads contents + manifest label");
        var bn = BackupName.Parse(Path.GetFileName(zip));
        Check(bn != null && bn.Label == "retail" && !bn.IsPreRestore, "File name parses back");
        var pre = BackupName.Parse("UIVault-PreRestore_classic_era_2026-12-02_18-00-00.zip");
        Check(pre != null && pre.IsPreRestore && pre.Label == "classic_era", "Pre-restore name with underscores in label parses");

        // Locked file is read with FileShare.ReadWrite (WoW-style open handle)
        using (var locked = new FileStream(Path.Combine(retail, "WTF/Config.wtf"), FileMode.Open, FileAccess.ReadWrite, FileShare.Read))
        {
            var z2 = BackupEngine.CreateBackup(retail, "retail2", false, true, dest, BackupEngine.Prefix, null, CancellationToken.None, skipped);
            Check(File.Exists(z2), "Backup works while a file is held open");
            File.Delete(z2);
        }

        // Restore: change things, then restore
        File.WriteAllText(Path.Combine(retail, "WTF/Account/HEPH/SavedVariables/WarbandAccountant.lua"), "WA_DB = { gold = 999 }");
        Write(Path.Combine(retail, "Interface/AddOns/JunkAddon/junk.lua"), "junk");
        File.WriteAllText(Path.Combine(retail, "WTF/Account/HEPH/character-list-order.txt"), "ORDER: brand new list made by the game");
        int verifiedCount = BackupEngine.Restore(zip, retail, true, true, null, CancellationToken.None);
        Check(verifiedCount >= 4, "Restore verifies every restored file against the backup (" + verifiedCount + " checked)");
        Check(File.ReadAllText(Path.Combine(retail, "WTF/Account/HEPH/SavedVariables/WarbandAccountant.lua")).Contains("gold = 1 "), "Restore brings back old SavedVariables");
        Check(File.ReadAllText(Path.Combine(retail, "WTF/Account/HEPH/character-list-order.txt")) == "ORDER: Hephaistios, Alt1, Alt2", "character-list-order.txt restored exactly");
        Check((DateTime.Now - File.GetLastWriteTime(Path.Combine(retail, "WTF/Account/HEPH/character-list-order.txt"))).TotalMinutes < 5, "Restored files are dated now, so WoW keeps them over its server copy");
        Check(!Directory.Exists(Path.Combine(retail, "Interface/AddOns/JunkAddon")), "Restore removes addons that weren't in the backup");
        Check(Directory.Exists(Path.Combine(retail, "Interface/AddOns/EmptyOne")), "Restore recreates empty folders");
        Check(!Directory.GetDirectories(retail).Any(d => d.Contains(".uivault-old-") || d.Contains(".uvold")), "No leftover .uivault-old folders");
        Check(Directory.Exists(Path.Combine(retail, "Cache")), "Restore leaves other folders (Cache) alone");

        // Restore only WTF
        Write(Path.Combine(retail, "Interface/AddOns/KeepMe/a.lua"), "x");
        BackupEngine.Restore(zip, retail, false, true, null, CancellationToken.None);
        Check(Directory.Exists(Path.Combine(retail, "Interface/AddOns/KeepMe")), "WTF-only restore leaves Interface untouched");

        // Rollback on a bad zip (path traversal entry)
        string evil = Path.Combine(root, "evil.zip");
        using (var z = ZipFile.Open(evil, ZipArchiveMode.Create))
        {
            using (var w = new StreamWriter(z.CreateEntry("WTF/ok.txt").Open())) w.Write("ok");
            using (var w = new StreamWriter(z.CreateEntry("WTF/../../escape.txt").Open())) w.Write("bad");
        }
        string before = File.ReadAllText(Path.Combine(retail, "WTF/Config.wtf"));
        try { BackupEngine.Restore(evil, retail, true, true, null, CancellationToken.None); Check(false, "Unsafe zip should throw"); }
        catch (InvalidDataException) { Check(true, "Unsafe path in zip is rejected"); }
        Check(File.Exists(Path.Combine(retail, "WTF/Config.wtf")) && File.ReadAllText(Path.Combine(retail, "WTF/Config.wtf")) == before, "Rollback restores the original WTF after failure");
        Check(!File.Exists(Path.Combine(wow, "escape.txt")) && !File.Exists(Path.Combine(root, "escape.txt")), "Nothing escaped the game folder");

        // Cancel mid-restore rolls back too
        var cts = new CancellationTokenSource(); cts.Cancel();
        try { BackupEngine.Restore(zip, retail, true, true, null, cts.Token); }
        catch (OperationCanceledException) { }
        Check(Directory.Exists(Path.Combine(retail, "Interface/AddOns/KeepMe")), "Cancelled restore rolls back Interface");

        // In-place restore (used when an addon manager is watching the folder and it can't be renamed)
        File.WriteAllText(Path.Combine(retail, "WTF/Account/HEPH/SavedVariables/WarbandAccountant.lua"), "WA_DB = { gold = 777 }");
        Write(Path.Combine(retail, "Interface/AddOns/InstalledLater/x.lua"), "later");
        BackupEngine.Restore(zip, retail, true, true, null, CancellationToken.None, true);
        Check(File.ReadAllText(Path.Combine(retail, "WTF/Account/HEPH/SavedVariables/WarbandAccountant.lua")).Contains("gold = 1 "), "In-place restore brings back old SavedVariables");
        Check(!File.Exists(Path.Combine(retail, "Interface/AddOns/InstalledLater/x.lua")), "In-place restore removes files not in the backup");
        Check(Directory.Exists(Path.Combine(retail, "Interface/AddOns/EmptyOne")), "In-place restore recreates empty folders");
        Check(!Directory.GetDirectories(retail).Any(d => d.Contains(".uivault-old-") || d.Contains(".uvold")), "In-place restore cleans up its safety copy");

        // In-place rollback: cancel partway through, everything must be exactly as before
        for (int i = 0; i < 80; i++) Write(Path.Combine(retail, "Interface/AddOns/Big/f" + i + ".lua"), "orig" + i);
        string bigZip = BackupEngine.CreateBackup(retail, "big", true, true, dest, BackupEngine.Prefix, null, CancellationToken.None, null);
        for (int i = 0; i < 80; i++) File.WriteAllText(Path.Combine(retail, "Interface/AddOns/Big/f" + i + ".lua"), "changed" + i);
        Write(Path.Combine(retail, "Interface/AddOns/Extra/e.lua"), "extra");
        var snapshot = Snapshot(retail);
        var cts3 = new CancellationTokenSource();
        try { BackupEngine.Restore(bigZip, retail, true, true, new SyncProgress(p => { if (p.Fraction > 0.2) cts3.Cancel(); }), cts3.Token, true); Check(false, "should have cancelled"); }
        catch (OperationCanceledException) { }
        Check(Snapshot(retail) == snapshot, "Cancelled in-place restore puts every file back exactly");
        Check(!Directory.GetDirectories(retail).Any(d => d.Contains(".uivault-old-") || d.Contains(".uvold")), "Rollback cleans up its safety copy");
        File.Delete(bigZip);

        // Updater helpers
        Check(Updater.IsNewer(Updater.ParseTag("v0.0.0.7"), new Version(0, 0, 0, 6)), "v0.0.0.7 is newer than 0.0.0.6");
        Check(!Updater.IsNewer(Updater.ParseTag("v0.0.0.6"), new Version(0, 0, 0, 6)), "Same version is not an update");
        Check(Updater.IsNewer(Updater.ParseTag("v0.1"), new Version(0, 0, 0, 9)) && !Updater.IsNewer(Updater.ParseTag("junk"), new Version(0, 0, 0, 1)), "Short tags and junk tags handled");
        Check(Updater.ParseShaFile("ABCDEF0123456789abcdef0123456789ABCDEF0123456789abcdef0123456789  UIVault.zip\n") == "abcdef0123456789abcdef0123456789abcdef0123456789abcdef0123456789", "Checksum file parsed");
        Check(Updater.ParseShaFile("not a hash") == null, "Bad checksum file rejected");

        // Another program rewrites a file during the restore (like the TSM desktop app with AppData.lua)
        Write(Path.Combine(retail, "Interface/AddOns/TradeSkillMaster_AppHelper/AppData.lua"), "prices v1");
        string tsmZip = BackupEngine.CreateBackup(retail, "tsm", true, false, dest, BackupEngine.Prefix, null, CancellationToken.None, null);
        string appData = Path.Combine(retail, "Interface/AddOns/TradeSkillMaster_AppHelper/AppData.lua");
        var others = new List<string>();
        bool wroteIt = false;
        BackupEngine.Restore(tsmZip, retail, true, false, new SyncProgress(p =>
        {
            if (!wroteIt && File.Exists(appData) && p.Text.StartsWith("Restoring")) { File.WriteAllText(appData, "prices v2 from TSM app"); File.SetLastWriteTime(appData, DateTime.Now.AddSeconds(5)); wroteIt = true; }
        }), CancellationToken.None, false, others);
        Check(wroteIt && others.Count == 1 && others[0].EndsWith("AppData.lua"), "A file rewritten by another program during restore is reported, not treated as an error");
        Check(File.ReadAllText(appData) == "prices v2 from TSM app", "...and its newer version is kept");
        File.Delete(tsmZip);

        // A file that differs WITHOUT anyone touching its date is a real problem: undo everything
        string before2 = Snapshot(retail);
        bool tampered = false;
        try
        {
            string tsmZip2 = BackupEngine.CreateBackup(retail, "tsm2", true, false, dest, BackupEngine.Prefix, null, CancellationToken.None, null);
            Write(Path.Combine(retail, "Interface/AddOns/Changed/c.lua"), "before restore");
            before2 = Snapshot(retail);
            BackupEngine.Restore(tsmZip2, retail, true, false, new SyncProgress(p =>
            {
                if (!tampered && p.Text.StartsWith("Checking") || (!tampered && p.Text.StartsWith("Restoring") && p.Fraction >= 1))
                {
                    var stamp = File.GetLastWriteTime(appData);
                    File.WriteAllText(appData, "corrupted!!");
                    File.SetLastWriteTime(appData, stamp);
                    tampered = true;
                }
            }), CancellationToken.None, false, null);
            Check(false, "silent corruption should fail the restore");
        }
        catch (BackupEngine.RestoreCheckException) { Check(true, "Silent mismatch (date untouched) fails the restore"); }
        Check(Snapshot(retail) == before2, "...and everything is put back");
        Directory.Delete(Path.Combine(retail, "Interface/AddOns/Changed"), true);

        // Fix Character Order: put WoW's .old order back
        string acct = Path.Combine(retail, "WTF/Account/HEPH");
        File.WriteAllText(Path.Combine(acct, "character-list-order.txt"), "Version: 2\nBORKED\n");
        File.WriteAllText(Path.Combine(acct, "character-list-order.txt.old"), "Version: 2\nGOOD ORDER\n");
        Directory.CreateDirectory(Path.Combine(retail, "WTF/Account/OTHER"));
        File.WriteAllText(Path.Combine(retail, "WTF/Account/OTHER/character-list-order.txt"), "same");
        File.WriteAllText(Path.Combine(retail, "WTF/Account/OTHER/character-list-order.old"), "same");
        Directory.CreateDirectory(Path.Combine(retail, "WTF/Account/NOOLD"));
        var fixes = WowFixes.FindCharacterOrderFixes(retail);
        Check(fixes.Count == 2 && fixes.Any(f => f.Account == "HEPH" && !f.AlreadySame) && fixes.Any(f => f.Account == "OTHER" && f.AlreadySame), "Finds .old order files under both names, per account");
        WowFixes.ApplyCharacterOrderFix(fixes.First(f => f.Account == "HEPH"));
        Check(File.ReadAllText(Path.Combine(acct, "character-list-order.txt")).Contains("GOOD ORDER"), "Fix puts the .old order back");
        Check(File.ReadAllText(Path.Combine(acct, "character-list-order.txt.uivault-before-fix")).Contains("BORKED"), "Fix keeps a copy of the replaced order");
        Check(File.Exists(Path.Combine(acct, "character-list-order.txt.old")), "Fix leaves WoW's .old file in place");
        Check(WowFixes.FindCharacterOrderFixes(retail).All(f => f.AlreadySame), "After the fix there's nothing left to fix");
        Check(WowFixes.FindCharacterOrderFixes(Path.Combine(root, "nope")).Count == 0, "No WTF folder: nothing found, no crash");
        Directory.Delete(Path.Combine(retail, "WTF/Account/OTHER"), true);
        Directory.Delete(Path.Combine(retail, "WTF/Account/NOOLD"), true);
        foreach (var f in new[] { "character-list-order.txt.old", "character-list-order.txt.uivault-before-fix" }) File.Delete(Path.Combine(acct, f));

        // Start with Windows (current user's Run key)
        bool wasOn = WindowsStartup.IsEnabled();
        WindowsStartup.Set(true, @"C:\Old Place\UIVault.exe");
        Check(WindowsStartup.IsEnabled(), "Start with Windows can be turned on");
        WindowsStartup.RepairPath(@"C:\New Place\UIVault.exe");
        using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
            Check(((string)k.GetValue(WindowsStartup.ValueName)) == "\"C:\\New Place\\UIVault.exe\" --startup", "Startup entry follows the exe if it's moved");
        WindowsStartup.Set(false, "");
        Check(!WindowsStartup.IsEnabled(), "Start with Windows can be turned off");
        if (wasOn) WindowsStartup.Set(true, "UIVault.exe");

        // TSM note only for people who have TSM
        Check(WowFixes.HasTradeSkillMaster(retail), "TSM detected when TradeSkillMaster_AppHelper is installed");
        Check(!WowFixes.HasTradeSkillMaster(Path.Combine(wow, "_classic_era_")), "No TSM note when TSM isn't installed");

        // Retention
        var names2 = new List<string>();
        for (int i = 0; i < 6; i++) names2.Add(BackupEngine.MakeFileName(BackupEngine.Prefix, "retail", new DateTime(2026, 12, 1 + i, 10, 0, 0)));
        names2.Add(BackupEngine.MakeFileName(BackupEngine.Prefix, "classic_era", new DateTime(2026, 11, 1)));
        names2.Add(BackupEngine.MakeFileName(BackupEngine.PreRestorePrefix, "retail", new DateTime(2026, 11, 1)));
        names2.Add("random.zip");
        var del = BackupEngine.PickForPruning(names2, n => n, BackupEngine.Prefix, "retail", 4);
        Check(del.Count == 2 && del.All(d => d.Contains("2026-12-01") || d.Contains("2026-12-02")), "Pruning keeps newest 4 retail, ignores other versions/pre-restore/random: " + string.Join(", ", del));
        Check(BackupEngine.PickForPruning(names2, n => n, BackupEngine.Prefix, "retail", 0).Count == 0, "Keep=0 deletes nothing");

        // WoW process detection: real game exes only
        Check(BackupEngine.IsGameExeName("Wow") && BackupEngine.IsGameExeName("WowClassic") && BackupEngine.IsGameExeName("wowt"), "Game exe names are recognized");
        Check(!BackupEngine.IsGameExeName("WowUp-CF") && !BackupEngine.IsGameExeName("WoWthing Sync") && !BackupEngine.IsGameExeName("WowVoiceProxy") && !BackupEngine.IsGameExeName("UIVault"), "Addon managers and helpers are not treated as the game");
        Check(BackupEngine.RunningWowProcesses(wow).Count == 0, "No false positives when WoW isn't running");

        // JSON helpers
        var j = Json.Parse("{\"files\":[{\"id\":\"a\",\"size\":\"123\"}],\"value\":[{\"size\":4567890123}],\"user\":{\"emailAddress\":\"x@y.z\"}}");
        Check(j.Arr("files").First().Long("size") == 123 && j.Arr("value").First().Long("size") == 4567890123L && j.Obj("user").Str("emailAddress") == "x@y.z", "JSON helpers handle string + numeric sizes and nested objects");

        RunAttackTests(root);

        try { Directory.Delete(root, true); } catch { }
        Console.WriteLine(fails == 0 ? "\nALL PASSED" : "\n" + fails + " FAILED");
        return fails;
    }

    class SyncProgress : IProgress<ProgressInfo>
    {
        readonly Action<ProgressInfo> a;
        public SyncProgress(Action<ProgressInfo> a) { this.a = a; }
        public void Report(ProgressInfo p) { a(p); }
    }

    static string Snapshot(string dir)
    {
        var sb = new StringBuilder();
        foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Where(f => !f.Contains(".uivault-old-") && !f.Contains(".uvold")).OrderBy(f => f, StringComparer.Ordinal))
            sb.Append(f.Substring(dir.Length)).Append('=').Append(File.ReadAllText(f)).Append('\n');
        return sb.ToString();
    }
}
