using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using UIVault;

// Hostile and unusual situations: linked folders, booby-trapped zips, leftovers, low disk space, unreadable folders.
// Every test checks that nothing outside the WoW folder was touched and nothing was left half-done.
static partial class Tests
{
    static bool IsUnix { get { return Environment.OSVersion.Platform == PlatformID.Unix || Environment.OSVersion.Platform == PlatformID.MacOSX; } }

    static void MakeLink(string link, string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(link));
        var psi = IsUnix
            ? new ProcessStartInfo("ln", "-s \"" + target + "\" \"" + link + "\"")
            : new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + link + "\" \"" + target + "\"");
        psi.UseShellExecute = false;
        psi.CreateNoWindow = true;
        psi.RedirectStandardOutput = true;
        using (var p = Process.Start(psi)) { p.StandardOutput.ReadToEnd(); p.WaitForExit(); }
    }

    static void MakeZip(string path, params string[] nameThenContent)
    {
        if (File.Exists(path)) File.Delete(path);
        using (var z = ZipFile.Open(path, ZipArchiveMode.Create))
            for (int i = 0; i + 1 < nameThenContent.Length; i += 2)
                using (var w = new StreamWriter(z.CreateEntry(nameThenContent[i]).Open())) w.Write(nameThenContent[i + 1]);
    }

    /// <summary>Content of every file under dir, without following links (so a looping link can't hang the test).</summary>
    static string SafeSnapshot(string dir)
    {
        var sb = new StringBuilder();
        var scan = BackupEngine.Scan(dir, CancellationToken.None);
        foreach (var f in scan.Files.OrderBy(x => x, StringComparer.Ordinal))
            sb.Append(f.Substring(dir.Length)).Append('=').Append(File.ReadAllText(f)).Append('\n');
        foreach (var l in scan.Links.OrderBy(x => x, StringComparer.Ordinal))
            sb.Append("LINK ").Append(l.Substring(dir.Length)).Append('\n');
        foreach (var d in scan.Dirs.OrderBy(x => x, StringComparer.Ordinal))
            sb.Append("DIR ").Append(d.Substring(dir.Length)).Append('\n');
        return sb.ToString();
    }

    static string Asides(string dir)
    {
        return string.Join(",", Directory.GetDirectories(dir).Select(Path.GetFileName).Where(n => n.Contains(".uvold") || n.Contains(".uivault-old")).ToArray());
    }

    static Exception Try(Action a)
    {
        try { a(); return null; } catch (Exception ex) { return ex; }
    }

    static void RunAttackTests(string root)
    {
        Console.WriteLine();
        Console.WriteLine("--- Attack and edge-case tests ---");
        string area = Path.Combine(root, "attack");
        string game = Path.Combine(area, "game");          // the WoW version folder (has Interface and WTF)
        string dev = Path.Combine(area, "devrepo");        // an addon dev folder OUTSIDE WoW
        string bdir = Path.Combine(area, "backups");
        string normal = Path.Combine(game, "Interface/AddOns/Normal/n.lua");
        string devCode = Path.Combine(dev, "core.lua");

        Write(normal, "normal v1");
        Write(Path.Combine(game, "WTF/Config.wtf"), "cfg v1");
        Write(Path.Combine(dev, "MyAddon.toc"), "## Title: MyAddon");
        Write(devCode, "dev code v1");
        string myAddonLink = Path.Combine(game, "Interface/AddOns/MyAddon");
        string loopLink = Path.Combine(game, "Interface/AddOns/Loop");
        MakeLink(myAddonLink, dev);                                   // AddOns\MyAddon -> dev folder elsewhere
        MakeLink(loopLink, Path.Combine(game, "Interface"));          // a link pointing back up the tree
        Check(BackupEngine.IsLink(myAddonLink) && BackupEngine.IsLink(loopLink), "[setup] linked folders created");

        // 1. Backup leaves linked folders out and doesn't loop forever
        var skipped = new List<string>();
        var sw = Stopwatch.StartNew();
        string zip = BackupEngine.CreateBackup(game, "atk", true, true, bdir, BackupEngine.Prefix, null, CancellationToken.None, skipped);
        sw.Stop();
        Check(sw.Elapsed.TotalSeconds < 20, "A link pointing back up the folder tree doesn't make backup loop forever (" + sw.ElapsedMilliseconds + " ms)");
        using (var z = ZipFile.OpenRead(zip))
        {
            var names = z.Entries.Select(e => e.FullName).ToList();
            Check(!names.Any(n => n.Contains("AddOns/MyAddon/") || n.Contains("AddOns/Loop/")), "Backup does not copy what linked folders point to");
            Check(names.Contains("Interface/AddOns/Normal/n.lua") && names.Contains("WTF/Config.wtf"), "Backup still has the normal files");
        }
        Check(skipped.Any(x => x.Contains("MyAddon") && x.Contains("linked")), "Backup reports the linked folder it left out");

        // Work happens in the dev folder and the normal addon after the backup
        File.WriteAllText(devCode, "dev code v2 (newer work)");
        Write(Path.Combine(dev, "newfile.lua"), "brand new work");
        File.WriteAllText(normal, "normal v2");
        string devBefore = SafeSnapshot(dev);

        // 2. In-place restore (what happens when WowUp etc. is watching) never writes through or deletes inside a link
        BackupEngine.Restore(zip, game, true, true, null, CancellationToken.None, true, new List<string>());
        Check(SafeSnapshot(dev) == devBefore, "In-place restore leaves the dev folder behind a link completely untouched");
        Check(BackupEngine.IsLink(myAddonLink) && BackupEngine.IsLink(loopLink), "In-place restore keeps the linked folders");
        Check(File.ReadAllText(normal) == "normal v1", "In-place restore still restores normal files");

        // 3. Normal (swap) restore puts the links back and leaves the dev folder alone
        File.WriteAllText(normal, "normal v3");
        var others = new List<string>();
        BackupEngine.Restore(zip, game, true, true, null, CancellationToken.None, false, others);
        Check(SafeSnapshot(dev) == devBefore, "Normal restore leaves the dev folder behind a link completely untouched");
        Check(BackupEngine.IsLink(myAddonLink) && BackupEngine.IsLink(loopLink), "Normal restore puts the linked folders back");
        Check(File.ReadAllText(normal) == "normal v1", "Normal restore restores normal files");
        Check(Asides(game) == "", "No leftover temp folders after a normal restore");

        // 4. A booby-trapped backup can't write into a linked folder
        string evil = Path.Combine(area, "evil-link.zip");
        MakeZip(evil, "Interface/AddOns/MyAddon/core.lua", "PWNED", "Interface/AddOns/Normal/n.lua", "normal from evil zip");
        var others2 = new List<string>();
        BackupEngine.Restore(evil, game, true, false, null, CancellationToken.None, true, others2);
        Check(File.ReadAllText(devCode) == "dev code v2 (newer work)", "A backup can't overwrite files through a linked folder");
        Check(others2.Any(x => x.StartsWith("LINK-SKIPPED:")), "...and the skipped file is reported");
        BackupEngine.Restore(zip, game, true, true, null, CancellationToken.None); // back to normal

        // 5. Backup folder inside Interface/WTF is refused
        Check(BackupEngine.IsInsideGameData(Path.Combine(game, "WTF/Backups"), game), "A backup folder inside WTF is flagged");
        Check(BackupEngine.IsInsideGameData(Path.Combine(game, "Interface/AddOns/UIVault/Backups"), game), "A backup folder inside Interface is flagged");
        Check(!BackupEngine.IsInsideGameData(bdir, game), "A backup folder outside the game data is fine");
        string wowRoot = Path.Combine(area, "World of Warcraft");
        Directory.CreateDirectory(Path.Combine(wowRoot, "_retail_/WTF"));
        Directory.CreateDirectory(Path.Combine(wowRoot, "_classic_era_/Interface"));
        Check(BackupEngine.IsInsideGameData(Path.Combine(wowRoot, "_classic_era_/Interface/x"), wowRoot) &&
              !BackupEngine.IsInsideGameData(Path.Combine(wowRoot, "UI Vault Backups"), wowRoot), "Checked across every WoW version (Retail, Classic...)");

        // 6. A leftover temp folder from an earlier crash is never mixed into a restore
        Write(Path.Combine(game, "Interface.uvold/AddOns/Stale/stale.lua"), "stale junk");
        File.WriteAllText(normal, "normal v4");
        BackupEngine.Restore(zip, game, true, false, null, CancellationToken.None, true, null);
        Check(!Directory.Exists(Path.Combine(game, "Interface/AddOns/Stale")), "A leftover temp folder is never mixed into the restore");
        Check(File.Exists(Path.Combine(game, "Interface.uvold/AddOns/Stale/stale.lua")) && !Directory.Exists(Path.Combine(game, "Interface.uvold2")),
              "The leftover is left alone and the restore cleans up its own temp folder");
        Directory.Delete(Path.Combine(game, "Interface.uvold"), true);

        // 7. Read-only files in the old folder still get cleaned up
        File.SetAttributes(normal, FileAttributes.ReadOnly);
        File.SetAttributes(Path.Combine(game, "WTF/Config.wtf"), FileAttributes.ReadOnly);
        BackupEngine.Restore(zip, game, true, true, null, CancellationToken.None);
        Check(Asides(game) == "", "Read-only files don't leave a temp folder behind after a restore");

        // 8. Not enough disk space: refused up front, nothing touched
        string before = SafeSnapshot(game);
        BackupEngine.FreeSpaceProbe = p => 1024;
        var ex8 = Try(() => BackupEngine.Restore(zip, game, true, true, null, CancellationToken.None));
        BackupEngine.FreeSpaceProbe = null;
        Check(ex8 is BackupEngine.NotEnoughSpaceException && ex8.Message.Contains("free"), "Low disk space is caught before anything is changed");
        Check(SafeSnapshot(game) == before, "...and nothing was changed");

        // 9. A zip that lies about a file's size (expands more than it says)
        string liar = Path.Combine(area, "liar.zip");
        MakeZip(liar, "WTF/Config.wtf", new string('A', 200000));
        PatchUncompressedSize(liar, 10);
        before = SafeSnapshot(game);
        var ex9 = Try(() => BackupEngine.Restore(liar, game, false, true, null, CancellationToken.None));
        Check(ex9 is InvalidDataException || ex9 is IOException, "A zip that expands bigger than it claims is refused (" + (ex9 == null ? "no error!" : ex9.GetType().Name) + ")");
        Check(SafeSnapshot(game) == before, "...and nothing was changed");

        // 10. Path tricks that try to write outside the WoW folder
        foreach (var name in new[] { "WTF/../../escape1.txt", "WTF/../../../escape2.txt", "WTF\\..\\..\\escape3.txt", "Interface/../../escape4.txt",
                                     "WTF/sub/../../../escape5.txt", "WTF/./../../escape6.txt" })
        {
            string tz = Path.Combine(area, "trick.zip");
            MakeZip(tz, "WTF/ok.txt", "ok", name, "ESCAPED");
            before = SafeSnapshot(game);
            var exT = Try(() => BackupEngine.Restore(tz, game, true, true, null, CancellationToken.None));
            bool escaped = Directory.GetFiles(area, "escape*", SearchOption.TopDirectoryOnly).Any() ||
                           Directory.GetFiles(root, "escape*", SearchOption.TopDirectoryOnly).Any() ||
                           Directory.GetFiles(Path.GetDirectoryName(root), "escape*", SearchOption.TopDirectoryOnly).Any();
            Check(exT is InvalidDataException && !escaped && SafeSnapshot(game) == before, "Refused and nothing written: " + name);
        }

        // 11. Two copies of the same file with different contents
        string dupe = Path.Combine(area, "dupe.zip");
        MakeZip(dupe, "WTF/dupe.txt", "one", "WTF/dupe.txt", "two");
        before = SafeSnapshot(game);
        var ex11 = Try(() => BackupEngine.Restore(dupe, game, false, true, null, CancellationToken.None));
        Check(ex11 != null && SafeSnapshot(game) == before, "A zip with conflicting duplicate files is refused and nothing changes");

        // 12. Not a zip / cut-off zip
        string notZip = Path.Combine(area, "UIVault_fake_2026-01-01_00-00-00.zip");
        File.WriteAllText(notZip, "this is not a zip file");
        string cut = Path.Combine(area, "cut.zip");
        var bytes = File.ReadAllBytes(zip);
        File.WriteAllBytes(cut, bytes.Take(bytes.Length / 2).ToArray());
        before = SafeSnapshot(game);
        Check(Try(() => BackupEngine.Inspect(notZip)) != null && Try(() => BackupEngine.Restore(notZip, game, true, true, null, CancellationToken.None)) != null,
              "A file that isn't really a zip gives an error, not a crash");
        Check(Try(() => BackupEngine.Restore(cut, game, true, true, null, CancellationToken.None)) != null, "A cut-off zip gives an error, not a crash");
        Check(SafeSnapshot(game) == before, "...and nothing was changed");

        // 13. A zip with nothing to restore
        string empty = Path.Combine(area, "empty.zip");
        MakeZip(empty, "uivault.json", "{\"label\":\"x\"}");
        before = SafeSnapshot(game);
        int n13 = BackupEngine.Restore(empty, game, true, true, null, CancellationToken.None);
        Check(n13 == 0 && SafeSnapshot(game) == before, "A backup with nothing in it changes nothing");

        // 14. Interface itself is a link (moved to another drive): the link is kept and updated in place
        string game2 = Path.Combine(area, "game2");
        string otherDrive = Path.Combine(area, "otherdrive/InterfaceReal");
        Write(Path.Combine(otherDrive, "AddOns/X/x.lua"), "x v1");
        Write(Path.Combine(game2, "WTF/Config.wtf"), "cfg");
        MakeLink(Path.Combine(game2, "Interface"), otherDrive);
        string zip2 = BackupEngine.CreateBackup(game2, "moved", true, false, bdir, BackupEngine.Prefix, null, CancellationToken.None, null);
        File.WriteAllText(Path.Combine(otherDrive, "AddOns/X/x.lua"), "x v2");
        BackupEngine.Restore(zip2, game2, true, false, null, CancellationToken.None);
        Check(BackupEngine.IsLink(Path.Combine(game2, "Interface")) && File.ReadAllText(Path.Combine(otherDrive, "AddOns/X/x.lua")) == "x v1" && Asides(game2) == "",
              "If Interface itself is a link, it stays a link and its files are restored");

        // 15. Half-written backups from a crash are cleaned up
        string partial = Path.Combine(bdir, "UIVault_atk_2026-01-01_00-00-00.zip.partial");
        File.WriteAllText(partial, "half");
        BackupEngine.CreateBackup(game, "atk", false, true, bdir, BackupEngine.Prefix, null, CancellationToken.None, null);
        Check(!File.Exists(partial), "Half-written backups left by a crash are cleaned up");

        // 16. An unreadable folder doesn't stop the whole backup (only testable as a normal user)
        if (IsUnix && Environment.UserName != "root")
        {
            string locked = Path.Combine(game, "WTF/Locked");
            Write(Path.Combine(locked, "secret.lua"), "x");
            Process.Start("chmod", "000 \"" + locked + "\"").WaitForExit();
            var sk = new List<string>();
            var ex16 = Try(() => BackupEngine.CreateBackup(game, "atk", true, true, bdir, BackupEngine.Prefix, null, CancellationToken.None, sk));
            Process.Start("chmod", "755 \"" + locked + "\"").WaitForExit();
            Check(ex16 == null && sk.Any(x => x.Contains("Locked") && x.Contains("couldn't open")), "An unreadable folder is skipped and reported, the rest is backed up");
            Directory.Delete(locked, true);
        }
        else Console.WriteLine("SKIP Unreadable-folder test (needs a non-admin user)");

        // 17. Updater only downloads from GitHub over HTTPS
        Check(Updater.IsTrustedDownload("https://github.com/I-AM-T3X/UI-Vault/releases/download/v1/UIVault.zip"), "Updater accepts github.com downloads");
        Check(Updater.IsTrustedDownload("https://objects.githubusercontent.com/x/UIVault.zip"), "Updater accepts GitHub's download servers");
        Check(!Updater.IsTrustedDownload("http://github.com/x/UIVault.zip"), "Updater refuses plain http");
        Check(!Updater.IsTrustedDownload("https://github.com.evil.example/UIVault.zip") && !Updater.IsTrustedDownload("https://evilgithub.com/UIVault.zip") &&
              !Updater.IsTrustedDownload("https://example.com/UIVault.zip") && !Updater.IsTrustedDownload("file:///C:/Windows/evil.zip") &&
              !Updater.IsTrustedDownload(null) && !Updater.IsTrustedDownload("not a url"), "Updater refuses look-alike and non-GitHub addresses");

        // 18. Cleaning up never follows links
        string doomed = Path.Combine(area, "doomed");
        Write(Path.Combine(doomed, "mine.txt"), "mine");
        MakeLink(Path.Combine(doomed, "toDev"), dev);
        BackupEngine.ForceDelete(doomed);
        Check(!Directory.Exists(doomed) && SafeSnapshot(dev) == devBefore, "Deleting a temp folder removes links inside it, never what they point to");
    }

    /// <summary>Rewrites the declared uncompressed size of every entry (local + central headers) to make a lying zip.</summary>
    static void PatchUncompressedSize(string path, uint size)
    {
        var b = File.ReadAllBytes(path);
        for (int i = 0; i + 30 < b.Length; i++)
        {
            if (b[i] == 0x50 && b[i + 1] == 0x4b && b[i + 2] == 0x03 && b[i + 3] == 0x04) BitConverter.GetBytes(size).CopyTo(b, i + 22);
            if (b[i] == 0x50 && b[i + 1] == 0x4b && b[i + 2] == 0x01 && b[i + 3] == 0x02) BitConverter.GetBytes(size).CopyTo(b, i + 24);
        }
        File.WriteAllBytes(path, b);
    }
}
