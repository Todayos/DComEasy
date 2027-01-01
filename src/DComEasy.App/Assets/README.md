# 应用图标

`AppIcon.ico` 为 DComEasy 原创图标，采用界面主色 `#1677FF` 和白色 DC 标识，包含 16、20、24、32、40、48、64、128、256 像素的透明图层。

图标同时嵌入 EXE 和应用资源，窗口与托盘使用同一套图案，托盘按系统小图标尺寸选择图层。无需在发布目录单独分发 ICO。

在 Windows 上运行 `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/new-app-icon.ps1` 可从脚本中的矢量几何重新生成。可用 `-PreviewPath E:\codex-tmp\DComEasy-icon-preview.png` 输出大小尺寸预览。

构建 UI 测试工程后，可运行 `DComEasy.App.UiTests.exe --icon-only` 验证资源、多尺寸和 EXE／窗口／托盘一致性。
