![DComEasy — Windows OPC DA / DCOM 配置与诊断](docs/assets/readme/banner-zh-CN.svg)

<p align="center">
  <strong>简体中文</strong> · <a href="README.en.md">English</a> · <a href="README.ja.md">日本語</a> · <a href="https://lifangti.chat/dcomeasy/zh.html">官网</a> · <a href="LICENSE">MIT License</a>
</p>

<p align="center">
  <img src="docs/assets/readme/badge-windows.svg" alt="Windows x86" height="28">
  <a href="docs/development/building.md"><img src="docs/assets/readme/badge-dotnet.svg" alt=".NET 10" height="28"></a>
  <a href="LICENSE"><img src="docs/assets/readme/badge-license.svg" alt="MIT" height="28"></a>
</p>

**DComEasy 是 Windows 上的 OPC DA 与 DCOM 诊断和配置工具。** 当客户端找不到服务器、连接被拒绝或点位没有数据时，可以从本机权限和服务查起，检查 RPC 端口，再连接服务器验证读数。

**下一版 · DComEasy 3.0** 正在 `main` 分支开发。项目自有源码采用 [MIT 许可证](LICENSE)，全部功能免费，无需激活。安装包发布前，可从源码构建试用。

[**下载 Windows 版**](https://github.com/Todayos/DComEasy/releases/latest) · [全部发布版本](https://github.com/Todayos/DComEasy/releases) · [使用指南](docs/usage.md) · [从源码构建](docs/development/building.md)

## 快速开始

1. **安装与启动**　下载完整离线安装包，核对对应发布页的 SHA-256。以管理员身份安装，再从开始菜单以管理员身份运行 DComEasy。
2. **检查本机**　在 **配置诊断 → 开始诊断** 查看只读结果。需要修复时，进入 **执行配置**，选择修复项，点 **预览变更** 核对后再确认执行。
3. **测试连接**　如果只需验证连接，可跳过本机诊断。在 **执行配置 → OPC 用户凭据** 输入账号和密码，按 Enter 验证。在 **连接测试** 输入主机，查找服务器或填写 ProgID / CLSID，再点 **测试连接**。
4. **验证读数**　连接成功后展开节点，右键点位选择 **添加到监控**，再在监控列表中选择 **读取一次**。

## 操作演示

旧版演示使用模拟数据，展示从诊断、连接到查看三个温度点位趋势的过程。开源版已移除演示中的离线激活步骤。

<p align="center">
  <img src="docs/assets/readme/quick-start-zh-CN.gif" alt="DComEasy 操作演示，从检查服务器发现服务和动态端口，到监测三个温度点位并按采样时间查看读数" width="960">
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
| <img src="docs/assets/readme/icon-language.svg" width="20" height="20" alt=""> **界面语言** | 可切换简体中文和英文。 |

## 运行要求

需要支持 x86 应用的 Windows 桌面环境和管理员权限。离线安装包内置 .NET 运行时。测试连接还需要可访问的 OPC DA 服务器和有效的 OPC 账号。

## 离线使用与凭据安全

安装和运行无需互联网。远程诊断和连接测试仍需要访问目标主机。验证通过的凭据由 Windows 凭据管理器保存，连接历史不记录密码。公开分享日志或报告前，请移除主机名、账号、IP 地址和生产数据。

> **从旧版升级到 3.0** 时，请在新版中重新设置并导出模板。3.0 无法导入旧版加密的 `.dc` 文件。

> **配置模板是明文文件。** `.dc` 使用 JSON，默认保存用户名并省略密码。勾选“本次导出包含 OPC 密码”后，任何能读取文件的人都能看到密码。请勿将含密码的模板提交到仓库或上传至 Issue。

## 从源码构建

在 Windows 上安装 .NET 10 SDK，在仓库根目录打开 PowerShell，执行以下命令。

```powershell
dotnet build DComEasy.sln -c Release
dotnet test DComEasy.sln -c Release --no-build
```

构建产物位于 `src/DComEasy.App/bin/Release/net10.0-windows/win-x86/`。发布和界面回归步骤见[构建与测试](docs/development/building.md)。

## 文档

[使用指南](docs/usage.md) · [双机配置](docs/client-server.md) · [常见问题](docs/faq.md) · [Windows 验证清单](docs/testing/windows-integration-checklist.md) · [多语言维护](docs/development/localization.md)

## 参与贡献

[搜索已有问题](https://github.com/Todayos/DComEasy/issues) · [报告问题](https://github.com/Todayos/DComEasy/issues/new?template=bug_report.yml) · [建议功能](https://github.com/Todayos/DComEasy/issues/new?template=feature_request.yml)

欢迎提交代码、文档和翻译。提交 Pull Request 时请说明改动原因和验证步骤。报告问题时请附上 Windows 和 DComEasy 版本、复现步骤及脱敏后的错误信息。疑似漏洞请按[安全策略](SECURITY.md#简体中文)私下报告。

## 许可与第三方组件

DComEasy 自有源码采用 [MIT 许可证](LICENSE)。第三方组件各自适用其许可条款。详见 [DLL 来源记录](dlls/README.md)和 [OPC Core Components 许可](redistributables/LICENSE.md)。`OPCDAAuto.dll` 的再分发许可尚未核实，[版权说明](dlls/OPCDAAuto.NOTICE.txt)不授予分发权。

## 历史版本

旧版沿用发布时随附的许可条款。

[历史发布仓库](https://github.com/Todayos/DComEasy-Releases/releases) · [v2.1.2 发布页](https://github.com/Todayos/DComEasy-Releases/releases/tag/v2.1.2) · [DComEasy-Setup-v2.1.2.exe](https://github.com/Todayos/DComEasy-Releases/releases/download/v2.1.2/DComEasy-Setup-v2.1.2.exe) · [发布说明](docs/releases/RELEASE_NOTES-v2.1.2.en.md) · [全部历史说明](docs/releases/)
