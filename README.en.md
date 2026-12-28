# Altıgeçit Lite

[![Tests](https://github.com/Kaan-Mert/AltigecitLite/actions/workflows/windows.yml/badge.svg?branch=main)](https://github.com/Kaan-Mert/AltigecitLite/actions/workflows/windows.yml)
[![License MIT](https://img.shields.io/badge/license-MIT-105948)](LICENSE)
![.NET 10](https://img.shields.io/badge/.NET-10-512bd4)

[Türkçe](README.md)

Unless ECH is used, the first message of an HTTPS connection carries the site name in plain text. Some networks use deep packet inspection (DPI) to read that name and drop the connection. Altıgeçit Lite is a small Windows app that splits this first message for the sites you choose. It does not decrypt traffic and needs no certificate, driver or administrator access.

<p align="center">
  <a href="https://github.com/Kaan-Mert/AltigecitLite/releases/latest"><img src="docs/download.svg" width="340" alt="Download Altıgeçit Lite. Windows 11, 64-bit, ZIP"></a>
</p>

<p align="center">
  <img src="docs/demo-en.webp" width="510" alt="Altıgeçit Lite window changing from day to night and back">
</p>

## Download and install

Built for and tested on Windows 11 (64-bit).

1. Press **Download** above. On the page that opens, click the download link at the top, or the file whose name ends with `win-x64.zip` under **Assets**.
2. Right-click the ZIP and choose **Extract All**. Open `AltigecitLite.exe` in the extracted folder and press **Install**.
3. Open Discord or your browser as usual.

**The built-in list only contains Discord addresses.** For another site, press **Edit site list**, add its domain, then restart Lite.

| If you see this | Do this |
| --- | --- |
| Windows asks for “.NET” | Download and install [.NET 10 Desktop Runtime x64](https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x64.exe) from Microsoft, then open Lite again. |
| “Windows protected your PC” | The app is not digitally signed yet, so Windows may warn you. First check that you downloaded it from this page and that [its hash matches](SECURITY.md#verify-your-download). If you are sure, choose **More info → Run anyway**. If not, do not run it. |
| Discord is stuck on its update screen | Press **Open Discord** in the Lite window. |

“Download ZIP” under the green **Code** button downloads the source code, not the app. All versions are on the [Releases](https://github.com/Kaan-Mert/AltigecitLite/releases) page.

## Using Lite

- **Minimize:** Lite keeps running in the tray. **Close:** Lite exits and restores your previous Windows proxy setting.
- **Edit site list:** Enter one domain per line, save, then restart Lite. Subdomains are included. A single `*` matches every eligible domain.
- **Auto-detect Discord:** Restarts a newly opened Discord with Lite’s settings when needed. You can turn it off if you only use a browser.
- **Sun and moon:** Switch between day and night. The **English / Türkçe** button changes the language.
- **If something does not open:** **Details → Errors** shows the reason. **Connection help** guides you through the checks. If that does not solve it, [write here](https://github.com/Kaan-Mert/AltigecitLite/issues).

**Update:** Close Lite, extract the new ZIP, open `AltigecitLite.exe` and press **Update**. It installs over the old version and keeps your settings. **Uninstall:** Settings → Apps → Installed apps → Altıgeçit Lite. If you edited the list, back up `%LOCALAPPDATA%\Programs\AltigecitLite\siteler-lite.txt` first.

## How it works

```mermaid
flowchart LR
    A[Browser] --> P{Windows PAC}
    P -->|Listed sites| L["Lite · 127.0.0.1"]
    P -->|Other sites| D[Direct connection]
    C[Discord updater] -->|Per-process setting| L
    L -->|First message is split| S[Destination server]
```

- **Works at the TLS layer.** The first message is split at TLS record or TCP segment level. Four methods are tried in order and the working one is remembered. Listed domains are resolved over encrypted DNS.
- **Restores your settings.** The previous proxy setting is protected with Windows DPAPI. After a forced exit, the next launch tries to recover it.
- **Installation can roll back.** If a new version crashes on startup, setup tries to restore the previous files, shortcuts and registry entries. It tells you if anything could not be restored.
- **Tries not to interrupt calls.** If Discord shows signs of a voice call (an open UDP socket), it is not restarted automatically.
- **More than 500 automated checks.** They use local TLS servers, a fake registry, temporary processes and a separate Windows desktop.
- **No external packages.** The single executable stays below 1 MB, not counting the .NET runtime. This is enforced on every build.

**Limits:** Lite is not a VPN and does not hide your IP address. Discord voice does not pass through it. Results depend on your network. Not tested yet: Discord running as administrator, the new Phoenix client, other internet providers and a clean PC without .NET.

## Build and test

You need Windows x64, the .NET SDK version in [global.json](global.json), PowerShell 7, Python 3.13 and OpenSSL.

```powershell
pwsh -NoProfile -File ./surum-uret.ps1 -SadeceTest
```

Code, comments and the detailed documents are in Turkish: [technical notes](docs/TEKNIK.md) · [security and privacy](SECURITY.md) · [contributing](CONTRIBUTING.md) · [changelog](CHANGELOG.md)

## Disclaimer

Altıgeçit Lite is free, open-source software developed for network research, privacy and education. It is provided as is, without any warranty, under the [MIT license](LICENSE). Users are responsible for how they use it, including compliance with local laws and the rules of the network they are on.

This is an independent project. It is not affiliated with or endorsed by Discord Inc. Discord is a trademark of its owner.

[MIT](LICENSE) © 2026 Kaan-Mert

<sub>Claude, Codex and Gemini were used as development tools.</sub>
