# Building and testing

[Project home](../../README.md) · [简体中文](building.md) | English · [License](../../LICENSE)

This guide covers building and testing DComEasy from source. End users run the offline installer and do not need an SDK.

## Development requirements

- Windows for building and testing the application.
- .NET 10 SDK.
- Bash and NSIS 3 `makensis` when building the installer (build machine only).
- The complete source tree and release dependencies. See the [application project](../../src/DComEasy.App/DComEasy.App.csproj) for component paths and copy rules.

Run the following commands from the repository root.

## First test

With the .NET 10 SDK on Windows, run these commands from the repository root. All features are available without activation.

```powershell
dotnet build DComEasy.sln -c Release
dotnet test DComEasy.sln -c Release --no-build
.\src\DComEasy.App\bin\Release\net10.0-windows\win-x86\DComEasy.exe
```

Run the app as administrator. Start with read-only diagnostics on an isolated test machine. See the [OPC DLL notes](../../dlls/README.md) for licensing details.

## Publish a Windows folder

```powershell
powershell -ExecutionPolicy Bypass -File scripts\publish-win-x86.ps1
```

The publish script restores dependencies once, runs solution tests, generates the release output, and checks component hashes, language resources, and required license files. Packaging disables NuGet Audit, which fetches online vulnerability data; run `dotnet restore DComEasy.sln -p:NuGetAudit=true` separately on a connected development or CI machine. A first build still downloads uncached NuGet packages and Windows x86 runtime packs.

Output is written to `artifacts\DComEasy-win-x86\`. It is a **win-x86, self-contained, non-single-file** release containing the executable, .NET runtime, OPC components, and license notices. This folder is the installer input, not the recommended customer delivery format.

Publishing again deletes and recreates that output directory. Do not store manually maintained files there.

## Build the offline setup EXE

Install Git for Windows and NSIS 3 on Windows. Add `makensis.exe` to PATH or set `DCOMEASY_MAKENSIS` to a relative path such as `.\tools\nsis\makensis.exe`. Run this command from the repository root.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build-installer.ps1
```

The script calls `publish-win-x86.ps1` to restore, test and publish the app. It checks required files and rejects debug symbols, private keys, environment files and logs before compiling the installer. The app version determines the output names, `artifacts/DComEasy-Setup-v3.0.0.exe` and its `.exe.sha256` checksum file. The first build may download dependencies. Installation works offline. The app can install or repair OPC Core Components on demand.

On first installation, setup defaults to a `DComEasy` subfolder next to the installer but lets the administrator choose another empty local directory. Choose a location readable and executable by every relevant Windows account. It creates all-users Desktop and Start menu shortcuts plus an uninstall entry. If another file already occupies a shortcut name, setup chooses a numbered name. The application still must be launched as administrator. Running a newer setup over a complete registered installation still shows the directory page after DComEasy is closed. It defaults to the registered directory for an in-place upgrade; selecting another empty directory installs the new version there and updates registration and installer-managed shortcuts. Setup renames the old registered uninstaller to `Uninstall.exe.disabled` and leaves the other files in place. By default, the uninstaller keeps logs, backups and connection history. Separately installed OPC components remain installed. Do not keep launching an old copy extracted under Downloads.

If the registration exists but the uninstaller or the entire installation directory is missing, setup shows the previous path and lets the user choose a directory. Selecting the old path repairs in place; selecting another empty path installs there and updates the registration and installer-created shortcuts. Files left in the old directory do not force that choice and are neither deleted nor moved. A complete installation is upgraded in place in its registered directory. The directory page estimates required space from the uncompressed payload plus a 1 MiB allowance for the generated uninstaller and shortcuts.

The Desktop shortcut uses the all-users Desktop. Setup records its timestamp and size, and uninstall removes it only while those attributes still match. A same-name shortcut replaced or modified later is retained.

## Automated tests

Run solution tests:

```powershell
dotnet test DComEasy.sln -c Release
```

Run Windows UI regressions:

```powershell
powershell -ExecutionPolicy Bypass -File scripts\test-ui.ps1
```

UI regressions launch real WinForms controls with substitute services. They do not change local DCOM settings or connect to a real OPC server. See the [Windows verification checklist](../testing/windows-integration-checklist.md) (Chinese) for real-environment checks; manual integration checks should not be treated as already covered by unit tests.

## Documentation and localization

- [User guide](../usage.en.md): product operation and deployment behavior.
- [Localization maintenance](localization.md) (Chinese): translation resources and additional languages.
- The [MIT License](../../LICENSE) covers the DComEasy source code.

## Product version

The first build in the DComEasy 3.0 series uses version `3.0.0` and installer name `DComEasy-Setup-v3.0.0.exe`.

Maintain `VersionPrefix` in the root `Directory.Build.props`. Use major.minor.patch: major for incompatible changes, minor for compatible features, and patch for fixes. Builds do not increment it automatically; update it explicitly before a release.

For a prerelease, build with `-p:VersionSuffix=rc.1`, producing `3.0.0-rc.1`. Omit the suffix for a stable release. A build can override the base with `-p:VersionPrefix=1.2.3`. Both publishing scripts use the shared configuration by default.

The SDK embeds version metadata. `AppVersion` reads the app assembly's informational version, preserves prerelease labels, and omits metadata after `+` in the UI and reports. Assembly version is a fallback only. The sidebar shows `v3.0.0` on the first line and the actual process bitness below it.
