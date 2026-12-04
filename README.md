# UI Vault

A small Windows app that backs up and restores your World of Warcraft `Interface` and `WTF` folders, so your addons, addon settings, keybinds and macros are one click away from safe.

![version](https://img.shields.io/badge/version-0.0.0.14-informational)

### [⬇ Download UI Vault](https://github.com/I-AM-T3X/UI-Vault/releases/latest/download/UIVault.zip)

Always the newest version. Unzip it and run `UIVault.exe`. Details below.

## Features

- **Finds WoW for you.** It lists every version you have installed (Retail, Classic Era, Anniversary, PTR, and so on). Clients that keep `Interface` and `WTF` in their main folder work too.
- **Back up when you want.** Click **Back Up Now** and you get a normal `.zip`, like `UIVault_retail_2026-12-02_18-15-30.zip`. If you like, switch on **Back up automatically** under **Options > When UI Vault starts**. Together with **Start with Windows**, that gives you a fresh backup every time you log in, before you've opened WoW. (It's skipped if WoW is already running.)
- **Keeps everything in one place.** Backups go in a `Backups` folder right next to `UIVault.exe`, so you can move or copy the whole folder (to a USB stick, a new PC...) and the backups come along.
- **Safe restores.**
  - Your current folder is set aside first, and put back if anything goes wrong partway through. This works even while addon managers like WowUp or WoWthing are open.
  - Optionally saves your current setup as a `PreRestore` zip first, so any restore can be undone.
  - It won't restore while WoW is running, since WoW rewrites WTF when it closes.
- **Keeps things tidy.** "Keep the newest N" removes older backups for that WoW version.
- **Updates itself.** UI Vault checks GitHub every time it starts. When there's a new version it shows you what's new and, if you say yes, downloads it, checks it against its checksum, and restarts. Your backups and settings stay put.
- **Fixes a reset character order.** WoW sometimes scrambles your character select order. One click on the **Fixes** tab puts back the order WoW saved before the reset.
- **Lives in the system tray.** Minimizing tucks it next to the clock. Right-click the icon for **Back Up Now**.
- **Can start with Windows**, straight into the tray if you like. Both are switches on the **Options** tab.
- **One small exe.** It runs on Windows 10 and 11 with nothing to install.

`Cache`, `Fonts`, `Screenshots` and `Logs` are left out; it only touches `Interface` and `WTF`.

**Addon developers:** linked folders (junctions or symlinks, like `AddOns\MyAddon` pointing at your dev folder) are never backed up, written through, or deleted. They're left exactly as they are, and the files they point to are never touched.

---

## Getting UI Vault

Pick **one** of these two ways.

### Way 1: Download it ready-made (easiest)

