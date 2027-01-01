# DLL 来源记录

## gbda_aut.dll

- 2026-09-05 按用户要求改用完整 Graybox 历史包中的 `x86/gbda_aut.dll`。
- 文件版本：`1.0.8.304`；产品版本：`1.1`；架构：x86。
- SHA-256：`fbb3c933bafaaee858aa064e804a6ab1ef4b6e1d474afdc2542b571af2675a5f`。
- 下载来源：https://github.com/brunomsantiago/py_opcda_datalogger/blob/master/graybox_dll/graybox_opc_automation_wrapper.zip
- 此地址为第三方保存的历史包，不是经认证的官方最新版；官方旧下载地址当时返回 404。
- 随包原始说明及许可保留在 `graybox-readme.txt`，发布时复制到 `notices/graybox-readme.txt`。
- 该版本比此前的 `1.2.8.508` 更旧。已通过本机 x86 注册和 COM 对象创建测试，尚未完成真实 OPC 服务器连接、读写及回调兼容性验证。
- 仅替换工程打包资源；不自动替换现有 Windows 系统 DLL。

## OPCDAAuto.dll

本仓库包含原项目使用的 x86 版本 2.02.5.30，文件属性标注为 OPC Foundation。SHA-256 为 `57EDB569C1C2330632FB7D370919EB123CEFDB311F369DD7A45A74C1B73F22B0`。

[版权说明](OPCDAAuto.NOTICE.txt)随包放入 `notices/OPCDAAuto.NOTICE.txt`。该说明不授予分发权。当前未找到适用于此文件的原始授权，不能用 Graybox、OPC Core Components 或本项目的许可代替。对外分发前须核实原始许可，范围包括仓库历史和安装包。
