# 内置中文字体

`ReportSans.ttf`（400）和 `ReportSans-Bold.ttf`（700）由 Noto Sans SC
可变字体生成，按 SIL Open Font License 1.1 随应用分发，完整许可见 `OFL.txt`。
上游：https://github.com/google/fonts/tree/main/ofl/notosanssc

内部家族重命名为 `DComEasy Report Sans`，不是 Windows 系统字体的副本。
常规体同时用于 PDF 导出；界面、安装器和卸载器使用这两个静态字重。
字体文件嵌入应用程序集和安装／卸载程序，不能仅依靠开发机安装字体。
PDF 仅嵌入所用字形，不依赖客户电脑安装中文字体。字体不属于产品自有
授权覆盖的资源；`OFL.txt` 随发布包复制到 `notices/report-font.txt`。

PDFsharp 6.2.4 使用 MIT 许可，原许可随包保留于 `notices/pdfsharp.txt`。
来源：https://github.com/empira/PDFsharp/tree/v6.2.4

生成方式（需要 fonttools，仅开发时使用）：

```sh
python scripts/prepare-report-font.py NotoSansSC.ttf ReportSans.ttf 400
python scripts/prepare-report-font.py NotoSansSC.ttf ReportSans-Bold.ttf 700
```

修改字体后必须运行 `--bundled-font-only` 与 `--font-rendering-only` 界面检查，
包括真实字重轮廓、GDI 原生输入框、GDI+ 表格，以及中英文页面截图。
