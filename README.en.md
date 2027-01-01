![DComEasy — Windows OPC DA / DCOM configuration and diagnostics](docs/assets/readme/banner-en.svg)

<p align="center">
  <a href="README.md">简体中文</a> · <strong>English</strong> · <a href="README.ja.md">日本語</a> · <a href="https://lifangti.chat/dcomeasy/">Website</a> · <a href="LICENSE">MIT License</a>
</p>

<p align="center">
  <img src="docs/assets/readme/badge-windows.svg" alt="Windows x86" height="28">
  <a href="docs/development/building.en.md"><img src="docs/assets/readme/badge-dotnet.svg" alt=".NET 10" height="28"></a>
  <a href="LICENSE"><img src="docs/assets/readme/badge-license.svg" alt="MIT" height="28"></a>
</p>

**DComEasy diagnoses and configures OPC DA and DCOM on Windows.** If a server is missing, a connection is denied, or a tag has no value, check local permissions and services, test RPC ports, then connect to verify the readings.

**DComEasy 3.0** is the next release, in development on `main`. DComEasy’s own code is available under the [MIT License](LICENSE). All features are free and require no activation. You can build from source before the installer is available.

[**Download for Windows**](https://github.com/Todayos/DComEasy/releases/latest) · [Releases](https://github.com/Todayos/DComEasy/releases) · [User guide](docs/usage.en.md) · [Build from source](docs/development/building.en.md)

## Quick start

1. **Install and launch.** Download the complete offline installer and compare its SHA-256 checksum with the one on the release page. Run both the installer and DComEasy as administrator.
2. **Inspect this PC.** Select **Diagnostics → Start diagnosis** for a read-only check. To fix an issue, select the repairs in **Configuration** and review **Preview changes** before applying them.
3. **Test the connection.** You can skip step 2 for a connection test. Enter credentials under **Configuration → OPC Credentials** and press Enter in the password field. In **Connection**, enter the host, browse for a server or enter a ProgID or CLSID, then test the connection.
4. **Verify a reading.** Expand the connected server, right-click a tag to add it to monitoring, then read it once from the monitoring list.

## Demo

This earlier recording uses simulated data to demonstrate diagnostics, connection testing and temperature trends for three tags. The open-source version skips the activation step shown here.

<p align="center">
  <img src="docs/assets/readme/quick-start-en-US.gif" alt="DComEasy demo showing the server discovery service check, dynamic port tests, and three temperature tags grouped by sample time" width="960">
</p>

## Features

| Feature | What you can do |
|---|---|
| <img src="docs/assets/readme/icon-diagnosis.svg" width="20" height="20" alt=""> **Diagnostics** | Inspect DCOM permissions, authentication levels, protocols and OPC services. Export PDF or HTML reports. |
| <img src="docs/assets/readme/icon-users.svg" width="20" height="20" alt=""> **OPC accounts** | Verify or create local accounts without resetting existing passwords. |
| <img src="docs/assets/readme/icon-settings.svg" width="20" height="20" alt=""> **Configuration** | Preview changes to permissions and protocols. Reuse JSON templates across PCs. |
| <img src="docs/assets/readme/icon-components.svg" width="20" height="20" alt=""> **Repairs** | Repair OPC components, the OPCEnum service and automation DLLs individually. |
| <img src="docs/assets/readme/icon-connection.svg" width="20" height="20" alt=""> **Connectivity** | Check TCP 135 and dynamic RPC ports, manage local firewall rules, discover servers and review connection history. |
| <img src="docs/assets/readme/icon-report.svg" width="20" height="20" alt=""> **Monitoring** | Find tags by ItemID, inspect quality and timestamps, set sampling intervals from 1 to 3,600 seconds, export CSV and archive threshold events. |
| <img src="docs/assets/readme/icon-language.svg" width="20" height="20" alt=""> **Interface** | Switch between Simplified Chinese and English. |

## Requirements

Use a Windows desktop that supports x86 applications and an administrator account. The offline installer includes the .NET runtime. Connection tests require a reachable OPC DA server and valid OPC credentials.

## Offline use and credentials

Installation and operation require no internet access. Remote checks still need network access to the target host. Windows Credential Manager stores validated credentials. Connection history omits passwords. Redact hostnames, account names, IP addresses and production data before sharing logs or reports.

> **Upgrading to 3.0?** Recreate your settings in the new version and export a fresh template. Version 3.0 cannot import older encrypted `.dc` files.

> **Templates are plaintext.** A `.dc` file contains JSON with the username and no password by default. If you include the OPC password for an export, anyone who can read the file can see it. Keep these files out of commits and issues.

## Build from source

Install the .NET 10 SDK on Windows and run these commands in PowerShell from the repository root.

```powershell
dotnet build DComEasy.sln -c Release
dotnet test DComEasy.sln -c Release --no-build
```

Find the app in `src/DComEasy.App/bin/Release/net10.0-windows/win-x86/`. See [Building and testing](docs/development/building.en.md) for publishing and UI tests.

## Documentation

[User guide](docs/usage.en.md) · [Client and server setup](docs/client-server.en.md) · [FAQ](docs/faq.en.md) · [Windows checklist (Chinese)](docs/testing/windows-integration-checklist.md) · [Localization (Chinese)](docs/development/localization.md)

## Contributing

[Search issues](https://github.com/Todayos/DComEasy/issues) · [Report a bug](https://github.com/Todayos/DComEasy/issues/new?template=bug_report.yml) · [Request a feature](https://github.com/Todayos/DComEasy/issues/new?template=feature_request.yml)

Code, documentation and translations are welcome. Explain the change and how you tested it in your pull request. For bugs, include Windows and DComEasy versions, steps to reproduce and redacted errors. [Report suspected vulnerabilities privately](SECURITY.md#english).

## License and third-party components

The [MIT License](LICENSE) covers DComEasy’s own code. Third-party components have separate terms. See the [DLL notes](dlls/README.md) and [OPC Core Components license](redistributables/LICENSE.md). Redistribution rights for `OPCDAAuto.dll` remain unverified. Its [copyright notice](dlls/OPCDAAuto.NOTICE.txt) grants no rights.

## Earlier releases

Earlier versions retain the terms shipped with them.

[Release archive](https://github.com/Todayos/DComEasy-Releases/releases) · [v2.1.2 release](https://github.com/Todayos/DComEasy-Releases/releases/tag/v2.1.2) · [DComEasy-Setup-v2.1.2.exe](https://github.com/Todayos/DComEasy-Releases/releases/download/v2.1.2/DComEasy-Setup-v2.1.2.exe) · [Release notes](docs/releases/RELEASE_NOTES-v2.1.2.en.md) · [All past notes](docs/releases/)
