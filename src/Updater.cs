using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace UIVault
{
    public class UpdateInfo
    {
        public Version Version;
        public string Tag;
        public string Title;
        public string Notes;
        public string PageUrl;
        public string ZipUrl;
        public string ShaUrl;
    }

    /// <summary>
    /// Checks GitHub for a newer release and installs it in place.
    /// Only talks to github.com (the public "latest release" API and the release's own download links).
    /// </summary>
    public static class Updater
    {
        public const string Repo = "I-AM-T3X/UI-Vault";
        public const string AssetName = "UIVault.zip";

        /// <summary>The GitHub API address. Tests point this at a local server.</summary>
        public static string ApiUrl = "https://api.github.com/repos/" + Repo + "/releases/latest";
        public static string ReleasesPage = "https://github.com/" + Repo + "/releases";

        public static Version CurrentVersion
        {
            get { return typeof(Updater).Assembly.GetName().Version; }
        }

        /// <summary>"v0.0.0.7" / "0.0.7" / "UI Vault v1.2" -> Version, or null.</summary>
        public static Version ParseTag(string tag)
        {
            if (string.IsNullOrWhiteSpace(tag)) return null;
            var t = tag.Trim();
            int i = 0;
            while (i < t.Length && !char.IsDigit(t[i])) i++;
            int j = i;
            while (j < t.Length && (char.IsDigit(t[j]) || t[j] == '.')) j++;
            var core = t.Substring(i, j - i).Trim('.');
            if (core.Length == 0) return null;
            var parts = core.Split('.').Take(4).ToList();
            while (parts.Count < 2) parts.Add("0");
            Version v;
            return Version.TryParse(string.Join(".", parts), out v) ? Normalize(v) : null;
        }

        static Version Normalize(Version v)
        {
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));
        }

        public static bool IsNewer(Version candidate, Version current)
        {
            return candidate != null && Normalize(candidate).CompareTo(Normalize(current)) > 0;
        }

        static WebClient NewClient()
        {
            var wc = new WebClient();
            wc.Headers[HttpRequestHeader.UserAgent] = "UIVault/" + CurrentVersion; // GitHub requires a User-Agent
            wc.Encoding = Encoding.UTF8;
            return wc;
        }

        /// <summary>Returns the latest release if it's newer than this copy, otherwise null.</summary>
        public static async Task<UpdateInfo> CheckAsync()
        {
            string json;
            using (var wc = NewClient())
            {
                wc.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
                try { json = await wc.DownloadStringTaskAsync(ApiUrl); }
                catch (WebException ex)
                {
                    var r = ex.Response as HttpWebResponse;
                    if (r != null && r.StatusCode == HttpStatusCode.NotFound) return null; // no releases yet
                    throw new Exception("Couldn't reach GitHub to check for updates. (" + ex.Message + ")");
                }
            }

            var j = Json.Parse(json);
            var info = new UpdateInfo
            {
                Tag = j.Str("tag_name"),
                Title = j.Str("name"),
                Notes = j.Str("body") ?? "",
                PageUrl = j.Str("html_url") ?? ReleasesPage
            };
            info.Version = ParseTag(info.Tag);
            foreach (var a in j.Arr("assets"))
            {
                var name = a.Str("name") ?? "";
                var url = a.Str("browser_download_url");
                if (!IsTrustedDownload(url)) continue; // only ever download from GitHub over HTTPS
                if (name.Equals(AssetName, StringComparison.OrdinalIgnoreCase)) info.ZipUrl = url;
                else if (name.Equals(AssetName + ".sha256", StringComparison.OrdinalIgnoreCase)) info.ShaUrl = url;
            }

            if (!IsNewer(info.Version, CurrentVersion)) return null;
            return info;
        }

        /// <summary>True only for https links on github.com or GitHub's download servers.</summary>
        public static bool IsTrustedDownload(string url)
        {
            Uri u;
            if (string.IsNullOrEmpty(url) || !Uri.TryCreate(url, UriKind.Absolute, out u)) return false;
            if (u.Scheme != Uri.UriSchemeHttps) return TestMode && u.Host == "127.0.0.1";
            string h = u.Host.ToLowerInvariant();
            return h == "github.com" || h.EndsWith(".github.com") || h.EndsWith(".githubusercontent.com");
        }

        /// <summary>Tests only: allows a local http server to stand in for GitHub.</summary>
        public static bool TestMode;

        /// <summary>Reads "abc123...  UIVault.zip" (or just the hash) and returns the lowercase hex hash.</summary>
        public static string ParseShaFile(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            var first = text.Trim().Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            if (first == null || first.Length != 64 || !first.All(Uri.IsHexDigit)) return null;
            return first.ToLowerInvariant();
        }

        static string Sha256Of(string path)
        {
            using (var sha = SHA256.Create())
            using (var fs = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "").ToLowerInvariant();
        }

        public static bool IsSigned(string exePath)
        {
            try { return X509Certificate.CreateFromSignedFile(exePath) != null; }
            catch { return false; }
        }

        public static bool CanWriteTo(string dir)
        {
            try
            {
                var probe = Path.Combine(dir, ".uivault-update-test");
                File.WriteAllText(probe, "");
                File.Delete(probe);
                return true;
            }
            catch { return false; }
        }

        /// <summary>
        /// Downloads, verifies and installs the update into appDir, replacing exePath.
        /// Returns the path of the new exe to start. Throws (with everything left as it was) on failure.
        /// </summary>
        public static async Task<string> InstallAsync(UpdateInfo info, string appDir, string exePath,
            IProgress<ProgressInfo> progress, CancellationToken ct, List<string> log)
        {
            if (!string.IsNullOrEmpty(info.ZipUrl) && !IsTrustedDownload(info.ZipUrl))
                throw new Exception("The update's download link isn't a GitHub address, so it was refused.");
            if (string.IsNullOrEmpty(info.ZipUrl))
                throw new Exception("The newest release doesn't have a " + AssetName + " to download yet. It may still be building; try again in a few minutes.");
            if (!CanWriteTo(appDir))
                throw new Exception("UI Vault can't write to its own folder (" + appDir + "), so it can't update itself. " +
                                    "Move the UI Vault folder somewhere like your Desktop or Documents, or download the update by hand.");

            string work = Path.Combine(Path.GetTempPath(), "UIVault-update-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(work);
            try
            {
                // 1. Download
                string zipPath = Path.Combine(work, AssetName);
                using (var wc = NewClient())
                using (ct.Register(wc.CancelAsync))
                {
                    wc.DownloadProgressChanged += (s, e) =>
                    {
                        if (progress != null && e.TotalBytesToReceive > 0)
                            progress.Report(new ProgressInfo("Downloading update... " + (e.BytesReceived / 1024) + " KB of " + (e.TotalBytesToReceive / 1024) + " KB",
                                (double)e.BytesReceived / e.TotalBytesToReceive));
                    };
                    try { await wc.DownloadFileTaskAsync(new Uri(info.ZipUrl), zipPath); }
                    catch (WebException)
                    {
                        if (ct.IsCancellationRequested) throw new OperationCanceledException();
                        throw;
                    }
                }
                ct.ThrowIfCancellationRequested();

                // 2. Verify the checksum, if the release has one
                if (!string.IsNullOrEmpty(info.ShaUrl))
                {
                    string expected;
                    using (var wc = NewClient()) expected = ParseShaFile(await wc.DownloadStringTaskAsync(info.ShaUrl));
                    if (expected == null) throw new Exception("The update's checksum file couldn't be read, so the update was cancelled to be safe.");
                    string actual = Sha256Of(zipPath);
                    if (actual != expected)
                        throw new Exception("The downloaded update didn't match its checksum (it may have been damaged in transit), so nothing was changed. Try again later.");
                    if (log != null) log.Add("Checksum OK.");
                }
                else if (log != null) log.Add("This release has no checksum file; skipping verification.");

                // 3. Unpack to a staging folder
                if (progress != null) progress.Report(new ProgressInfo("Unpacking update...", 1));
                string staging = Path.Combine(work, "files");
                ZipFile.ExtractToDirectory(zipPath, staging);
                string newExe = Path.Combine(staging, "UIVault.exe");
                if (!File.Exists(newExe)) throw new Exception("The update package is missing UIVault.exe, so nothing was changed.");

                // 4. Install
                return Apply(staging, appDir, exePath, log);
            }
            finally
            {
                try { Directory.Delete(work, true); } catch { }
            }
        }

        /// <summary>Copies the staged files into appDir. The running exe is renamed to .old (Windows allows that) and replaced.</summary>
        public static string Apply(string staging, string appDir, string exePath, List<string> log)
        {
            string oldExe = exePath + ".old";
            bool wasSigned = IsSigned(exePath);
            try { if (File.Exists(oldExe)) File.Delete(oldExe); } catch { }

            var stagedFiles = Directory.GetFiles(staging, "*", SearchOption.AllDirectories);
            string stagedExe = Path.Combine(staging, "UIVault.exe");

            // Swap the exe first: if this fails, nothing else has been touched.
            File.Move(exePath, oldExe);
            try { File.Copy(stagedExe, exePath, true); }
            catch
            {
                try { File.Move(oldExe, exePath); } catch { }
                throw;
            }

            // Then everything else (signing scripts, README, LICENSE...). Never touches existing backups.
            foreach (var f in stagedFiles)
            {
                string rel = f.Substring(staging.Length).TrimStart('\\', '/');
                if (rel.Equals("UIVault.exe", StringComparison.OrdinalIgnoreCase)) continue;
                string target = Path.Combine(appDir, rel);
                if (rel.StartsWith("Backups", StringComparison.OrdinalIgnoreCase) && File.Exists(target)) continue;
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    File.Copy(f, target, true);
                }
                catch (Exception ex)
                {
                    if (log != null) log.Add("Couldn't update " + rel + " (" + ex.Message + ")");
                }
            }

            if (wasSigned) ResignIfPossible(appDir, exePath, log);
            return exePath;
        }

        /// <summary>The old copy was self-signed, so sign the new one with the same certificate (no prompts the second time).</summary>
        static void ResignIfPossible(string appDir, string exePath, List<string> log)
        {
            string script = Path.Combine(appDir, "Sign-UIVault.ps1");
            if (!File.Exists(script)) script = Path.Combine(appDir, "scripts", "Sign-UIVault.ps1");
            if (!File.Exists(script) || Environment.OSVersion.Platform != PlatformID.Win32NT)
            {
                if (log != null) log.Add("Your old copy was signed. Run Sign-UIVault.cmd to sign the new one.");
                return;
            }
            try
            {
                var psi = new ProcessStartInfo("powershell.exe",
                    "-NoProfile -ExecutionPolicy Bypass -File \"" + script + "\" -Path \"" + exePath + "\" -NoPause")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using (var p = Process.Start(psi))
                {
                    if (!p.WaitForExit(90000)) { try { p.Kill(); } catch { } }
                    bool ok = p.HasExited && p.ExitCode == 0 && IsSigned(exePath);
                    if (log != null) log.Add(ok ? "Signed the new version with your certificate." : "Couldn't re-sign the new version. Run Sign-UIVault.cmd to sign it.");
                }
            }
            catch
            {
                if (log != null) log.Add("Couldn't re-sign the new version. Run Sign-UIVault.cmd to sign it.");
            }
        }

        /// <summary>Removes the previous exe left behind by an update. Call on startup.</summary>
        public static void CleanupOld(string exePath)
        {
            string oldExe = exePath + ".old";
            for (int i = 0; i < 10 && File.Exists(oldExe); i++)
            {
                try { File.Delete(oldExe); }
                catch { Thread.Sleep(300); } // the old process may still be closing
            }
        }

        public static void Restart(string exePath)
        {
            Process.Start(new ProcessStartInfo(exePath, "--updated") { UseShellExecute = true });
        }

        /// <summary>Plain-text summary of release notes for a message box.</summary>
        public static string ShortNotes(string markdown, int max)
        {
            if (string.IsNullOrWhiteSpace(markdown)) return "";
            var lines = markdown.Replace("\r", "").Split('\n')
                .Select(l => l.Trim())
                .Where(l => l.Length > 0 && !l.StartsWith("## "))
                .Select(l => l.TrimStart('#', ' ').Replace("**", "").Replace("`", ""))
                .Select(l => l.StartsWith("- ") || l.StartsWith("* ") ? "  • " + l.Substring(2) : l);
            var text = string.Join("\n", lines);
            return text.Length > max ? text.Substring(0, max).TrimEnd() + "..." : text;
        }
    }
}
