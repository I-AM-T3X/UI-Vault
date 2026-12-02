# UI Vault

A small Windows app that backs up and restores your World of Warcraft `Interface` and `WTF` folders, so your addons, addon settings, keybinds and macros are one click away from safe.

![version](https://img.shields.io/badge/version-0.0.0.1-informational)

## Features

- **Finds WoW for you.** It lists every version you have installed (Retail, Classic Era, Anniversary, PTR, and so on). Clients that keep `Interface` and `WTF` in their main folder work too.
- **Manual backups only.** Nothing runs on a schedule. You click **Back Up Now** and you get a normal `.zip`, like `UIVault_retail_2026-12-02_18-15-30.zip`.
- **Safe restores.**
  - Your current folder is moved aside first, and put back if anything goes wrong partway through.
  - Optionally saves your current setup as a `PreRestore` zip first, so any restore can be undone.
  - It won't restore while WoW is running, since WoW rewrites WTF when it closes.
- **Keeps things tidy.** "Keep the newest N" removes older backups for that WoW version.
- **Lives in the system tray.** Minimizing tucks it next to the clock. Right-click the icon for **Back Up Now**.
- **One small exe.** It runs on Windows 10 and 11 with nothing to install (it uses .NET Framework 4.8, which Windows already has).

`Cache`, `Fonts`, `Screenshots` and `Logs` are left out; it only touches `Interface` and `WTF`.

## Download

Grab the latest zip from [Releases](https://github.com/I-AM-T3X/UIVault/releases), unzip it anywhere, and run `UIVault.exe`.

Each release also has a `.sha256` file if you want to check the download:

```powershell
Get-FileHash .\UIVault-v0.0.0.1.zip -Algorithm SHA256
```

### "Windows protected your PC"

The release exe isn't signed with a paid certificate, so Windows SmartScreen will warn you the first time. Click **More info**, then **Run anyway**. If you'd rather not, you can [build it yourself](#build-it-yourself) or [self-sign your copy](#self-signing-your-copy-optional).

## Self-signing your copy (optional)

The download includes `Sign-UIVault.cmd`. Double-click it and it will:

1. Create a personal code-signing certificate for your Windows user. Its private key is locked to your PC and can't be exported.
2. Tell your PC to trust that certificate. Windows will show a security prompt; click **Yes**.
3. Sign `UIVault.exe` with it.

Afterwards, right-click `UIVault.exe` > **Properties** > **Digital Signatures** shows it signed by you. If the file is ever changed, by anything, Windows will report the signature as invalid.

Some things to know before you run it:

- **It's only trusted on your PC.** Self-signing doesn't make the exe trusted anywhere else, and it doesn't change SmartScreen for other people. It's a way to lock down your own copy.
- **It adds a trusted certificate to your Windows user account.** Anything signed with that key would be trusted on your PC. The key never leaves your machine, but if you'd rather not keep it around, undo everything with:

  ```powershell
  .\Sign-UIVault.ps1 -Remove
  ```

- **You can pick the publisher name.** It defaults to your Windows user name. To use your own:

  ```powershell
  .\Sign-UIVault.ps1 -Name "Your Name"
  ```

## Build it yourself

You don't need Visual Studio. Windows already ships with the C# compiler this uses.

```cmd
git clone https://github.com/I-AM-T3X/UIVault.git
cd UIVault
build.cmd
```

That builds `dist\UIVault.exe`. To also run the tests, use `build.cmd test`. The signing scripts are copied into `dist` too, so you can sign what you built:

```cmd
dist\Sign-UIVault.cmd
```

The icon is drawn by `tools/make_icon.py` (needs Python and Pillow), which writes `src/UIVault.ico`.

## How releases are made

Every push is built and tested by GitHub Actions on Windows (see `.github/workflows/build.yml`). Pushing a tag like `v0.0.0.2` builds the exe, zips it with the signing scripts, and publishes a GitHub Release with a SHA-256 checksum. Remember to bump the version in `src/AssemblyInfo.cs` first.

## Where things are stored

| What | Where |
|---|---|
| Settings | `%APPDATA%\UIVault\settings.json` |
| Backups | `Documents\UI Vault Backups` by default. You can change it on the Back up tab. |

## License

MIT. See [LICENSE](LICENSE).

UI Vault is a fan-made tool and isn't affiliated with or endorsed by Blizzard Entertainment. World of Warcraft is a trademark of Blizzard Entertainment, Inc.
