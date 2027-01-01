# 安装与卸载界面

`Theme.nsh` 统一安装与卸载向导的配色和字体。
`UninstallOptions.nsh` 提供卸载确认页，不再显示安装目录框。

安装器和卸载器均内置 Noto Sans SC 衍生的常规体、粗体，启动时以
`FR_PRIVATE` 加载，不向系统安装字体，也不要求宿主电脑预装中文字体。
应用使用相同字体文件，分别向 GDI 与 GDI+ 注册，原生输入框和自绘表格
均不依赖系统字体；GDI+ 两个字重分开加载，避免使用合成粗体。
应用正文仍是 9.25pt，NSIS 对话框按整数点尺寸使用 9pt。
OPC 组件许可和版权说明、字体许可文件及中英文资源、运行时均属于强制打包范围，缺失会中止打包。

脚本中的确认、错误和完成提示使用 `Dialogs.nsh` 与原生
`native/DComEasyDialogs.dll`，不调用系统 MessageBox。正文是可选择的
只读文本框，支持 Ctrl+C、右键复制所选内容和“复制全部”；超长消息
在屏幕内滚动。正文、按钮与自绘右键菜单都使用已加载的私有字体。
目录输入框的右键菜单也使用同一字体，并保留撤销、剪切、复制、粘贴、
删除与全选，删除仍可撤销。弹窗沿用蓝白配色，卸载确认默认“否”，
Esc、关闭按钮也返回“否”；只有明确选择“是”才进入卸载。
静默模式不弹窗，保持原有返回码。当前向导没有启用 MUI 取消确认。

辅助 DLL 是 32 位 Win32，静态链接 C++ 运行库，只依赖 Windows 的
User32、GDI32、Comctl32 与 Kernel32；目标电脑无需安装新运行时。
源码及导出表与预编译 DLL 同在 `native/`。修改源码后，用安装了
Visual Studio C++ x86 工具链的 Windows 执行
`powershell -NoProfile -File scripts/installer/native/build.ps1 -Test` 重建，
或在 WSL 执行 `bash tests/installer-dialog.sh`。编译和测试使用 Windows 临时目录下的 `DComEasy.InstallerDialogs`。测试不显示
窗口，不改用户剪贴板，也不执行正式安装或卸载；保留两张离屏 PNG
供复核，清理编译及测试可执行产物。自绘菜单子类需要在控件存续期间
保留 DLL，加载后由 Windows 在进程退出时释放。

Windows 权限提升、系统目录选择器，以及 NSIS 在脚本启动前的包校验
等操作系统／引擎界面仍由其宿主管理，不经过脚本自定义弹窗。

首次安装默认使用安装包所在目录下的 `DComEasy` 子文件夹，仍可通过
“浏览”选择其他位置。目标目录须为空且可写；不会覆盖已有文件。
换目录升级时，安装器会把原目录中已登记的卸载器改名为 `Uninstall.exe.disabled`，保留其他文件。
如果无法确认原卸载器的登记信息或备份文件已存在，安装器会中止换目录升级。
卸载器启动时和执行卸载前都会核对安装登记，目录不一致时中止卸载。

安装完成页默认勾选“打开 DComEasy”。点击“完成”后启动已安装程序；
取消勾选则只关闭向导。静默安装不会经过完成页，也不会自动启动程序。

卸载只提供“保留激活信息及用户数据”一个复选框，默认勾选。
取消勾选后，点击“卸载”即清理下述数据，不再要求二次勾选确认。
页面说明删除不可恢复。静默卸载始终保留数据。

选择清理时，`UserData.nsh` 仅处理以下程序数据：

- 本机 32 位注册表视图下的 `HKLM\SOFTWARE\DComEasy\Licensing`。
- 当前运行卸载程序账户的 `%LOCALAPPDATA%\DComEasy` 中的语言、关闭行为、
  日志面板偏好和连接历史，以及该账户的 `DComEasy/OPCUser` 凭据。
- `%ProgramData%\DComEasy` 中程序生成的日志和配置备份。

其他 Windows 账户的数据、非程序生成的文件、用户导出的文件均不扫描清除。
不会删除 Windows 用户、撤销 DCOM/防火墙配置或卸载共享 OPC 运行时。
使用其他管理员身份运行时，“当前账户”指该管理员账户。
清理失败会中止卸载；已经删除的数据无法回滚。

验证：`bash tests/installer-payload.sh` 编译安装器；
`bash tests/installer-font.sh` 静默验证安装／卸载向导的私有字体加载；
`bash tests/installer-dialog.sh` 验证弹窗字体、长消息、复制、默认按钮、
目录编辑撤销及安装／卸载两种静默宏路径；
`bash tests/installer-user-data.sh` 在 Windows 临时目录和专用 HKCU 测试键中
静默验证保留、清理、重复清理与文件占用失败，不操作正式授权数据。
