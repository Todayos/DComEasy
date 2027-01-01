# ![DComEasy — Windows OPC DA / DCOM configuration and diagnostics](docs/assets/readme/banner-en.svg)

<p align="center">
  <strong>English</strong> · <a href="README.zh-CN.md">简体中文</a> · <a href="README.ja.md">日本語</a> · <a href="https://lifangti.chat/dcomeasy/">Website</a>
</p>

<p align="center">
  <img src="docs/assets/readme/badge-windows.svg" alt="Windows x86" height="28">
  <a href="docs/development/building.en.md"><img src="docs/assets/readme/badge-dotnet.svg" alt=".NET 10" height="28"></a>
  <a href="LICENSE"><img src="docs/assets/readme/badge-license.svg" alt="MIT" height="28"></a>
</p>

DComEasy is an open-source Windows application for diagnosing OPC DA connections and configuring DCOM. Check permissions and RPC connectivity, browse OPC servers, and monitor live tag values. You can preview configuration changes before applying them.

[**Releases**](https://github.com/Todayos/DComEasy/releases) · [User guide](docs/usage.en.md) · [Architecture](#architecture-and-technology-stack) · [Build from source](docs/development/building.en.md) · [Issues](https://github.com/Todayos/DComEasy/issues)

## Demo

Follow a connection from local diagnostics to live trends and sample history. The recording uses a simulated OPC DA server and synthetic data.

<p align="center">
  <img src="docs/assets/readme/quick-start-en-US.gif" alt="DComEasy diagnostics, OPC DA connection, monitoring and trend chart" width="960">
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
| <img src="docs/assets/readme/icon-language.svg" width="20" height="20" alt=""> **Interface** | English by default. Switch to Simplified Chinese in the sidebar. |

## Installation

DComEasy runs on Windows desktops that support x86 applications. Run the installer and the application as administrator. The offline installer includes the .NET runtime.

Choose a version on [Releases](https://github.com/Todayos/DComEasy/releases), download the setup EXE and verify its SHA-256 against the release notes. For a local build, see [Build from source](#build-from-source).

## Quick start

**Check this PC** — Open **Diagnostics → Start diagnosis**. This check is read-only. To make changes, choose the repairs in **Configuration**, select **Preview changes**, and review the plan before selecting **Apply**.

**Read a tag** — You need a reachable OPC DA server and valid credentials.

1. Under **Configuration → OPC Credentials**, enter the account details and press Enter in the password field.
2. Open **Connection**, enter the host, select a server or type its ProgID or CLSID, then click **Test**.
3. Expand the server tree, right-click a tag and choose **Add to monitoring**. In the monitoring list, choose **Read once** to check the value, quality and timestamp.

## Offline use and credentials

Installation and operation require no internet access. Remote checks still need network access to the target host. Windows Credential Manager stores validated credentials. Connection history omits passwords. Redact hostnames, account names, IP addresses and production data before sharing logs or reports.

> **Templates are plaintext.** A `.dc` file contains JSON with the username and no password by default. If you include the OPC password for an export, anyone who can read the file can see it. Keep these files out of commits and issues.

## Architecture and technology stack

DComEasy is a self-contained **Windows x86** desktop application built with **C# 14 and .NET 10**. The UI and business logic run on the client PC. No separate web service or database server is required.

| Layer and source | Technology and responsibilities |
|---|---|
| **Desktop UI**<br>[DComEasy.App](src/DComEasy.App) | Windows Forms (WinForms) provides the UI. `MainFormPresenter` handles user actions. The app draws trend charts and uses PDFsharp to export reports. |
| **Core logic**<br>[DComEasy.Core](src/DComEasy.Core) | Plans configuration changes, reads and writes templates with System.Text.Json, schedules sampling and evaluates thresholds. |
| **Windows integration**<br>[DComEasy.Windows](src/DComEasy.Windows) | Uses Win32 and COM to manage DCOM permissions, credentials and firewall rules. Communicates with OPC workers over named pipes. |

DComEasy starts [worker processes](src/DComEasy.App/Program.cs) under the configured OPC account to discover servers, test connections and collect samples. [CompositionRoot.cs](src/DComEasy.App/CompositionRoot.cs) shows how the three projects fit together.

```mermaid
flowchart TB
    Main["WinForms main process"] -->|Windows API| OS["Local Windows settings"]
    Main <-->|Named pipes| Worker["OPC workers"]
    Worker <-->|COM| Local["Local OPC DA server"]
    Worker <-->|DCOM| Remote["Remote OPC DA server"]
    classDef client fill:#eaf2ff,stroke:#2563eb,color:#173c76
    classDef server fill:#e9f7ef,stroke:#32845c,color:#185236
    class Main,Worker client
    class Local,Remote server
```

## Build from source

Install Git and the .NET 10 SDK on Windows. In PowerShell, run the following commands.

```powershell
git clone https://github.com/Todayos/DComEasy.git
Set-Location DComEasy
dotnet build DComEasy.sln -c Release
dotnet test DComEasy.sln -c Release --no-build
```

Find the app in `src/DComEasy.App/bin/Release/net10.0-windows/win-x86/DComEasy.exe`. See [Building and testing](docs/development/building.en.md) for publishing and UI tests.

## Documentation

[User guide](docs/usage.en.md) · [Client and server setup](docs/client-server.en.md) · [FAQ](docs/faq.en.md) · [Windows checklist (Chinese)](docs/testing/windows-integration-checklist.md) · [Localization (Chinese)](docs/development/localization.md)

## Contributing

[Search issues](https://github.com/Todayos/DComEasy/issues) · [Report a bug](https://github.com/Todayos/DComEasy/issues/new?template=bug_report.yml) · [Request a feature](https://github.com/Todayos/DComEasy/issues/new?template=feature_request.yml)

Code, documentation and translations are welcome. Explain the change and how you tested it in your pull request. For bugs, include Windows and DComEasy versions, steps to reproduce and redacted errors. [Report suspected vulnerabilities privately](SECURITY.md#english).

## Earlier releases

Earlier versions retain the terms shipped with them. DComEasy 3.0 uses JSON templates. To migrate an encrypted `.dc` file, recreate the settings and export a new template.

[Release archive](https://github.com/Todayos/DComEasy-Releases/releases) · [v2.1.2 release](https://github.com/Todayos/DComEasy-Releases/releases/tag/v2.1.2) · [DComEasy-Setup-v2.1.2.exe](https://github.com/Todayos/DComEasy-Releases/releases/download/v2.1.2/DComEasy-Setup-v2.1.2.exe) · [Release notes](docs/releases/RELEASE_NOTES-v2.1.2.en.md) · [All past notes](docs/releases/)

## License and third-party components

The [MIT License](LICENSE) covers DComEasy’s own code. Third-party components have separate terms. See the [DLL notes](dlls/README.md) and [OPC Core Components license](redistributables/LICENSE.md). Redistribution rights for `OPCDAAuto.dll` remain unverified. Its [copyright notice](dlls/OPCDAAuto.NOTICE.txt) grants no rights.