1. Click **[Download UI Vault](https://github.com/I-AM-T3X/UI-Vault/releases/latest/download/UIVault.zip)**. That always gets the newest version, as `UIVault.zip`.
   (Or find it on the [Releases page](https://github.com/I-AM-T3X/UI-Vault/releases) under **Assets**. Don't click "Source code (zip)"; that's just the code, with no app in it.)
2. Right-click the zip, choose **Extract All...**, then click **Extract**. You'll get a folder called `UIVault`.
3. Open it and double-click **`UIVault.exe`**. Your backups will go in the `Backups` folder right beside it.

**Updating:** UI Vault tells you when there's a new version and updates itself. You can also check any time from **Options > Check for Updates Now**, or the tray icon's right-click menu. Prefer doing it by hand? Download the new `UIVault.zip` and extract it over your existing `UIVault` folder, replacing files when asked. Your backups are left alone either way.

Windows will probably show a blue **"Windows protected your PC"** box the first time, because the app isn't signed with a paid certificate. Click **More info**, then **Run anyway**.

Want your copy signed? Double-click **`Sign-UIVault.cmd`** in that same folder. See [About signing](#about-signing) first.

### Way 2: Build it yourself (one double-click)

This builds the app from the code on your own PC. You don't need to install anything; Windows already has everything it needs.

1. On this page, click the green **Code** button, then **Download ZIP**.
2. Right-click the downloaded zip and choose **Extract All...**. GitHub puts its own folder inside the zip, so to avoid a folder-inside-a-folder, delete the last folder name from the path in the Extract box (so it ends at, say, `Desktop`), then click **Extract**. You'll get a `UI-Vault-main` folder; feel free to rename it to just `UIVault`.
   (Important: don't run anything from *inside* the zip. Extract it first.)
3. Open the extracted folder and double-click **`Build UI Vault.cmd`**.
4. Follow along in the window. It will:
   - build `UIVault.exe`,
   - ask if you want to sign it (optional; see [About signing](#about-signing)),
   - put the finished **`UIVault.exe`** right there in the main folder,
   - offer to open it for you.

That's it. Run `Build UI Vault.cmd` again any time you download a newer version of the code.

---

## About signing

Signing is optional. UI Vault works the same either way.

**What it does:** puts your name on the exe as the publisher. If the file ever gets changed by anything, Windows will show the signature as invalid. Check it any time: right-click `UIVault.exe` > **Properties** > **Digital Signatures**.

**What it doesn't do:** it isn't a "real" certificate from a company like DigiCert. It's only trusted on **your** PC, so it won't change anything for other people.

**What you'll see:** Windows pops up a **Security Warning** saying it's about to install a certificate it can't verify. That's expected: it's your own certificate. Click **Yes**. If you click No, signing won't work, and you can just run it again.

**What it changes on your PC:** it adds one certificate to your Windows user account (not system-wide). The key that goes with it is locked to your PC and can't be copied off. To remove it, open the UI Vault folder, click the address bar, type `powershell`, press Enter, and run:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Sign-UIVault.ps1 -Remove
```

(If you used Way 1, leave off `scripts\`.) Your exe stays signed, but your PC stops trusting that certificate.

---

## About updates

- **What it contacts:** only GitHub. It reads this repo's latest release from `api.github.com` and downloads `UIVault.zip` from the release. Nothing about you or your PC is sent.
- **When:** every time UI Vault starts. Turn that off under **Options** if you'd rather only check by hand.
- **Safety:** the download is checked against the release's SHA-256 checksum before anything is touched. If it doesn't match, the update is cancelled and nothing changes.
- **Signed copies:** if you self-signed your copy, the update signs the new version with your same certificate, with no popups.
- **Pre-releases are skipped.** Only full releases count as updates.
- **If it can't update** (for example, UI Vault is in a folder it can't write to, like Program Files), it tells you, and you can update by hand from the [Releases page](https://github.com/I-AM-T3X/UI-Vault/releases).

---

## Troubleshooting

| What happened | What to do |
|---|---|
| **I downloaded a zip and there's no UIVault.exe in it** | You grabbed **Source code (zip)**. Either download **`UIVault.zip`** under Assets instead, or extract the source zip and run `Build UI Vault.cmd` (Way 2). |
| **"I can't find UI Vault's code next to this file"** | You ran `Build UI Vault.cmd` from inside the zip. Right-click the zip > **Extract All...**, then run it from the extracted folder. |
| **Restore says a file was locked** | An addon manager (WowUp, CurseForge, WoWthing) or an open Explorer window was using that file. UI Vault puts everything back the way it was, so nothing is lost. Close those apps and try the restore again. |
| **"UI Vault is running right now"** | Close UI Vault. If it's in the system tray (by the clock), right-click its icon > **Exit**. Then press a key in the setup window. |
| **Signing didn't work** | Usually means **No** was clicked on the Windows security popup. Run `Build UI Vault.cmd` again and click **Yes**. Or skip signing; the app still works. |
| **"Couldn't copy UIVault.exe into this folder"** | Move the whole UI Vault folder somewhere you own, like your Desktop or Documents, not Program Files. |
| **A window flashes red and closes** | Use `Build UI Vault.cmd` or `Sign-UIVault.cmd`, not the `.ps1` file directly. Those keep the window open. If signing failed, check `Sign-UIVault-log.txt` in the same folder. |
| **"Windows protected your PC" when opening UIVault.exe** | Click **More info** > **Run anyway**. This happens with apps that aren't signed by a paid certificate. |
| **"Couldn't reach GitHub to check for updates"** | Your internet or a firewall blocked it. UI Vault works fine without it; try **Check for Updates Now** later, or download from the Releases page. |
| **My character select order got reset** | That's a WoW bug, and it happens with or without UI Vault. Close WoW, then open the **Fixes** tab and click **Fix Character Order**. It puts back the order WoW saved just before the reset, and keeps a copy of the current one so you can undo it. To make the order stick, leave WoW through the login screen: character select > **Back** > close the game. |
| **The log says a file "was updated by another program during the restore"** | Usually the TradeSkillMaster desktop app, which keeps rewriting `TradeSkillMaster_AppHelper\AppData.lua` with fresh prices. That's fine: UI Vault keeps the newer version and finishes the restore. |
| **UI Vault starts but no window appears** | **Start minimized to the system tray** is on, so it's waiting in the tray by the clock. Click its icon to open it, or turn that switch off on the **Options** tab. |
| **I want UI Vault to stop starting with Windows** | Untick **Start UI Vault when Windows starts** on the **Options** tab. You can also turn it off in Task Manager > **Startup apps**. |
| **I use TradeSkillMaster (TSM) and my TSM data looks off after a restore** | The TSM desktop app needs to resync with your restored TSM data. Give it a few minutes with the TSM app open. If it still looks wrong, open the TSM app and restore TSM from one of its own backups. |
| **"Your backup folder is inside WoW's Interface or WTF folder"** | A restore replaces those folders, which would delete backups kept inside them. Pick a backup folder somewhere else on the Back up tab. |
| **The log says a folder was "left out" because it's linked** | That folder is a junction or symlink pointing somewhere else (often an addon dev folder). UI Vault leaves links alone so it can never change files outside WoW. |
| **"There isn't enough free disk space"** | Restores check for room first, so nothing gets half-done. Free up some space on that drive and try again. |
| **The tray icon is hidden** | Click the **^** arrow by the clock. To keep it always visible, drag the icon onto the taskbar. |
| **Something else** | [Open an issue](https://github.com/I-AM-T3X/UI-Vault/issues) and paste everything the window says. |

---

## For developers

- `scripts\build.cmd` builds `dist\UIVault.exe` using the C# compiler built into Windows (.NET Framework 4.x). `scripts\build.cmd test` also runs the tests in `tests\` (about 100 checks, including hostile zips, linked folders, low disk space and locked files). GitHub Actions runs them on Windows for every push.
- `scripts\Sign-UIVault.ps1` takes `-Path`, `-Name` (publisher name, defaults to your Windows user name), `-Remove` and `-NoPause`.
- The icon is drawn by `tools/make_icon.py` (needs Python and Pillow), which writes `src/UIVault.ico`.
- GitHub Actions builds and tests every push (`.github/workflows/build.yml`). Pushing a tag like `v0.0.0.15`, or publishing a release with a new tag, attaches `UIVault.zip` and a SHA-256 checksum to the release. Bump the version in `src/AssemblyInfo.cs` first.

### Where things are stored

| What | Where |
|---|---|
| Settings | `%APPDATA%\UIVault\settings.json` |
| Backups | A `Backups` folder next to `UIVault.exe`, so everything stays together. If that folder isn't writable (for example under Program Files), it uses `Documents\UI Vault Backups` instead. You can pick any folder on the Back up tab. |

## License

MIT. See [LICENSE](LICENSE).

UI Vault is a fan-made tool and isn't affiliated with or endorsed by Blizzard Entertainment. World of Warcraft is a trademark of Blizzard Entertainment, Inc.
