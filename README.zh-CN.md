# ![DComEasy — Windows OPC DA / DCOM 配置与诊断](docs/assets/readme/banner-zh-CN.svg)

<p align="center">
  <a href="README.md">English</a> · <strong>简体中文</strong> · <a href="README.ja.md">日本語</a> · <a href="https://lifangti.chat/dcomeasy/zh.html">官网</a>
</p>

<p align="center">
  <img src="docs/assets/readme/badge-windows.svg" alt="Windows x86" height="28">
  <a href="docs/development/building.md"><img src="docs/assets/readme/badge-dotnet.svg" alt=".NET 10" height="28"></a>
  <a href="LICENSE"><img src="docs/assets/readme/badge-license.svg" alt="MIT" height="28"></a>
</p>

DComEasy 是一款用于 OPC DA 连接诊断与 DCOM 配置的开源 Windows 桌面工具。你可以检查本机权限和 RPC 通信、浏览 OPC 服务器、监测点位数据，并在应用配置前预览变更。

[**版本下载**](https://github.com/Todayos/DComEasy/releases) · [使用指南](docs/usage.md) · [架构](#架构与技术栈) · [从源码构建](docs/development/building.md) · [问题反馈](https://github.com/Todayos/DComEasy/issues)

## 操作演示

从本机诊断、配置模板到连接测试，再查看实时趋势和采样明细。演示使用模拟 OPC DA 服务器和示例数据。

<p align="center">
  <img src="docs/assets/readme/quick-start-zh-CN.gif" alt="DComEasy 配置诊断、OPC DA 连接测试、监测任务与趋势图" width="960">
</p>

## 核心功能

| 功能 | 用途 |
|---|---|
| <img src="docs/assets/readme/icon-diagnosis.svg" width="20" height="20" alt=""> **配置诊断** | 检查 DCOM 权限、身份验证级别、协议和 OPC 服务，导出 PDF 或 HTML 报告。 |
| <img src="docs/assets/readme/icon-users.svg" width="20" height="20" alt=""> **OPC 用户** | 验证或创建本地账号，保留已有账号的密码。 |
| <img src="docs/assets/readme/icon-settings.svg" width="20" height="20" alt=""> **配置与模板** | 预览权限和协议变更，用 JSON 模板在多台电脑间复用配置。 |
| <img src="docs/assets/readme/icon-components.svg" width="20" height="20" alt=""> **环境修复** | 按需修复 OPC 组件、OPCEnum 服务和自动化 DLL。 |
| <img src="docs/assets/readme/icon-connection.svg" width="20" height="20" alt=""> **网络与连接** | 检查 TCP 135 和 RPC 动态端口，管理本机防火墙规则，发现服务器并查看连接历史。 |
| <img src="docs/assets/readme/icon-report.svg" width="20" height="20" alt=""> **监测与趋势** | 按 ItemID 查找点位，查看质量和时间戳，按 1～3600 秒间隔采样，导出 CSV 或按阈值归档事件。 |
| <img src="docs/assets/readme/icon-language.svg" width="20" height="20" alt=""> **界面语言** | 默认使用英文，可在侧栏切换为简体中文。 |

## 安装

需要支持 x86 应用的 Windows 桌面环境。离线安装包内置 .NET 运行时。请以管理员身份运行安装包和 DComEasy。

从[发布页](https://github.com/Todayos/DComEasy/releases)选择版本，下载安装包并核对该版本的 SHA-256。也可以[从源码构建](#从源码构建)。

## 快速开始

首次启动默认使用英文。点击左侧栏底部的 **English**，选择 **中文**。程序会记住你的选择。

**检查本机**　在 **配置诊断** 中点击 **开始诊断**。诊断过程只读取当前配置。需要修复时，在 **执行配置** 中选择修复项，点击 **预览变更**，核对后再执行。

**读取点位**　准备好可访问的 OPC DA 服务器和有效的 OPC 账号。

1. 在 **执行配置 → OPC 用户凭据** 中填写账号和密码，在密码框按 Enter 验证。
2. 打开 **连接测试**，填写主机，选择服务器或输入 ProgID / CLSID，点击 **测试连接**。
3. 展开服务器节点，右键点击点位，选择 **添加到监控**。在监控列表中选择 **读取一次**，查看数值、质量和时间戳。

## 离线使用与凭据安全

安装和运行无需互联网。远程诊断和连接测试仍需要访问目标主机。验证通过的凭据由 Windows 凭据管理器保存，连接历史不记录密码。公开分享日志或报告前，请移除主机名、账号、IP 地址和生产数据。

> **配置模板是明文文件。** `.dc` 使用 JSON，默认保存用户名并省略密码。勾选“本次导出包含 OPC 密码”后，任何能读取文件的人都能看到密码。请勿将含密码的模板提交到仓库或上传至 Issue。

## 架构与技术栈

DComEasy 是用 **C# 14 和 .NET 10** 开发的 **Windows x86** 桌面应用，发布包自带运行时。界面和业务逻辑都在本机运行，无需单独部署 Web 服务或数据库服务器。

| 分层与源码 | 技术栈与职责 |
|---|---|
| **桌面界面**<br>[DComEasy.App](src/DComEasy.App) | 使用 Windows Forms（WinForms）构建界面并绘制趋势图。`MainFormPresenter` 处理用户操作，PDFsharp 用于导出报告。 |
| **核心逻辑**<br>[DComEasy.Core](src/DComEasy.Core) | 生成配置变更计划，用 System.Text.Json 读写配置模板，调度采样并判断是否触发阈值事件。 |
| **Windows 集成**<br>[DComEasy.Windows](src/DComEasy.Windows) | 通过 Win32 和 COM 管理 DCOM 权限、系统凭据和防火墙规则，通过命名管道与 OPC 子进程通信。 |

发现服务器、测试连接或采样时，DComEasy 使用配置的 OPC 账号启动[子进程](src/DComEasy.App/Program.cs)。可从 [CompositionRoot.cs](src/DComEasy.App/CompositionRoot.cs) 查看三个项目如何协作。

```mermaid
flowchart TB
    Main["WinForms 主进程"] -->|Windows API| OS["本机 Windows 设置"]
    Main <-->|命名管道| Worker["OPC 子进程"]
    Worker <-->|COM| Local["本机 OPC DA 服务器"]
    Worker <-->|DCOM| Remote["远程 OPC DA 服务器"]
    classDef client fill:#eaf2ff,stroke:#2563eb,color:#173c76
    classDef server fill:#e9f7ef,stroke:#32845c,color:#185236
    class Main,Worker client
    class Local,Remote server
```

## 从源码构建

在 Windows 上安装 Git 和 .NET 10 SDK，打开 PowerShell 并运行以下命令。

```powershell
git clone https://github.com/Todayos/DComEasy.git
Set-Location DComEasy
dotnet build DComEasy.sln -c Release
dotnet test DComEasy.sln -c Release --no-build
```

构建产物位于 `src/DComEasy.App/bin/Release/net10.0-windows/win-x86/DComEasy.exe`。发布和界面回归步骤见[构建与测试](docs/development/building.md)。

## 文档

[使用指南](docs/usage.md) · [双机配置](docs/client-server.md) · [常见问题](docs/faq.md) · [Windows 验证清单](docs/testing/windows-integration-checklist.md) · [多语言维护](docs/development/localization.md)

## 参与贡献

[搜索已有问题](https://github.com/Todayos/DComEasy/issues) · [报告问题](https://github.com/Todayos/DComEasy/issues/new?template=bug_report.yml) · [建议功能](https://github.com/Todayos/DComEasy/issues/new?template=feature_request.yml)

欢迎提交代码、文档和翻译。提交 Pull Request 时请说明改动原因和验证步骤。报告问题时请附上 Windows 和 DComEasy 版本、复现步骤及脱敏后的错误信息。疑似漏洞请按[安全策略](SECURITY.md#简体中文)私下报告。

## 历史版本

旧版沿用发布时随附的许可条款。 DComEasy 3.0 使用 JSON 配置模板。旧版加密 `.dc` 文件无法直接导入，请重新设置并导出新模板。

[历史发布仓库](https://github.com/Todayos/DComEasy-Releases/releases) · [v2.1.2 发布页](https://github.com/Todayos/DComEasy-Releases/releases/tag/v2.1.2) · [DComEasy-Setup-v2.1.2.exe](https://github.com/Todayos/DComEasy-Releases/releases/download/v2.1.2/DComEasy-Setup-v2.1.2.exe) · [发布说明](docs/releases/RELEASE_NOTES-v2.1.2.en.md) · [全部历史说明](docs/releases/)

## 许可与第三方组件

DComEasy 自有源码采用 [MIT 许可证](LICENSE)。第三方组件各自适用其许可条款。详见 [DLL 来源记录](dlls/README.md)和 [OPC Core Components 许可](redistributables/LICENSE.md)。`OPCDAAuto.dll` 的再分发许可尚未核实，[版权说明](dlls/OPCDAAuto.NOTICE.txt)不授予分发权。
