using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace UIVault
{
    public class MainForm : Form
    {
        readonly AppSettings settings = AppSettings.Load();

        // WoW
        TextBox txtRoot; ComboBox cboFlavor; Label lblFound;
        // backup tab
        CheckBox chkInterface, chkWtf, chkAutoBackup; TextBox txtLocal; NumericUpDown numKeep; Button btnBackup;
        // restore tab
        Label lblRestoreDir; ListView lvBackups; CheckBox chkRInterface, chkRWtf, chkSafety;
        Button btnRestore, btnDelete, btnRefresh, btnFixOrder;
        // options tab
        CheckBox chkMinTray, chkCloseTray, chkUpdates, chkStartWindows, chkStartMin;
        Label lblFixStatus; TabPage tFixes;
        bool startupDone, startHiddenPending, loadingState;
        Button btnCheckUpdates; Label lblUpdate;
        ToolStripMenuItem trayUpdate;
        UpdateInfo pendingUpdate;
        bool restartingForUpdate, checkingUpdates;
        // bottom
        ProgressBar progress; Label lblStatus; Button btnCancel; TextBox txtLog;
        TabControl tabs;
        // tray
        NotifyIcon tray; ToolStripMenuItem trayBackup;

        CancellationTokenSource opCts;
        bool busy, reallyExit;

        class Entry { public string Name, LocalPath; public long Size; public DateTime Date; }

        public MainForm()
        {
            BuildUi();
            BuildTray();
            LoadState();
        }

        public static string AppVersion
        {
            get { return typeof(MainForm).Assembly.GetName().Version.ToString(); }
        }

        static Icon appIcon;
        public static Icon AppIcon
        {
            get
            {
                if (appIcon == null)
                {
                    try
                    {
                        using (var s = typeof(MainForm).Assembly.GetManifestResourceStream("UIVault.ico"))
                            if (s != null) appIcon = new Icon(s);
                    }
                    catch { }
                }
                return appIcon;
            }
        }

        // =============================================================== UI construction

        void BuildUi()
        {
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 9F);
            Text = "UI Vault " + AppVersion + " - WoW Interface & WTF Backup";
            ClientSize = new Size(780, 590);
            MinimumSize = new Size(796, 520);
            StartPosition = FormStartPosition.CenterScreen;
            Icon = AppIcon;

            // --- WoW folder
            var gWow = new GroupBox { Text = "World of Warcraft", Location = new Point(12, 8), Size = new Size(756, 92), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            gWow.Controls.Add(new Label { Text = "Game folder:", Location = new Point(12, 27), AutoSize = true });
            txtRoot = new TextBox { Location = new Point(100, 24), Size = new Size(540, 23), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            txtRoot.Leave += (a, b) => RefreshFlavors();
            txtRoot.KeyDown += (a, e) => { if (e.KeyCode == Keys.Enter) { RefreshFlavors(); e.SuppressKeyPress = true; } };
            var btnBrowse = new Button { Text = "Browse...", Location = new Point(648, 22), Size = new Size(96, 27), Anchor = AnchorStyles.Top | AnchorStyles.Right };
            btnBrowse.Click += (a, b) => BrowseRoot();
            gWow.Controls.Add(new Label { Text = "Version:", Location = new Point(12, 59), AutoSize = true });
            cboFlavor = new ComboBox { Location = new Point(100, 56), Size = new Size(250, 23), DropDownStyle = ComboBoxStyle.DropDownList };
            cboFlavor.SelectedIndexChanged += (a, b) => { UpdateFound(); settings.Flavor = CurrentFlavor == null ? null : CurrentFlavor.Folder; settings.Save(); if (lblFixStatus != null && tabs.SelectedTab == tFixes) UpdateFixStatus(); };
            lblFound = new Label { Location = new Point(362, 59), Size = new Size(380, 20), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            gWow.Controls.AddRange(new Control[] { txtRoot, btnBrowse, cboFlavor, lblFound });

            // --- Tabs
            tabs = new TabControl { Location = new Point(12, 108), Size = new Size(756, 262), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            var tBackup = new TabPage("Back up") { UseVisualStyleBackColor = true };
            var tRestore = new TabPage("Restore") { UseVisualStyleBackColor = true };
            tFixes = new TabPage("Fixes") { UseVisualStyleBackColor = true };
            var tOptions = new TabPage("Options") { UseVisualStyleBackColor = true };
            tabs.TabPages.Add(tBackup);
            tabs.TabPages.Add(tRestore);
            tabs.TabPages.Add(tFixes);
            tabs.TabPages.Add(tOptions);
            tabs.SelectedIndexChanged += (a, b) =>
            {
                if (tabs.SelectedTab == tRestore) RefreshList();
                else if (tabs.SelectedTab == tFixes) UpdateFixStatus();
            };

            // Backup tab
            tBackup.Controls.Add(new Label { Text = "What to back up", Font = new Font(Font, FontStyle.Bold), Location = new Point(14, 14), AutoSize = true });
            chkInterface = new CheckBox { Text = "Interface  (your addons)", Location = new Point(20, 38), AutoSize = true };
            chkWtf = new CheckBox { Text = "WTF  (addon settings, keybinds, macros, game settings)", Location = new Point(20, 62), AutoSize = true };

            tBackup.Controls.Add(new Label { Text = "Where to save it", Font = new Font(Font, FontStyle.Bold), Location = new Point(14, 96), AutoSize = true });
            tBackup.Controls.Add(new Label { Text = "Folder:", Location = new Point(20, 124), AutoSize = true });
            txtLocal = new TextBox { Location = new Point(76, 120), Size = new Size(544, 23) };
            var btnLocal = new Button { Text = "Browse...", Location = new Point(628, 118), Size = new Size(96, 27) };
            btnLocal.Click += (a, b) => BrowseLocal();

            tBackup.Controls.Add(new Label { Text = "Keep the newest", Location = new Point(20, 176), AutoSize = true });
            numKeep = new NumericUpDown { Location = new Point(122, 173), Size = new Size(56, 23), Minimum = 0, Maximum = 999 };
            tBackup.Controls.Add(new Label { Text = "backups (0 = keep everything)", Location = new Point(184, 176), AutoSize = true });

            btnBackup = new Button { Text = "Back Up Now", Font = new Font(Font, FontStyle.Bold), Location = new Point(574, 162), Size = new Size(150, 40) };
            btnBackup.Click += async (a, b) => await RunOp(DoBackup);
            var btnOpen = new Button { Text = "Open folder", Location = new Point(468, 168), Size = new Size(98, 30) };
            btnOpen.Click += (a, b) => OpenBackupFolder();
            tBackup.Controls.AddRange(new Control[] { chkInterface, chkWtf, txtLocal, btnLocal, numKeep, btnBackup, btnOpen });

            // Restore tab
            lblRestoreDir = new Label { Location = new Point(14, 15), Size = new Size(620, 20), AutoEllipsis = true };
            btnRefresh = new Button { Text = "Refresh", Location = new Point(644, 10), Size = new Size(88, 27) };
            btnRefresh.Click += (a, b) => RefreshList();

            lvBackups = new ListView
            {
                Location = new Point(14, 44), Size = new Size(718, 130), View = View.Details, FullRowSelect = true, MultiSelect = false,
                HideSelection = false
            };
            lvBackups.Columns.Add("Date", 150);
            lvBackups.Columns.Add("Version", 130);
            lvBackups.Columns.Add("Size", 80, HorizontalAlignment.Right);
            lvBackups.Columns.Add("File", 340);
            lvBackups.DoubleClick += async (a, b) => await RunOp(DoRestore);

            chkRInterface = new CheckBox { Text = "Restore Interface", Location = new Point(20, 184), AutoSize = true, Checked = true };
            chkRWtf = new CheckBox { Text = "Restore WTF", Location = new Point(170, 184), AutoSize = true, Checked = true };
            chkSafety = new CheckBox { Text = "Save my current folders first (so you can undo)", Location = new Point(20, 208), AutoSize = true };

            btnDelete = new Button { Text = "Delete", Location = new Point(468, 196), Size = new Size(98, 30) };
            btnDelete.Click += async (a, b) => await RunOp(DoDelete);
            btnRestore = new Button { Text = "Restore Selected", Font = new Font(Font, FontStyle.Bold), Location = new Point(574, 190), Size = new Size(158, 40) };
            btnRestore.Click += async (a, b) => await RunOp(DoRestore);
            tRestore.Controls.AddRange(new Control[] { lblRestoreDir, btnRefresh, lvBackups, chkRInterface, chkRWtf, chkSafety, btnDelete, btnRestore });

            // Fixes tab
            tFixes.Controls.Add(new Label { Text = "Character select order got scrambled?", Font = new Font(Font, FontStyle.Bold), Location = new Point(14, 14), AutoSize = true });
            tFixes.Controls.Add(new Label
            {
                Text = "WoW sometimes resets the order of your characters on the character select screen. That's a WoW bug, not something " +
                       "you did. WoW keeps a copy of your order from just before the reset, and this puts it back.",
                Location = new Point(20, 38), Size = new Size(710, 36)
            });
            tFixes.Controls.Add(new Label
            {
                Text = "1.  Close WoW completely.\n2.  Click Fix Character Order below.\n3.  Start WoW. Your old order is back.",
                Location = new Point(20, 80), Size = new Size(500, 52)
            });
            tFixes.Controls.Add(new Label
            {
                Text = "To stop it happening again: when you're done playing, go back to character select, click Back to reach the login screen, and close WoW from there.",
                Location = new Point(20, 136), Size = new Size(710, 36), ForeColor = SystemColors.GrayText
            });
            btnFixOrder = new Button { Text = "Fix Character Order", Font = new Font(Font, FontStyle.Bold), Location = new Point(20, 180), Size = new Size(180, 34) };
            btnFixOrder.Click += async (a, b) => { await RunOp(DoFixCharacterOrder); UpdateFixStatus(); };
            lblFixStatus = new Label { Location = new Point(212, 189), Size = new Size(520, 20), AutoEllipsis = true };
            tFixes.Controls.AddRange(new Control[] { btnFixOrder, lblFixStatus });

            // Options tab
            tOptions.Controls.Add(new Label { Text = "When UI Vault starts", Font = new Font(Font, FontStyle.Bold), Location = new Point(14, 10), AutoSize = true });
            chkStartWindows = new CheckBox { Text = "Start UI Vault when Windows starts", Location = new Point(20, 32), AutoSize = true };
            chkStartMin = new CheckBox { Text = "Start minimized to the system tray", Location = new Point(20, 54), AutoSize = true };
            chkAutoBackup = new CheckBox { Text = "Back up automatically (skipped if WoW is already running)", Location = new Point(20, 76), AutoSize = true };
            chkUpdates = new CheckBox { Text = "Check GitHub for a new version of UI Vault", Location = new Point(20, 98), AutoSize = true };
            chkStartWindows.CheckedChanged += (a, b) => SetStartWithWindows(chkStartWindows.Checked);
            chkStartMin.CheckedChanged += (a, b) => { settings.StartMinimized = chkStartMin.Checked; settings.Save(); };
            chkAutoBackup.CheckedChanged += (a, b) => { settings.AutoBackupOnStart = chkAutoBackup.Checked; settings.Save(); };
            chkUpdates.CheckedChanged += (a, b) => { settings.CheckForUpdates = chkUpdates.Checked; settings.Save(); };
            var tips = new ToolTip();
            tips.SetToolTip(chkAutoBackup, "Backs up what's ticked on the Back up tab every time UI Vault opens. With \"Start UI Vault when Windows starts\", that's a fresh backup every time you log in to Windows.");

            tOptions.Controls.Add(new Label { Text = "System tray", Font = new Font(Font, FontStyle.Bold), Location = new Point(14, 126), AutoSize = true });
            chkMinTray = new CheckBox { Text = "Minimize to the system tray instead of the taskbar", Location = new Point(20, 148), AutoSize = true };
            chkCloseTray = new CheckBox { Text = "Clicking X keeps UI Vault running in the tray (quit from the tray icon's menu)", Location = new Point(20, 170), AutoSize = true };
            chkMinTray.CheckedChanged += (a, b) => { settings.MinimizeToTray = chkMinTray.Checked; settings.Save(); };
            chkCloseTray.CheckedChanged += (a, b) => { settings.CloseToTray = chkCloseTray.Checked; settings.Save(); };

            btnCheckUpdates = new Button { Text = "Check for Updates Now", Location = new Point(20, 198), Size = new Size(170, 28) };
            btnCheckUpdates.Click += (a, b) => CheckUpdates(false);
            lblUpdate = new Label { Text = "You have version " + AppVersion + ".", Location = new Point(200, 204), Size = new Size(520, 20), AutoEllipsis = true };
            tOptions.Controls.AddRange(new Control[] { chkStartWindows, chkStartMin, chkAutoBackup, chkUpdates, chkMinTray, chkCloseTray, btnCheckUpdates, lblUpdate });

            // --- Bottom
            progress = new ProgressBar { Location = new Point(12, 380), Size = new Size(650, 22), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Maximum = 1000 };
            btnCancel = new Button { Text = "Cancel", Location = new Point(670, 377), Size = new Size(98, 27), Enabled = false, Anchor = AnchorStyles.Top | AnchorStyles.Right };
            btnCancel.Click += (a, b) => { if (opCts != null) opCts.Cancel(); };
            lblStatus = new Label { Location = new Point(12, 406), Size = new Size(756, 20), Text = "Ready.", Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            txtLog = new TextBox
            {
                Location = new Point(12, 430), Size = new Size(756, 148), Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right, BackColor = SystemColors.Window,
                Font = new Font("Consolas", 8.5F)
            };

            Controls.AddRange(new Control[] { gWow, tabs, progress, btnCancel, lblStatus, txtLog });
            ResumeLayout(false);

            Resize += (a, b) =>
            {
                if (WindowState == FormWindowState.Minimized && settings.MinimizeToTray) HideToTray();
            };

            FormClosing += (a, e) =>
            {
                if (!reallyExit && settings.CloseToTray && e.CloseReason == CloseReason.UserClosing)
                {
                    e.Cancel = true;
                    HideToTray();
                    return;
                }
                if (busy && !restartingForUpdate && MessageBox.Show(this, "A backup or restore is still running. Quit anyway?", "UI Vault", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                {
                    e.Cancel = true;
                    reallyExit = false;
                    return;
                }
                SaveState();
                tray.Visible = false;
                tray.Dispose();
            };
        }

        // =============================================================== tray

        void BuildTray()
        {
            var menu = new ContextMenuStrip();
            var open = new ToolStripMenuItem("Open UI Vault") { Font = new Font(menu.Font, FontStyle.Bold) };
            open.Click += (a, b) => ShowFromTray();
            trayBackup = new ToolStripMenuItem("Back Up Now");
            trayBackup.Click += async (a, b) => await RunOp(DoBackup);
            trayUpdate = new ToolStripMenuItem("Check for Updates");
            trayUpdate.Click += (a, b) => { ShowFromTray(); CheckUpdates(false); };
            var folder = new ToolStripMenuItem("Open Backup Folder");
            folder.Click += (a, b) => OpenBackupFolder();
            var exit = new ToolStripMenuItem("Exit");
            exit.Click += (a, b) => { reallyExit = true; Close(); };
            menu.Items.AddRange(new ToolStripItem[] { open, trayBackup, folder, trayUpdate, new ToolStripSeparator(), exit });

            tray = new NotifyIcon
            {
                Icon = AppIcon ?? SystemIcons.Application,
                Text = "UI Vault " + AppVersion,
                ContextMenuStrip = menu,
                Visible = true
            };
            tray.MouseClick += (a, e) => { if (e.Button == MouseButtons.Left) ToggleFromTray(); };
            tray.BalloonTipClicked += (a, b) => { ShowFromTray(); if (pendingUpdate != null) PromptUpdate(pendingUpdate); };
        }

        void HideToTray()
        {
            Hide();
            ShowInTaskbar = false;
            if (!settings.ShownTrayTip)
            {
                settings.ShownTrayTip = true;
                settings.Save();
                Notify("UI Vault is still running here. Click the icon to open it, or right-click for Back Up Now.", ToolTipIcon.Info);
            }
        }

        public void ShowFromTray()
        {
            ShowInTaskbar = true;
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            BringToFront();
        }

        void ToggleFromTray()
        {
            if (Visible && WindowState != FormWindowState.Minimized) HideToTray(); else ShowFromTray();
        }

        void Notify(string text, ToolTipIcon icon)
        {
            try { tray.ShowBalloonTip(4000, "UI Vault", text, icon); } catch { }
        }

        // =============================================================== state

        void LoadState()
        {
            txtRoot.Text = !string.IsNullOrEmpty(settings.WowRoot) ? settings.WowRoot : (BackupEngine.GuessWowRoot() ?? "");
            // Blank (or the old Documents default) means "use the Backups folder next to UIVault.exe".
            txtLocal.Text = string.IsNullOrWhiteSpace(settings.LocalBackupDir) || AppSettings.SamePath(settings.LocalBackupDir, AppSettings.OldDefaultBackupDir)
                ? AppSettings.DefaultBackupDir
                : settings.LocalBackupDir;
            chkInterface.Checked = settings.IncludeInterface;
            chkWtf.Checked = settings.IncludeWtf;
            chkSafety.Checked = settings.SafetyBackup;
            chkMinTray.Checked = settings.MinimizeToTray;
            chkCloseTray.Checked = settings.CloseToTray;
            chkUpdates.Checked = settings.CheckForUpdates;
            chkStartMin.Checked = settings.StartMinimized;
            chkAutoBackup.Checked = settings.AutoBackupOnStart;
            loadingState = true;
            chkStartWindows.Checked = WindowsStartup.IsEnabled();
            loadingState = false;
            if (chkStartWindows.Checked) WindowsStartup.RepairPath(Application.ExecutablePath);
            startHiddenPending = settings.StartMinimized && !Program.JustUpdated; // after an update, come back the way the user left it
            numKeep.Value = Math.Max(0, Math.Min(999, settings.KeepLast));
            RefreshFlavors();
            if (BackupEngine.IsInsideGameData(txtLocal.Text, txtRoot.Text.Trim()) && AppSettings.SamePath(txtLocal.Text, AppSettings.DefaultBackupDir))
                txtLocal.Text = AppSettings.OldDefaultBackupDir; // UI Vault itself is inside WoW's Interface/WTF: keep backups out of harm's way
            Log("UI Vault " + AppVersion + " started. Settings are stored in " + AppSettings.AppDir);
            Shown += (a, b) => OnStartup();
        }

        void SaveState()
        {
            settings.WowRoot = txtRoot.Text.Trim();
            // Save the default as blank, so it keeps following the exe if the folder is moved.
            settings.LocalBackupDir = AppSettings.SamePath(txtLocal.Text.Trim(), AppSettings.DefaultBackupDir) ? "" : txtLocal.Text.Trim();
            settings.IncludeInterface = chkInterface.Checked;
            settings.IncludeWtf = chkWtf.Checked;
            settings.SafetyBackup = chkSafety.Checked;
            settings.MinimizeToTray = chkMinTray.Checked;
            settings.CloseToTray = chkCloseTray.Checked;
            settings.CheckForUpdates = chkUpdates.Checked;
            settings.StartMinimized = chkStartMin.Checked;
            settings.AutoBackupOnStart = chkAutoBackup.Checked;
            settings.KeepLast = (int)numKeep.Value;
            settings.Flavor = CurrentFlavor == null ? settings.Flavor : CurrentFlavor.Folder;
            settings.Save();
        }

        FlavorItem CurrentFlavor { get { return cboFlavor.SelectedItem as FlavorItem; } }

        string GameDir
        {
            get
            {
                var f = CurrentFlavor;
                return f == null ? null : (f.Folder.Length == 0 ? txtRoot.Text.Trim() : Path.Combine(txtRoot.Text.Trim(), f.Folder));
            }
        }

        /// <summary>Throws if the backup folder sits inside WoW's Interface or WTF folder, where a restore would wipe it.</summary>
        void CheckBackupDirIsSafe()
        {
            if (BackupEngine.IsInsideGameData(BackupDir, txtRoot.Text.Trim()))
                throw new Exception("Your backup folder is inside WoW's Interface or WTF folder:\n" + BackupDir +
                                    "\n\nA restore replaces those folders, which would delete your backups. Pick a backup folder outside them on the Back up tab.");
        }

        string BackupDir
        {
            get
            {
                var d = txtLocal.Text.Trim();
                return d.Length > 0 ? d : AppSettings.DefaultBackupDir;
            }
        }

        void RefreshFlavors()
        {
            string want = CurrentFlavor != null ? CurrentFlavor.Folder : settings.Flavor;
            var flavors = BackupEngine.FindFlavors(txtRoot.Text.Trim());
            cboFlavor.BeginUpdate();
            cboFlavor.Items.Clear();
            foreach (var f in flavors) cboFlavor.Items.Add(f);
            cboFlavor.EndUpdate();
            if (flavors.Count > 0)
            {
                int idx = flavors.FindIndex(f => string.Equals(f.Folder, want, StringComparison.OrdinalIgnoreCase));
                cboFlavor.SelectedIndex = idx >= 0 ? idx : 0;
            }
            settings.WowRoot = txtRoot.Text.Trim();
            settings.Save();
            UpdateFound();
        }

        void UpdateFound()
        {
            var dir = GameDir;
            if (dir == null)
            {
                lblFound.ForeColor = Color.Firebrick;
                lblFound.Text = string.IsNullOrWhiteSpace(txtRoot.Text) ? "Pick your World of Warcraft folder." : "No WoW versions found in this folder.";
                return;
            }
            bool i = Directory.Exists(Path.Combine(dir, "Interface")), w = Directory.Exists(Path.Combine(dir, "WTF"));
            lblFound.ForeColor = i || w ? Color.DarkGreen : Color.Firebrick;
            lblFound.Text = "Interface: " + (i ? "found" : "missing") + "     WTF: " + (w ? "found" : "missing");
        }

        // =============================================================== operations

        async Task RunOp(Func<CancellationToken, Task> op)
        {
            if (busy) return;
            SaveState();
            busy = true;
            opCts = new CancellationTokenSource();
            SetBusy(true);
            try { await op(opCts.Token); }
            catch (OperationCanceledException) { Status("Cancelled.", 0); Log("Cancelled."); }
            catch (Exception ex)
            {
                Status("Something went wrong. See the log below.", 0);
                Log("ERROR: " + ex.Message);
                if (!Visible) Notify("Something went wrong: " + ex.Message, ToolTipIcon.Error);
                else MessageBox.Show(this, ex.Message, "UI Vault", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                busy = false;
                opCts.Dispose();
                opCts = null;
                SetBusy(false);
            }
        }

        void SetBusy(bool on)
        {
            foreach (Control c in new Control[] { btnBackup, btnRestore, btnDelete, btnRefresh, btnFixOrder, cboFlavor, txtRoot, tabs.TabPages[0] })
                c.Enabled = !on;
            trayBackup.Enabled = !on;
            btnCancel.Enabled = on;
            UseWaitCursor = on;
            tray.Text = on ? "UI Vault - working..." : "UI Vault " + AppVersion;
        }

        IProgress<ProgressInfo> EngineProgress()
        {
            return new Progress<ProgressInfo>(p => Status(p.Text, p.Fraction));
        }

        Task DoBackup(CancellationToken ct)
        {
            return DoBackup(ct, false);
        }

        /// <summary>The "back up when UI Vault starts" option. Quiet: never pops up, just logs (and a tray note if hidden).</summary>
        async Task DoAutoBackup(CancellationToken ct)
        {
            var dir = GameDir;
            if (dir == null || !Directory.Exists(dir)) { Log("Automatic backup skipped: pick your WoW folder and version first."); return; }
            if (!chkInterface.Checked && !chkWtf.Checked) { Log("Automatic backup skipped: tick Interface, WTF, or both on the Back up tab."); return; }
            if (BackupEngine.IsInsideGameData(BackupDir, txtRoot.Text.Trim())) { Log("Automatic backup skipped: your backup folder is inside WoW's Interface or WTF folder. Pick another on the Back up tab."); return; }
            var running = BackupEngine.RunningWowProcesses(txtRoot.Text.Trim());
            if (running.Count > 0)
            {
                Log("Automatic backup skipped: WoW is already running (" + string.Join(", ", running) + "), so WTF may be half-saved. Click Back Up Now after you close WoW.");
                return;
            }
            try
            {
                Log("Automatic backup (runs every time UI Vault starts; turn it off on the Options tab).");
                await DoBackup(ct, true);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                Log("Automatic backup failed: " + ex.Message);
                Status("Automatic backup failed. See the log below.", 0);
                if (!Visible) Notify("Automatic backup failed: " + ex.Message, ToolTipIcon.Warning);
            }
        }

        async Task DoBackup(CancellationToken ct, bool automatic)
        {
            var dir = GameDir;
            if (dir == null || !Directory.Exists(dir)) throw new Exception("Pick your World of Warcraft folder and version first.");
            if (!chkInterface.Checked && !chkWtf.Checked) throw new Exception("Tick Interface, WTF, or both.");
            CheckBackupDirIsSafe();

            var running = automatic ? new List<string>() : BackupEngine.RunningWowProcesses(txtRoot.Text.Trim());
            if (running.Count > 0 && MessageBox.Show(this,
                    "WoW is running (" + string.Join(", ", running) + ").\n\nWoW only writes addon settings to WTF when you log out or /reload, " +
                    "so this backup may miss your latest changes. Back up anyway?", "UI Vault", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;

            var flavor = CurrentFlavor;
            string destDir = BackupDir;
            bool iface = chkInterface.Checked, wtf = chkWtf.Checked;
            int keep = (int)numKeep.Value;
            var skipped = new List<string>();
            var eng = EngineProgress();

            Log("Backing up " + flavor.Display + " (" + (iface && wtf ? "Interface + WTF" : iface ? "Interface" : "WTF") + ")...");
            string zip = await Task.Run(() => BackupEngine.CreateBackup(dir, flavor.Label, iface, wtf, destDir, BackupEngine.Prefix, eng, ct, skipped), ct);
            long size = new FileInfo(zip).Length;
            Log("Created " + Path.GetFileName(zip) + " (" + FmtSize(size) + ").");
            foreach (var s in skipped.Take(20)) Log("  Skipped: " + s);
            if (skipped.Count > 20) Log("  ...and " + (skipped.Count - 20) + " more skipped files.");

            if (keep > 0)
                foreach (var r in BackupEngine.PruneLocal(destDir, BackupEngine.Prefix, flavor.Label, keep))
                    Log("  Removed old backup " + r);

            Status("Backup complete: " + Path.GetFileName(zip), 1);
            if (!Visible) Notify("Backup complete (" + FmtSize(size) + ").", ToolTipIcon.Info);
        }

        void RefreshList()
        {
            if (busy) return;
            LoadList();
        }

        void LoadList()
        {
            lvBackups.Items.Clear();
            var dir = BackupDir;
            lblRestoreDir.Text = "Backups in: " + dir;
            var entries = new List<Entry>();
            if (Directory.Exists(dir))
                foreach (var f in Directory.GetFiles(dir, "*.zip"))
                {
                    var fi = new FileInfo(f);
                    var bn = BackupName.Parse(fi.Name);
                    entries.Add(new Entry { Name = fi.Name, LocalPath = f, Size = fi.Length, Date = bn != null ? bn.Stamp : fi.LastWriteTime });
                }

            lvBackups.BeginUpdate();
            foreach (var e in entries.OrderByDescending(x => x.Date))
            {
                var bn = BackupName.Parse(e.Name);
                string version = bn == null ? "?" : bn.Label + (bn.IsPreRestore ? " (pre-restore)" : "");
                var item = new ListViewItem(new[] { e.Date.ToString("yyyy-MM-dd  h:mm tt"), version, FmtSize(e.Size), e.Name }) { Tag = e };
                if (bn != null && bn.IsPreRestore) item.ForeColor = SystemColors.GrayText;
                lvBackups.Items.Add(item);
            }
            lvBackups.EndUpdate();
            if (lvBackups.Items.Count > 0) lvBackups.Items[0].Selected = true;
            Status(entries.Count + " backup(s) found.", 0);
        }

        Entry SelectedEntry
        {
            get { return lvBackups.SelectedItems.Count == 0 ? null : lvBackups.SelectedItems[0].Tag as Entry; }
        }

        async Task DoRestore(CancellationToken ct)
        {
            var e = SelectedEntry;
            if (e == null) throw new Exception("Pick a backup from the list first.");
            var dir = GameDir;
            if (dir == null || !Directory.Exists(dir)) throw new Exception("Pick your World of Warcraft folder and version first.");
            if (!chkRInterface.Checked && !chkRWtf.Checked) throw new Exception("Tick Restore Interface, Restore WTF, or both.");
            CheckBackupDirIsSafe();

            var running = BackupEngine.RunningWowProcesses(txtRoot.Text.Trim());
            if (running.Count > 0)
                throw new Exception("Please close WoW first (" + string.Join(", ", running) + "). WoW overwrites WTF when it exits, which would undo the restore.");

            var flavor = CurrentFlavor;
            string zip = e.LocalPath;
            var contents = await Task.Run(() => BackupEngine.Inspect(zip), ct);
            bool doI = chkRInterface.Checked && contents.HasInterface;
            bool doW = chkRWtf.Checked && contents.HasWtf;
            if (!doI && !doW)
                throw new Exception("That backup doesn't contain the folders you ticked. It has: " +
                                    (contents.HasInterface ? "Interface " : "") + (contents.HasWtf ? "WTF" : "") +
                                    (!contents.HasInterface && !contents.HasWtf ? "nothing restorable" : ""));

            string what = doI && doW ? "Interface and WTF folders" : doI ? "Interface folder" : "WTF folder";
            string msg = "This will replace your " + what + " in:\n" + dir + "\n\nwith the copy from " + e.Name + ".";
            var parsed = BackupName.Parse(e.Name);
            string backupLabel = contents.Label ?? (parsed != null ? parsed.Label : null);
            if (backupLabel != null && !backupLabel.Equals(flavor.Label, StringComparison.OrdinalIgnoreCase))
                msg += "\n\nHeads up: this backup came from \"" + backupLabel + "\" but you're restoring into \"" + flavor.Label + "\".";
            msg += chkSafety.Checked ? "\n\nYour current folders will be saved first." : "\n\nYour current folders will NOT be saved first.";
            if (MessageBox.Show(this, msg + "\n\nContinue?", "Restore", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            var eng = EngineProgress();
            if (chkSafety.Checked)
            {
                bool hasI = doI && Directory.Exists(Path.Combine(dir, "Interface"));
                bool hasW = doW && Directory.Exists(Path.Combine(dir, "WTF"));
                if (hasI || hasW)
                {
                    string localDir = BackupDir;
                    Log("Saving your current folders first...");
                    string safety = await Task.Run(() => BackupEngine.CreateBackup(dir, flavor.Label, hasI, hasW, localDir, BackupEngine.PreRestorePrefix, eng, ct, null), ct);
                    Log("Saved " + Path.GetFileName(safety) + " (" + FmtSize(new FileInfo(safety).Length) + ").");
                    foreach (var r in BackupEngine.PruneLocal(localDir, BackupEngine.PreRestorePrefix, flavor.Label, 5))
                        Log("  Removed old pre-restore copy " + r);
                }
            }

            Log("Restoring " + what + " from " + e.Name + "...");
            var updatedByOthers = new List<string>();
            int verified = await Task.Run(() => BackupEngine.Restore(zip, dir, doI, doW, eng, ct, false, updatedByOthers), ct);
            Log("Restore complete. Checked " + verified + " restored files against the backup: all match.");
            foreach (var f in updatedByOthers)
            {
                if (f.StartsWith("LINK-SKIPPED:"))
                    Log("  " + f.Substring(13) + " is inside a linked folder, so it was left alone (its real files live somewhere else).");
                else if (f.StartsWith("LINK-REPLACED:"))
                    Log("  " + f.Substring(14) + " was a linked folder, but the backup has a real folder there, so the backup's copy was restored. What the link pointed to wasn't touched.");
                else if (f.StartsWith("LINK-STUCK:"))
                    Log("  Couldn't put back the linked folder " + f.Substring(11) + ". Your old folder was kept so nothing is lost; you can move it back by hand.");
                else
                    Log("  " + f + " was updated by another program during the restore (like the TSM desktop app), so its newer version was kept.");
            }
            LogNotableFiles(zip, dir);
            Status("Restore complete. Your " + what + " now match " + e.Name, 1);
            string doneMsg = "Restore complete.";
            if (WowFixes.HasTradeSkillMaster(dir))
            {
                doneMsg += "\n\nYou use TradeSkillMaster: the TSM desktop app needs to resync with your restored TSM data. " +
                           "Give it a few minutes with the TSM app open. If your TSM data still looks wrong after that, open the TSM app " +
                           "and restore TSM from one of its own backups.";
                Log("Note: TradeSkillMaster is installed. The TSM desktop app needs a few minutes to resync after a restore, " +
                    "or you can restore TSM from a backup inside the TSM app.");
            }
            MessageBox.Show(this, doneMsg, "UI Vault", MessageBoxButtons.OK, MessageBoxIcon.Information);
            UpdateFound();
            LoadList();
        }

        async Task DoDelete(CancellationToken ct)
        {
            var e = SelectedEntry;
            if (e == null) throw new Exception("Pick a backup from the list first.");
            if (MessageBox.Show(this, "Delete " + e.Name + "? This can't be undone.", "Delete backup",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            await Task.Run(() => File.Delete(e.LocalPath), ct);
            Log("Deleted " + e.Name + ".");
            LoadList();
        }

        /// <summary>Logs the restored copy of files people commonly ask about, so it's easy to confirm what was restored.</summary>
        void LogNotableFiles(string zip, string gameDir)
        {
            try
            {
                var wtfAccount = Path.Combine(Path.Combine(gameDir, "WTF"), "Account");
                if (!Directory.Exists(wtfAccount)) return;
                foreach (var f in Directory.GetFiles(wtfAccount, "character-list-order.txt", SearchOption.AllDirectories))
                {
                    var fi = new FileInfo(f);
                    Log("  " + f.Substring(gameDir.Length).TrimStart('\\', '/') + ": restored, " + fi.Length + " bytes, dated " + fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm"));
                }
            }
            catch { }
        }

        async Task DoFixCharacterOrder(CancellationToken ct)
        {
            var dir = GameDir;
            if (dir == null || !Directory.Exists(dir)) throw new Exception("Pick your World of Warcraft folder and version first.");

            var running = BackupEngine.RunningWowProcesses(txtRoot.Text.Trim());
            if (running.Count > 0)
                throw new Exception("Please close WoW first (" + string.Join(", ", running) + "). WoW rewrites the character order when it closes, which would undo the fix.");

            var fixes = await Task.Run(() => WowFixes.FindCharacterOrderFixes(dir), ct);
            if (fixes.Count == 0)
            {
                MessageBox.Show(this, "WoW hasn't saved an earlier character order (no character-list-order .old file) for " + CurrentFlavor.Display +
                    ", so there's nothing to put back.", "Fix Character Order", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var todo = fixes.Where(f => !f.AlreadySame).ToList();
            if (todo.Count == 0)
            {
                MessageBox.Show(this, "Your character order already matches the order WoW saved before, so there's nothing to fix.",
                    "Fix Character Order", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string accounts = string.Join("\n", todo.Select(f => "  \u2022 " + f.Account + "  (order saved " + f.OldDate.ToString("yyyy-MM-dd h:mm tt") + ")"));
            if (MessageBox.Show(this,
                    "This puts back the character order WoW saved just before it last reset, for:\n\n" + accounts +
                    "\n\nYour current order is kept as a copy (character-list-order.txt" + WowFixes.BeforeFixSuffix + "), so you can undo this." +
                    "\n\nContinue?", "Fix Character Order", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            foreach (var f in todo)
            {
                await Task.Run(() => WowFixes.ApplyCharacterOrderFix(f), ct);
                Log("Fixed character order for " + f.Account + " (used WoW's saved copy from " + f.OldDate.ToString("yyyy-MM-dd h:mm tt") + ").");
            }
            Status("Character order fixed.", 1);
            MessageBox.Show(this,
                "Character order fixed." +
                "\n\nTo make it stick: when you're done playing, go back to character select, click Back to reach the login screen, and close the game from there. " +
                "Closing WoW while logged into a character is what usually makes WoW reset the order.",
                "Fix Character Order", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        /// <summary>"Start minimized to the tray": skip showing the window on the very first Show.</summary>
        protected override void SetVisibleCore(bool value)
        {
            if (value && startHiddenPending)
            {
                startHiddenPending = false;
                ShowInTaskbar = false;
                if (!IsHandleCreated) CreateHandle();
                base.SetVisibleCore(false);
                BeginInvoke(new Action(() =>
                {
                    OnStartup();
                    if (!Program.StartedByWindows && !Program.JustUpdated)
                        Notify("UI Vault is running in the tray. Click the icon to open it.", ToolTipIcon.Info);
                }));
                return;
            }
            base.SetVisibleCore(value);
        }

        void SetStartWithWindows(bool on)
        {
            if (loadingState) return;
            try
            {
                WindowsStartup.Set(on, Application.ExecutablePath);
                Log(on ? "UI Vault will start when Windows starts." : "UI Vault won't start with Windows anymore.");
                if (on && !chkStartMin.Checked &&
                    MessageBox.Show(this, "Also start UI Vault minimized to the tray, so it doesn't pop open every time you log in to Windows?",
                        "Start with Windows", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    chkStartMin.Checked = true;
            }
            catch (Exception ex)
            {
                Log("ERROR: couldn't change the Windows startup setting: " + ex.Message);
                loadingState = true;
                chkStartWindows.Checked = WindowsStartup.IsEnabled();
                loadingState = false;
            }
        }

        void UpdateFixStatus()
        {
            if (lblFixStatus == null) return;
            var dir = GameDir;
            if (dir == null || !Directory.Exists(dir))
            {
                lblFixStatus.ForeColor = Color.Firebrick;
                lblFixStatus.Text = "Pick your WoW folder and version at the top first.";
                return;
            }
            List<CharacterOrderFix> fixes;
            try { fixes = WowFixes.FindCharacterOrderFixes(dir); }
            catch { fixes = new List<CharacterOrderFix>(); }
            string ver = CurrentFlavor != null ? CurrentFlavor.Display : "this version";
            if (fixes.Count == 0)
            {
                lblFixStatus.ForeColor = SystemColors.GrayText;
                lblFixStatus.Text = "WoW hasn't saved an earlier character order for " + ver + " yet, so there's nothing to put back.";
            }
            else if (fixes.All(f => f.AlreadySame))
            {
                lblFixStatus.ForeColor = Color.DarkGreen;
                lblFixStatus.Text = "Your character order already matches WoW's saved copy. Nothing to fix.";
            }
            else
            {
                var todo = fixes.Where(f => !f.AlreadySame).ToList();
                lblFixStatus.ForeColor = SystemColors.ControlText;
                lblFixStatus.Text = "Ready: WoW has a saved order for " + string.Join(", ", todo.Select(f => f.Account)) +
                                    " (saved " + todo.Max(f => f.OldDate).ToString("yyyy-MM-dd h:mm tt") + ").";
            }
        }

        // =============================================================== updates

        async void OnStartup()
        {
            if (startupDone) return;
            startupDone = true;
            try { Updater.CleanupOld(Application.ExecutablePath); } catch { }
            if (Program.JustUpdated)
            {
                Log("Updated to version " + AppVersion + ".");
                Status("Updated to version " + AppVersion + ".", 1);
            }
            if (settings.AutoBackupOnStart && !Program.JustUpdated)
                await RunOp(DoAutoBackup);
            if (settings.CheckForUpdates) CheckUpdates(true);
        }

        /// <summary>quiet = the automatic startup check: no popups unless there's actually an update.</summary>
        async void CheckUpdates(bool quiet)
        {
            if (checkingUpdates || busy) return;
            checkingUpdates = true;
            btnCheckUpdates.Enabled = trayUpdate.Enabled = false;
            lblUpdate.Text = "Checking GitHub for updates...";
            try
            {
                var info = await Updater.CheckAsync();
                settings.LastUpdateCheck = DateTime.UtcNow.ToString("o");
                settings.Save();
                if (info == null)
                {
                    lblUpdate.Text = "You have the newest version (" + AppVersion + ").";
                    if (!quiet) MessageBox.Show(this, "You have the newest version of UI Vault (" + AppVersion + ").", "UI Vault", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                pendingUpdate = info;
                lblUpdate.Text = "Version " + info.Version + " is available (you have " + AppVersion + ").";
                Log("Update available: version " + info.Version + ".");
                if (!Visible) Notify("UI Vault " + info.Version + " is available. Click here to update.", ToolTipIcon.Info);
                else PromptUpdate(info);
            }
            catch (Exception ex)
            {
                lblUpdate.Text = "Couldn't check for updates.";
                Log("Update check failed: " + ex.Message);
                if (!quiet) MessageBox.Show(this, ex.Message, "UI Vault", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                checkingUpdates = false;
                btnCheckUpdates.Enabled = trayUpdate.Enabled = true;
            }
        }

        async void PromptUpdate(UpdateInfo info)
        {
            if (busy) return;
            string notes = Updater.ShortNotes(info.Notes, 700);
            string msg = "UI Vault " + info.Version + " is available. You have " + AppVersion + "." +
                         (notes.Length > 0 ? "\n\nWhat's new:\n" + notes : "") +
                         "\n\nUpdate now? UI Vault will download it from GitHub and restart. Your backups and settings stay put.";
            var answer = MessageBox.Show(this, msg, "Update available", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
            if (answer != DialogResult.Yes)
            {
                Log("Update postponed. You can update any time from Options > Check for Updates Now.");
                return;
            }
            await RunOp(ct => DoUpdate(info, ct));
        }

        async Task DoUpdate(UpdateInfo info, CancellationToken ct)
        {
            Log("Downloading UI Vault " + info.Version + " from GitHub...");
            string exe = Application.ExecutablePath;
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            var notes = new List<string>();
            var prog = EngineProgress();
            string newExe = await Task.Run(() => Updater.InstallAsync(info, dir, exe, prog, ct, notes));
            foreach (var n in notes) Log(n);
            Log("Update installed. Restarting...");
            Status("Update installed. Restarting...", 1);

            Updater.Restart(newExe);
            restartingForUpdate = true;
            reallyExit = true;
            BeginInvoke(new Action(Close));
        }

        // =============================================================== helpers

        void OpenBackupFolder()
        {
            var d = BackupDir;
            try
            {
                Directory.CreateDirectory(d);
                Process.Start("explorer.exe", "\"" + d + "\"");
            }
            catch (Exception ex) { Log("ERROR: " + ex.Message); }
        }

        void BrowseRoot()
        {
            using (var d = new FolderBrowserDialog { Description = "Select your World of Warcraft folder (the one that contains _retail_, _classic_, etc.)", SelectedPath = txtRoot.Text })
                if (d.ShowDialog(this) == DialogResult.OK)
                {
                    var path = d.SelectedPath;
                    var name = Path.GetFileName(path.TrimEnd('\\'));
                    // If they picked _retail_ itself, step up so all versions show in the list.
                    if (name.StartsWith("_") && name.EndsWith("_") && Directory.GetParent(path) != null)
                    {
                        settings.Flavor = name;
                        cboFlavor.Items.Clear();
                        path = Directory.GetParent(path).FullName;
                    }
                    txtRoot.Text = path;
                    RefreshFlavors();
                }
        }

        void BrowseLocal()
        {
            using (var d = new FolderBrowserDialog { Description = "Where should backups be saved?", SelectedPath = txtLocal.Text })
                if (d.ShowDialog(this) == DialogResult.OK)
                {
                    if (BackupEngine.IsInsideGameData(d.SelectedPath, txtRoot.Text.Trim()))
                    {
                        MessageBox.Show(this, "That folder is inside WoW's Interface or WTF folder. A restore replaces those folders, which would delete your backups.\n\nPlease pick a folder outside them.",
                            "Pick a different folder", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    txtLocal.Text = d.SelectedPath;
                    SaveState();
                }
        }

        void Status(string text, double fraction)
        {
            lblStatus.Text = text;
            progress.Value = (int)Math.Max(0, Math.Min(1000, fraction * 1000));
        }

        void Log(string line)
        {
            txtLog.AppendText("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + line + Environment.NewLine);
        }

        static string FmtSize(long bytes)
        {
            if (bytes >= 1L << 30) return (bytes / (double)(1L << 30)).ToString("0.00") + " GB";
            if (bytes >= 1L << 20) return (bytes / (double)(1L << 20)).ToString("0.0") + " MB";
            if (bytes >= 1L << 10) return (bytes / 1024.0).ToString("0") + " KB";
            return bytes + " B";
        }
    }
}
