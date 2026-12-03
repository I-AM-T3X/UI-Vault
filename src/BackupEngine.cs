using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace UIVault
{
    public class ProgressInfo
    {
        public string Text;
        public double Fraction;
        public ProgressInfo(string text, double fraction) { Text = text; Fraction = fraction; }
    }

    public class FlavorItem
    {
        public string Folder;   // subfolder of the WoW root, "" if the root itself holds Interface/WTF
        public string Display;
        public string Label;    // short name used in backup file names
        public override string ToString() { return Display; }
    }

    public class BackupName
    {
        public string Prefix;
        public string Label;
        public DateTime Stamp;
        public bool IsPreRestore { get { return Prefix == BackupEngine.PreRestorePrefix; } }

        static readonly Regex Rx = new Regex(@"^(UIVault(?:-PreRestore)?)_(.+)_(\d{4}-\d{2}-\d{2}_\d{2}-\d{2}-\d{2})\.zip$", RegexOptions.IgnoreCase);

        public static BackupName Parse(string fileName)
        {
            var m = Rx.Match(fileName ?? "");
            if (!m.Success) return null;
            DateTime dt;
            if (!DateTime.TryParseExact(m.Groups[3].Value, "yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
                return null;
            return new BackupName
            {
                Prefix = m.Groups[1].Value.Equals(BackupEngine.PreRestorePrefix, StringComparison.OrdinalIgnoreCase) ? BackupEngine.PreRestorePrefix : BackupEngine.Prefix,
                Label = m.Groups[2].Value,
                Stamp = dt
            };
        }
    }

    public class ZipContents
    {
        public bool HasInterface;
        public bool HasWtf;
        public string Label;     // from manifest, if present
        public int FileCount;
    }

    public static class BackupEngine
    {
        public const string Prefix = "UIVault";
        public const string PreRestorePrefix = "UIVault-PreRestore";
        public static readonly string[] Folders = { "Interface", "WTF" };
        const string ManifestName = "uivault.json";

        // ---------------- Finding WoW ----------------

        public static string GuessWowRoot()
        {
            try
            {
                foreach (var key in new[] { @"SOFTWARE\WOW6432Node\Blizzard Entertainment\World of Warcraft", @"SOFTWARE\Blizzard Entertainment\World of Warcraft" })
                {
                    using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(key))
                    {
                        var p = k == null ? null : k.GetValue("InstallPath") as string;
                        if (!string.IsNullOrEmpty(p))
                        {
                            var dir = new DirectoryInfo(p.TrimEnd('\\', '/'));
                            if (dir.Exists && dir.Name.StartsWith("_") && dir.Parent != null) return dir.Parent.FullName;
                            if (dir.Exists) return dir.FullName;
                        }
                    }
                }
            }
            catch { }

            var candidates = new List<string>();
            foreach (var pf in new[] { Environment.GetEnvironmentVariable("ProgramFiles(x86)"), Environment.GetEnvironmentVariable("ProgramFiles") })
                if (!string.IsNullOrEmpty(pf)) candidates.Add(Path.Combine(pf, "World of Warcraft"));
            foreach (var drive in new[] { "C", "D", "E", "F" })
            {
                candidates.Add(drive + @":\World of Warcraft");
                candidates.Add(drive + @":\Games\World of Warcraft");
                candidates.Add(drive + @":\Program Files (x86)\World of Warcraft");
            }
            return candidates.FirstOrDefault(Directory.Exists);
        }

        static readonly Dictionary<string, string> KnownFlavors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "_retail_", "Retail" },
            { "_classic_", "Classic (progression)" },
            { "_classic_era_", "Classic Era" },
            { "_anniversary_", "Classic Anniversary" },
            { "_ptr_", "PTR" },
            { "_xptr_", "Experimental PTR" },
            { "_beta_", "Beta" },
            { "_classic_ptr_", "Classic PTR" },
            { "_classic_beta_", "Classic Beta" },
            { "_classic_era_ptr_", "Classic Era PTR" },
        };

        static bool LooksLikeGameDir(string dir)
        {
            return Directory.Exists(Path.Combine(dir, "Interface")) || Directory.Exists(Path.Combine(dir, "WTF"));
        }

        public static string SafeLabel(string s)
        {
            var sb = new StringBuilder();
            foreach (char c in s.Trim('_', ' ', '.'))
                sb.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '-');
            var r = sb.ToString();
            return r.Length == 0 ? "wow" : r;
        }

        public static List<FlavorItem> FindFlavors(string root)
        {
            var list = new List<FlavorItem>();
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return list;

            if (LooksLikeGameDir(root))
            {
                var name = new DirectoryInfo(root).Name;
                string known;
                list.Add(new FlavorItem
                {
                    Folder = "",
                    Display = KnownFlavors.TryGetValue(name, out known) ? known + " (this folder)" : "This folder (" + name + ")",
                    Label = SafeLabel(name)
                });
            }

            try
            {
                foreach (var d in Directory.GetDirectories(root).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                {
                    var name = Path.GetFileName(d);
                    string known;
                    bool isKnown = KnownFlavors.TryGetValue(name, out known);
                    if (!isKnown && !(name.StartsWith("_") && name.EndsWith("_"))) continue;
                    if (!LooksLikeGameDir(d) && !isKnown) continue;
                    list.Add(new FlavorItem
                    {
                        Folder = name,
                        Display = (isKnown ? known : name) + "  (" + name + ")",
                        Label = SafeLabel(name)
                    });
                }
            }
            catch { }

            // Retail first, since that's what most people want.
            return list.OrderBy(f => f.Folder.Equals("_retail_", StringComparison.OrdinalIgnoreCase) ? 0 : 1).ToList();
        }

        // The actual game executables Blizzard ships (without ".exe").
        static readonly HashSet<string> GameExeNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Wow", "WowT", "WowB", "WowClassic", "WowClassicT", "WowClassicB",
            "Wow-64", "WowT-64", "WowB-64", "WowClassic-64"
        };

        // Things that live in the WoW folder but aren't the game itself.
        static readonly HashSet<string> NotTheGame = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "WowVoiceProxy", "BlizzardError", "Battle.net", "Agent", "Blizzard Battle.net"
        };

        /// <summary>True for the real game exe names only. Addon managers like WowUp or WoWthing don't count.</summary>
        public static bool IsGameExeName(string processName)
        {
            return !string.IsNullOrEmpty(processName) && GameExeNames.Contains(processName);
        }

        /// <summary>
        /// Finds a running WoW game client: either a known game exe name, or any program that's
        /// running from inside the chosen WoW folder (catches custom/private-server clients).
        /// </summary>
        public static List<string> RunningWowProcesses(string wowRoot)
        {
            var found = new List<string>();
            string root = null;
            try
            {
                if (!string.IsNullOrWhiteSpace(wowRoot) && Directory.Exists(wowRoot))
                    root = Path.GetFullPath(wowRoot).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            }
            catch { }

            int self = Process.GetCurrentProcess().Id;
            Process[] all;
            try { all = Process.GetProcesses(); } catch { return found; }

            foreach (var p in all)
            {
                try
                {
                    if (p.Id == self) continue;
                    string name = p.ProcessName;
                    if (NotTheGame.Contains(name)) continue;

                    if (IsGameExeName(name))
                    {
                        found.Add(name + ".exe");
                        continue;
                    }

                    if (root != null)
                    {
                        string exe = null;
                        try { exe = p.MainModule.FileName; } catch { } // some system processes deny access
                        if (exe != null && exe.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                            found.Add(Path.GetFileName(exe));
                    }
                }
                catch { }
                finally { p.Dispose(); }
            }
            return found.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        // ---------------- Backup ----------------

        public static string MakeFileName(string prefix, string label, DateTime when)
        {
            return prefix + "_" + label + "_" + when.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture) + ".zip";
        }

        /// <summary>Zips the chosen folders. Returns the zip path. Files that can't be read are skipped and listed in 'skipped'.</summary>
        public static string CreateBackup(string gameDir, string label, bool iface, bool wtf, string destDir, string prefix,
            IProgress<ProgressInfo> progress, CancellationToken ct, List<string> skipped)
        {
            var folders = new List<string>();
            if (iface) folders.Add("Interface");
            if (wtf) folders.Add("WTF");

            var files = new List<KeyValuePair<string, string>>(); // full path, entry name
            var emptyDirs = new List<string>();
            long totalBytes = 0;
            foreach (var f in folders)
            {
                var src = Path.Combine(gameDir, f);
                if (!Directory.Exists(src)) continue;
                foreach (var dir in Directory.EnumerateDirectories(src, "*", SearchOption.AllDirectories))
                    if (!Directory.EnumerateFileSystemEntries(dir).Any())
                        emptyDirs.Add(f + "/" + Rel(src, dir) + "/");
                foreach (var file in Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories))
                {
                    ct.ThrowIfCancellationRequested();
                    files.Add(new KeyValuePair<string, string>(file, f + "/" + Rel(src, file)));
                    try { totalBytes += new FileInfo(file).Length; } catch { }
                }
            }
            if (files.Count == 0) throw new Exception("There's nothing to back up: the selected folders are missing or empty.");

            Directory.CreateDirectory(destDir);
            var now = DateTime.Now;
            string final = Path.Combine(destDir, MakeFileName(prefix, label, now));
            string partial = final + ".partial";

            try
            {
                using (var fs = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
                {
                    var manifest = Json.Stringify(new Dictionary<string, object>
                    {
                        { "app", "UI Vault" },
                        { "version", 1 },
                        { "label", label },
                        { "folders", folders.ToArray() },
                        { "created", now.ToString("o", CultureInfo.InvariantCulture) },
                        { "machine", Environment.MachineName },
                        { "fileCount", files.Count }
                    });
                    using (var w = new StreamWriter(zip.CreateEntry(ManifestName).Open(), new UTF8Encoding(false)))
                        w.Write(manifest);

                    foreach (var d in emptyDirs) zip.CreateEntry(d);

                    long doneBytes = 0;
                    int i = 0;
                    var buf = new byte[81920];
                    foreach (var kv in files)
                    {
                        ct.ThrowIfCancellationRequested();
                        i++;
                        try
                        {
                            using (var src = new FileStream(kv.Key, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                            {
                                var entry = zip.CreateEntry(kv.Value, CompressionLevel.Optimal);
                                try { entry.LastWriteTime = File.GetLastWriteTime(kv.Key); } catch { }
                                using (var dst = entry.Open())
                                {
                                    int n;
                                    while ((n = src.Read(buf, 0, buf.Length)) > 0) { dst.Write(buf, 0, n); doneBytes += n; }
                                }
                            }
                        }
                        catch (IOException ex)
                        {
                            if (skipped != null) skipped.Add(kv.Value + " (" + ex.Message + ")");
                        }
                        catch (UnauthorizedAccessException ex)
                        {
                            if (skipped != null) skipped.Add(kv.Value + " (" + ex.Message + ")");
                        }
                        if (progress != null && (i % 25 == 0 || i == files.Count))
                            progress.Report(new ProgressInfo("Zipping " + i + " of " + files.Count + " files",
                                totalBytes > 0 ? (double)doneBytes / totalBytes : (double)i / files.Count));
                    }
                }
                if (File.Exists(final)) File.Delete(final);
                File.Move(partial, final);
                return final;
            }
            catch
            {
                try { File.Delete(partial); } catch { }
                throw;
            }
        }

        static string Rel(string root, string full)
        {
            return full.Substring(root.Length).TrimStart('\\', '/').Replace('\\', '/');
        }

        // ---------------- Restore ----------------

        static string TopFolder(ZipArchiveEntry e)
        {
            var name = e.FullName.Replace('\\', '/').TrimStart('/');
            int slash = name.IndexOf('/');
            if (slash <= 0) return null;
            var top = name.Substring(0, slash);
            return Folders.FirstOrDefault(f => f.Equals(top, StringComparison.OrdinalIgnoreCase));
        }

        public static ZipContents Inspect(string zipPath)
        {
            var c = new ZipContents();
            using (var zip = ZipFile.OpenRead(zipPath))
            {
                foreach (var e in zip.Entries)
                {
                    var top = TopFolder(e);
                    if (top == "Interface") { c.HasInterface = true; c.FileCount++; }
                    else if (top == "WTF") { c.HasWtf = true; c.FileCount++; }
                    else if (e.FullName == ManifestName)
                    {
                        using (var r = new StreamReader(e.Open())) c.Label = Json.Parse(r.ReadToEnd()).Str("label");
                    }
                }
            }
            return c;
        }

        /// <summary>
        /// Replaces the chosen folders with the zip's copy.
        ///
        /// Normally the current folder is renamed aside and the backup extracted fresh. If the folder
        /// can't be renamed (addon managers like WowUp/CurseForge/WoWthing watch it, or an Explorer window
        /// is open in it), we copy it aside instead and update the files in place, which watchers don't block.
        /// Either way, if anything fails the original is put back.
        /// </summary>
        public static int Restore(string zipPath, string gameDir, bool iface, bool wtf, IProgress<ProgressInfo> progress, CancellationToken ct)
        {
            return Restore(zipPath, gameDir, iface, wtf, progress, ct, false, null);
        }

        public static int Restore(string zipPath, string gameDir, bool iface, bool wtf, IProgress<ProgressInfo> progress, CancellationToken ct, bool forceInPlace)
        {
            return Restore(zipPath, gameDir, iface, wtf, progress, ct, forceInPlace, null);
        }

        /// <param name="forceInPlace">For tests: skip the rename and always use in-place mode.</param>
        /// <param name="updatedByOthers">Gets the files another program rewrote during the restore (e.g. the TSM desktop app).</param>
        /// <returns>How many files were checked against the backup after restoring (all matched).</returns>
        public static int Restore(string zipPath, string gameDir, bool iface, bool wtf, IProgress<ProgressInfo> progress, CancellationToken ct, bool forceInPlace,
            List<string> updatedByOthers)
        {
            var targets = new List<string>();
            if (iface) targets.Add("Interface");
            if (wtf) targets.Add("WTF");

            string gameFull = Path.GetFullPath(gameDir).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;

            using (var zip = ZipFile.OpenRead(zipPath))
            {
                var byFolder = targets.ToDictionary(t => t, t => zip.Entries.Where(e => TopFolder(e) == t).ToList());
                var toDo = targets.Where(t => byFolder[t].Count > 0).ToList();
                int total = toDo.Sum(t => byFolder[t].Count), done = 0;
                string stamp = DateTime.Now.ToString("yyyyMMddHHmmss");
                DateTime restoreTime = DateTime.Now;

                // Check every entry up front so a bad zip is rejected before anything is touched.
                foreach (var t in toDo)
                    foreach (var e in byFolder[t]) DestFor(e, t, gameDir, gameFull);

                int verified = 0;
                var swapped = new Dictionary<string, string>();  // live -> aside (renamed away)
                var inPlace = new Dictionary<string, string>();  // live -> aside (copy of the original)
                var created = new List<string>();                // live folders that didn't exist before

                try
                {
                    foreach (var t in toDo)
                    {
                        string live = Path.Combine(gameDir, t);
                        string aside = live + ".uivault-old-" + stamp;
                        bool useInPlace = false;

                        if (Directory.Exists(live))
                        {
                            bool moved = false;
                            if (!forceInPlace)
                            {
                                try { Directory.Move(live, aside); moved = true; }
                                catch (IOException) { }
                                catch (UnauthorizedAccessException) { }
                            }
                            if (moved) swapped[live] = aside;
                            else
                            {
                                // Something is watching the folder. Copy it aside so we can undo, then update in place.
                                if (progress != null) progress.Report(new ProgressInfo("Making a safety copy of your current " + t + " folder...", 0));
                                CopyTree(live, aside, ct);
                                inPlace[live] = aside;
                                useInPlace = true;
                            }
                        }
                        if (!Directory.Exists(live)) created.Add(live);
                        Directory.CreateDirectory(live);

                        var keepFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        var keepDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        foreach (var e in byFolder[t])
                        {
                            ct.ThrowIfCancellationRequested();
                            string rel;
                            string dest = DestFor(e, t, gameDir, gameFull, out rel);
                            if (rel.EndsWith("/"))
                            {
                                Directory.CreateDirectory(dest);
                                keepDirs.Add(Path.GetFullPath(dest).TrimEnd('\\', '/'));
                            }
                            else
                            {
                                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                                var entry = e;
                                // Stamp restored files with the time of the restore, not their old date. WoW syncs some WTF
                                // files with Blizzard's servers (character order, keybinds, macros) and keeps whichever copy
                                // looks newer, so an old date makes it throw the restored file away at the next login.
                                WriteWithRetry(dest, restoreTime, dst => { using (var src = entry.Open()) src.CopyTo(dst); });
                                keepFiles.Add(Path.GetFullPath(dest));
                            }
                            done++;
                            if (progress != null && (done % 25 == 0 || done == total))
                                progress.Report(new ProgressInfo("Restoring " + done + " of " + total + " files", (double)done / Math.Max(1, total)));
                        }

                        // In place: remove anything the backup doesn't have (e.g. addons installed since).
                        if (useInPlace) RemoveExtras(live, keepFiles, keepDirs, ct);
                    }

                    // Prove it: re-read every restored file and compare it byte for byte with the backup.
                    int checkedCount = 0;
                    foreach (var t in toDo)
                        foreach (var e in byFolder[t])
                        {
                            ct.ThrowIfCancellationRequested();
                            string rel;
                            string dest = DestFor(e, t, gameDir, gameFull, out rel);
                            if (rel.EndsWith("/")) continue;
                            if (!SameContent(e, dest))
                            {
                                // We stamped every restored file with restoreTime. A different date means another
                                // program (like the TSM desktop app) wrote to it after us: keep its newer version.
                                if (ChangedSince(dest, restoreTime))
                                {
                                    if (updatedByOthers != null) updatedByOthers.Add(rel.Replace('/', '\\'));
                                    continue;
                                }
                                throw new RestoreCheckException("After restoring, " + rel.Replace('/', '\\') +
                                    " didn't match the backup, so the restore was undone to be safe. The backup file itself may be damaged; try a different backup.");
                            }
                            checkedCount++;
                            if (progress != null && (checkedCount % 50 == 0))
                                progress.Report(new ProgressInfo("Checking restored files: " + checkedCount + " of " + total, (double)checkedCount / Math.Max(1, total)));
                        }
                    verified = checkedCount;
                }
                catch (Exception ex)
                {
                    var stuck = RollBack(swapped, inPlace, created);
                    if (stuck.Count > 0)
                        throw new IOException(Friendly(ex) + "\n\nUI Vault couldn't fully put your original folders back. Your untouched originals are here:\n  " +
                                              string.Join("\n  ", stuck), ex);
                    if (ex is OperationCanceledException || ex is InvalidDataException) throw;
                    if (ex is RestoreCheckException)
                        throw new RestoreCheckException(ex.Message + "\n\nNothing was changed: your folders are back the way they were.");
                    throw new IOException(Friendly(ex) + "\n\nNothing was changed: your folders are back the way they were.", ex);
                }

                foreach (var aside in swapped.Values.Concat(inPlace.Values))
                    try { Directory.Delete(aside, true); } catch { }
                return verified;
            }
        }

        static bool SameContent(ZipArchiveEntry e, string path)
        {
            if (!File.Exists(path)) return false;
            if (new FileInfo(path).Length != e.Length) return false;
            var a = new byte[65536];
            var b = new byte[65536];
            using (var zs = e.Open())
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                while (true)
                {
                    int na = ReadFull(zs, a);
                    int nb = ReadFull(fs, b);
                    if (na != nb) return false;
                    if (na == 0) return true;
                    for (int i = 0; i < na; i++) if (a[i] != b[i]) return false;
                }
            }
        }

        static int ReadFull(Stream s, byte[] buf)
        {
            int total = 0, n;
            while (total < buf.Length && (n = s.Read(buf, total, buf.Length - total)) > 0) total += n;
            return total;
        }

        public class RestoreCheckException : IOException
        {
            public RestoreCheckException(string message) : base(message) { }
        }

        static bool ChangedSince(string path, DateTime stamp)
        {
            try { return Math.Abs((File.GetLastWriteTime(path) - stamp).TotalSeconds) > 1; }
            catch { return false; }
        }

        static string Friendly(Exception ex)
        {
            if (ex is RestoreCheckException) return ex.Message;
            if (ex is IOException || ex is UnauthorizedAccessException)
                return "The restore couldn't finish because a file was locked: " + ex.Message +
                       "\n\nAn addon manager (WowUp, CurseForge, WoWthing) or an open Explorer window may be using it. Close those and try again.";
            return ex.Message;
        }

        /// <summary>Undo whatever was done. Returns the aside folders that couldn't be put back (so the user can recover them by hand).</summary>
        static List<string> RollBack(Dictionary<string, string> swapped, Dictionary<string, string> inPlace, List<string> created)
        {
            var stuck = new List<string>();

            foreach (var kv in swapped)
            {
                try
                {
                    if (Directory.Exists(kv.Key)) Directory.Delete(kv.Key, true);
                    Directory.Move(kv.Value, kv.Key);
                }
                catch { stuck.Add(kv.Value); }
            }

            foreach (var kv in inPlace)
            {
                try
                {
                    SyncFromFolder(kv.Value, kv.Key);
                    try { Directory.Delete(kv.Value, true); } catch { }
                }
                catch { stuck.Add(kv.Value); }
            }

            foreach (var live in created)
                if (!swapped.ContainsKey(live) && !inPlace.ContainsKey(live))
                    try { if (Directory.Exists(live)) Directory.Delete(live, true); } catch { }

            return stuck;
        }

        static string DestFor(ZipArchiveEntry e, string top, string gameDir, string gameFull)
        {
            string rel;
            return DestFor(e, top, gameDir, gameFull, out rel);
        }

        static string DestFor(ZipArchiveEntry e, string top, string gameDir, string gameFull, out string rel)
        {
            rel = e.FullName.Replace('\\', '/').TrimStart('/');
            rel = top + rel.Substring(top.Length); // normalize the top folder's casing
            string dest = Path.GetFullPath(Path.Combine(gameDir, rel.Replace('/', Path.DirectorySeparatorChar)));
            if (!dest.StartsWith(gameFull, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The backup contains an unsafe path: " + e.FullName);
            return dest;
        }

        /// <summary>Writes a file, retrying briefly if another program has it open for a moment.</summary>
        static void WriteWithRetry(string dest, DateTime lastWrite, Action<Stream> write)
        {
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    if (File.Exists(dest))
                    {
                        var attrs = File.GetAttributes(dest);
                        if ((attrs & FileAttributes.ReadOnly) != 0) File.SetAttributes(dest, attrs & ~FileAttributes.ReadOnly);
                    }
                    using (var fs = new FileStream(dest, FileMode.Create, FileAccess.Write, FileShare.Read))
                        write(fs);
                    try { File.SetLastWriteTime(dest, lastWrite); } catch { }
                    return;
                }
                catch (IOException) { if (attempt >= 6) throw; }
                catch (UnauthorizedAccessException) { if (attempt >= 6) throw; }
                Thread.Sleep(250 * attempt);
            }
        }

        static void DeleteWithRetry(string file)
        {
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    if (!File.Exists(file)) return;
                    File.SetAttributes(file, FileAttributes.Normal);
                    File.Delete(file);
                    return;
                }
                catch (IOException) { if (attempt >= 6) throw; }
                catch (UnauthorizedAccessException) { if (attempt >= 6) throw; }
                Thread.Sleep(250 * attempt);
            }
        }

        /// <summary>Deletes files under 'root' that aren't in keepFiles, then empty folders that aren't in keepDirs (best effort).</summary>
        static void RemoveExtras(string root, HashSet<string> keepFiles, HashSet<string> keepDirs, CancellationToken ct)
        {
            foreach (var f in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
            {
                ct.ThrowIfCancellationRequested();
                if (!keepFiles.Contains(Path.GetFullPath(f))) DeleteWithRetry(f);
            }
            foreach (var d in Directory.GetDirectories(root, "*", SearchOption.AllDirectories).OrderByDescending(x => x.Length))
            {
                var full = Path.GetFullPath(d).TrimEnd('\\', '/');
                if (keepDirs.Contains(full)) continue;
                try { if (!Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d); } catch { } // a watched empty folder can stay
            }
        }

        /// <summary>Copies a folder tree, reading files even if another program has them open.</summary>
        static void CopyTree(string src, string dst, CancellationToken ct)
        {
            Directory.CreateDirectory(dst);
            foreach (var d in Directory.GetDirectories(src, "*", SearchOption.AllDirectories))
                Directory.CreateDirectory(Path.Combine(dst, d.Substring(src.Length).TrimStart('\\', '/')));
            foreach (var f in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
            {
                ct.ThrowIfCancellationRequested();
                string to = Path.Combine(dst, f.Substring(src.Length).TrimStart('\\', '/'));
                using (var a = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var b = new FileStream(to, FileMode.Create, FileAccess.Write, FileShare.None))
                    a.CopyTo(b);
                try { File.SetLastWriteTime(to, File.GetLastWriteTime(f)); } catch { }
            }
        }

        /// <summary>Makes 'live' match 'source' exactly, without renaming 'live' itself.</summary>
        static void SyncFromFolder(string source, string live)
        {
            Directory.CreateDirectory(live);
            var keepFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var keepDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
            {
                string to = Path.Combine(live, d.Substring(source.Length).TrimStart('\\', '/'));
                Directory.CreateDirectory(to);
                keepDirs.Add(Path.GetFullPath(to).TrimEnd('\\', '/'));
            }
            foreach (var f in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            {
                string to = Path.Combine(live, f.Substring(source.Length).TrimStart('\\', '/'));
                var from = f;
                WriteWithRetry(to, File.GetLastWriteTime(f), dst => { using (var a = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) a.CopyTo(dst); });
                keepFiles.Add(Path.GetFullPath(to));
            }
            RemoveExtras(live, keepFiles, keepDirs, CancellationToken.None);
        }

        // ---------------- Retention ----------------

        /// <summary>Given file names, returns the ones to delete so that only the newest 'keep' of this prefix+label remain.</summary>
        public static List<T> PickForPruning<T>(IEnumerable<T> items, Func<T, string> nameOf, string prefix, string label, int keep)
        {
            if (keep <= 0) return new List<T>();
            return items
                .Select(i => new { Item = i, Name = BackupName.Parse(nameOf(i)) })
                .Where(x => x.Name != null && x.Name.Prefix == prefix && x.Name.Label.Equals(label, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(x => x.Name.Stamp)
                .Skip(keep)
                .Select(x => x.Item)
                .ToList();
        }

        public static List<string> PruneLocal(string dir, string prefix, string label, int keep)
        {
            var removed = new List<string>();
            if (!Directory.Exists(dir)) return removed;
            foreach (var f in PickForPruning(Directory.GetFiles(dir, "*.zip"), Path.GetFileName, prefix, label, keep))
            {
                try { File.Delete(f); removed.Add(Path.GetFileName(f)); } catch { }
            }
            return removed;
        }
    }
}
