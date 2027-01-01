# 构建与测试

[项目首页](../../README.zh-CN.md) · 简体中文 | [English](building.en.md) · [License](../../LICENSE)

本页介绍如何从源码构建和测试 DComEasy。最终使用者只需运行离线安装包，不需要安装 SDK。

## 开发环境

- 在 Windows 上构建并测试应用。
- .NET 10 SDK。
- 制作安装 EXE 时需要 Bash 和 NSIS 3 的 `makensis` 编译器（仅开发机需要）。
- 完整的项目源码及发布依赖；组件路径和复制规则见 [应用工程](../../src/DComEasy.App/DComEasy.App.csproj)。

以下命令均在仓库根目录运行。

## 首次测试

在 Windows 上安装 .NET 10 SDK，进入仓库根目录运行以下命令。构建和使用均无需激活。

```powershell
dotnet build DComEasy.sln -c Release
dotnet test DComEasy.sln -c Release --no-build
.\src\DComEasy.App\bin\Release\net10.0-windows\win-x86\DComEasy.exe
```

启动应用时需要管理员权限。建议先在隔离测试机验证启动和只读诊断。组件说明见 [OPC DLL 来源和许可说明](../../dlls/README.md)。

## 版本管理

DComEasy 3.0 的首个版本号为 `3.0.0`，对应安装包 `DComEasy-Setup-v3.0.0.exe`。

产品版本在根目录 `Directory.Build.props` 的 `VersionPrefix` 中统一维护，格式为“主版本.次版本.修订号”：不兼容变更升级主版本，兼容的新功能升级次版本，修复升级修订号。普通构建不会自动增加版本号；发布前显式更新并随源码记录。

预发布版本通过 `VersionSuffix` 指定，例如：

```powershell
dotnet build DComEasy.sln -c Release -p:VersionSuffix=rc.1
```

此时产品版本为 `3.0.0-rc.1`；正式发布不传入后缀。发布脚本默认读取同一配置，无需另外修改界面或报告中的版本号。必要时可使用 `-p:VersionPrefix=1.2.3` 临时覆盖构建版本。

.NET SDK 将版本写入程序集及文件元数据。界面与报告通过 `AppVersion` 读取应用自身的 `AssemblyInformationalVersion`，保留预发布后缀，省略 `+` 后的构建元数据（如提交哈希）；读取不到时才回退到程序集数字版本。左下角第一行显示 `v3.0.0`，第二行显示“程序”及实际进程位数，版本号与架构分别表达。

## 发布 Windows 文件夹

```powershell
powershell -ExecutionPolicy Bypass -File scripts\publish-win-x86.ps1
```

发布脚本会先还原一次依赖，再运行解决方案测试、生成发布物，并检查组件校验值、语言资源和必要的许可文件。打包流程关闭需要访问联网漏洞数据的 NuGet Audit；在网络通畅的开发或 CI 环境中，可另外运行 `dotnet restore DComEasy.sln -p:NuGetAudit=true` 检查依赖公告。首次构建仍需下载未缓存的 NuGet 包和 Windows x86 运行时包。

输出目录为 `artifacts\DComEasy-win-x86\`。发布物为 **win-x86、自包含、非单文件**，包含 EXE、.NET 运行时、OPC 组件和许可声明；这是安装器的输入，不再推荐作为客户交付方式。

重复发布会删除并重建该输出目录。不要将需要保留的手工文件放在其中。

## 制作离线安装 EXE

在 Windows 上安装 Git for Windows 和 NSIS 3。将 `makensis.exe` 加入 PATH，或将 `DCOMEASY_MAKENSIS` 设为相对于仓库根目录的编译器路径，例如 `.\tools\nsis\makensis.exe`。从仓库根目录运行以下命令。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build-installer.ps1
```

脚本调用 `publish-win-x86.ps1` 还原依赖、运行测试并发布。生成安装清单时会检查必需文件，拒绝调试符号、私钥、环境文件和日志。NSIS 编译完成后输出 `artifacts/DComEasy-Setup-v3.0.0.exe` 及同名的 `.exe.sha256` 校验文件。版本取自应用程序。首次构建可能需要联网下载依赖，目标机可离线安装。OPC Core Components 由客户端按需安装或修复。

首次安装默认使用安装包所在目录下的 `DComEasy` 目录，也允许选择其他空目录；应选择所有相关账号都能读取和执行的本机目录。安装器创建所有用户可见的桌面和开始菜单快捷方式与卸载入口；若同名快捷方式已被其他文件占用，安装器会使用带编号的名称。软件仍需管理员身份启动。再次运行新版安装器时，若登记目录及卸载器完整，安装器仍显示目录页并默认填入已登记目录；保留原目录会覆盖升级，选择其他空目录则在新目录安装最新版、更新安装登记及安装器管理的快捷方式，旧目录中的已登记卸载器改名为 `Uninstall.exe.disabled`，其余文件保留。升级前必须关闭程序。卸载时默认勾选“保留用户数据”，保留日志、备份和连接历史。单独安装的 OPC 组件不会被卸载。不要从旧的 Downloads 解压副本继续运行软件。

若安装登记存在但卸载器或整个安装目录丢失，安装器会提示此前安装路径并显示目录选择页：选原路径则就地修复，选其他空目录则安装到新路径并更新登记及安装器创建的快捷方式。旧目录即使有其他文件也不强制使用，文件不会自动删除或搬迁；已有完整安装直接在登记目录覆盖升级。目录页的“所需空间”按发布文件的解压后大小，加 1 MiB 卸载器与快捷方式预留量估算。

桌面快捷方式使用所有用户桌面；安装器记录新建快捷方式的时间戳与文件大小，卸载时仅删除特征仍一致的文件。安装后被替换或修改的同名快捷方式会保留。

## 自动化测试

运行解决方案测试：

```powershell
dotnet test DComEasy.sln -c Release
```

运行 Windows 界面回归：

```powershell
powershell -ExecutionPolicy Bypass -File scripts\test-ui.ps1
```

界面回归启动真实 WinForms 界面，通过替身服务验证交互，不修改本机 DCOM 或连接真实 OPC 服务器。真实环境验证步骤见 [Windows 验证清单](../testing/windows-integration-checklist.md)，不要将手工集成检查视为已经由单元测试覆盖。

## 文档与语言资源

- [使用指南](../usage.md)：产品操作及部署行为。
- [多语言维护](localization.md)：翻译资源与新增语言。
- [MIT 许可证](../../LICENSE)适用于 DComEasy 自有源码。
