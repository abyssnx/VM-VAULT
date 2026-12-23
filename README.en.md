# VM Vault

[![CI](https://github.com/abyssnx/VM-VAULT/actions/workflows/ci.yml/badge.svg)](https://github.com/abyssnx/VM-VAULT/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

[Español](README.md) · **English**

<!-- Screenshots: add them to docs/img/ (demo data only) and link them here. -->

A desktop app for Windows 10/11 (Linux and macOS in progress) that keeps the inventory, documentation and credentials of your lab virtual machines in one place: VMware Workstation, Oracle VirtualBox, Hyper-V, WSL, Docker and Proxmox VE. It runs 100 % locally: no cloud, no telemetry, no accounts.

> The user interface is currently in **Spanish (Spain)**. Other languages may come later.

## Features

- **Encrypted vault**: master password, Argon2id + AES-256-GCM, the whole content encrypted (not just passwords). See [SECURITY.md](SECURITY.md) (in Spanish).
- **Automatic inventory**: VirtualBox (VBoxManage), VMware Workstation (vmrun + `.vmx` files), Hyper-V (PowerShell), WSL and Docker. Each hypervisor is a module you can switch off. CPU, RAM, disks, adapters, MAC, IP (with Guest Additions / VMware Tools) and snapshots.
- **Servers** section for web-managed hosts (Proxmox VE, ESXi, vCenter, firewalls, NAS…) and a **read-only Proxmox VE inventory** through its API, with certificate pinning for self-signed certificates.
- **Machine control**: start, ACPI shutdown, suspend, open in the hypervisor, create and restore snapshots.
- **Manual machines** for physical hosts or unsupported hypervisors.
- **Credentials per machine**: user, password, domain, account type, service, port, URL, encrypted private notes, expiry, favourites and encrypted password history.
- Copy user/password with **automatic clipboard clearing** (it never clears something you copied afterwards) and exclusion from Windows clipboard history.
- Temporary password reveal, CSPRNG **generator**, local detection of **weak and reused** passwords, and a **vault health report**.
- Categories, tags, favourites, filters, **global search** and a quick palette (Ctrl+K).
- Markdown notes per machine and **lab templates** (AD, pentesting, firewall, malware analysis).
- **Quick connections**: SSH (OpenSSH / Windows Terminal), RDP (mstsc) and web. Passwords are never passed on the command line.
- **Encrypted backups**, manual and scheduled, with integrity checks and safe restore. CSV import with plaintext warnings.
- Manual lock (Ctrl+L), idle lock, lock on Windows session lock.
- Dark and light themes, accent colours, first-run wizard, tray icon, optional autostart.
- Per-user installer (no admin rights) and portable version.

## Downloads

**[⬇ Download the latest release](https://github.com/abyssnx/VM-VAULT/releases/latest)**: open "Assets" on the release page and pick the file for your system.

| System | File | Status |
|---|---|---|
| Windows 10/11 (x64) | `VMVault-Setup-<version>.exe` (installer) | Main platform |
| Windows 10/11 (x64) | `VMVault-<version>-portable-win-x64.zip` (no install) | Stable |
| Linux (x86_64) | `VMVault-<version>-x86_64.AppImage` | In development: the UI works; some integrations are missing (see [ROADMAP](ROADMAP.md)) |
| Linux (x86_64) | `VMVault-<version>-linux-x64.tar.gz` | In development |
| macOS 12+ (Apple Silicon) | `VMVault-<version>-macos-arm64.zip` | Experimental: built by CI, not tested on a real Mac |
| macOS 12+ (Intel) | `VMVault-<version>-macos-x64.zip` | Experimental |

Every package is self-contained: **you don't need to install .NET**. Use `SHA256SUMS.txt` to check your download.

### Unsigned application

The executables are **not signed**: no code signing certificate has been paid for. This means that:

- Windows (SmartScreen) and macOS (Gatekeeper) may show an unknown publisher warning. See below for how to continue.
- The system cannot confirm that the file was published by Abyss or that nobody has modified it.
- Some antivirus products, Windows 11 Smart App Control or company device policies may block them.

Download them only from [this repository's releases](https://github.com/abyssnx/VM-VAULT/releases) and compare the file with `SHA256SUMS.txt`. That check detects downloads damaged or altered in transit, but it does not replace a signature. The missing signature has no effect on the vault's encryption.

## Install

### Windows

**Installer (recommended)**
1. Download `VMVault-Setup-<version>.exe` and run it. If "Windows protected your PC" appears, click **More info → Run anyway**.
2. Follow the wizard (no administrator rights needed).
3. Open VM Vault from the Start menu and create your master password. **If you forget it, the vault cannot be recovered.**

**Portable**
1. Download `VMVault-<version>-portable-win-x64.zip`, right-click → *Properties* → tick **Unblock**.
2. Unzip it anywhere (a USB drive works) and run `VMVault.exe`. Data lives in the `Data` subfolder; delete `portable.flag` to use the standard location.

Updating or uninstalling **never** deletes the vault (`%LOCALAPPDATA%\VMVault`).

### Linux

```bash
chmod +x VMVault-<version>-x86_64.AppImage
./VMVault-<version>-x86_64.AppImage
```
If you get a FUSE error, install `libfuse2` (`libfuse2t64` on recent Ubuntu) or run it with `--appimage-extract-and-run`.

Or with the tarball: `tar -xzf VMVault-<version>-linux-x64.tar.gz && cd VMVault-<version>-linux-x64 && ./VMVault`.

Data is stored in `~/.local/share/VMVault` (mode `0700`). Check downloads with `sha256sum -c SHA256SUMS.txt --ignore-missing`.

### macOS (experimental)

1. Download `macos-arm64` (Apple Silicon) or `macos-x64` (Intel), unzip it and drag **VM Vault.app** to *Applications*.
2. The app is not notarized. The first time, right-click it → **Open** → **Open**. If macOS says it is "damaged", run:
   ```bash
   xattr -dr com.apple.quarantine "/Applications/VM Vault.app"
   ```

On Linux and macOS the vault, credentials, notes, clipboard, backups, idle lock and servers (including Proxmox) work. Not yet: VirtualBox/VMware detection, lock on session lock, autostart and SSH/RDP launching from the app.

## Build from source

```bash
git clone https://github.com/abyssnx/VM-VAULT.git && cd VM-VAULT
dotnet test                              # .NET 10 SDK
dotnet run --project src/VMVault.App
```
On Windows, `.\build.ps1` builds the installer (Inno Setup 6), the portable ZIP and `SHA256SUMS.txt` in `artifacts/`.

## Security

- VM Vault has **not been audited** by a third party.
- It cannot protect you from malware, keyloggers or privileged processes on an unlocked machine.
- Report vulnerabilities **privately** through [GitHub's advisory form](https://github.com/abyssnx/VM-VAULT/security/advisories/new), never in a public issue.

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md). Issues and pull requests in English are welcome.

## License

[MIT](LICENSE) © 2026 Abyss ([abyssnx](https://github.com/abyssnx)). You may use, modify and distribute VM Vault for free; it comes with no warranty. The executables being unsigned does not affect this license.
