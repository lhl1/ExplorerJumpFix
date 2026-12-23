# ExplorerJumpFix 技术说明

本工具为 Windows 10 / 11 设计，针对百度网盘右键扩展阻塞文件资源管理器任务栏菜单的问题。在 Windows 10 x64 上完成编译和验证。

## 构建

在仓库根目录打开 Windows PowerShell 或 PowerShell，运行以下命令。

```powershell
.\build.ps1 -Test
```

构建使用本机 .NET Framework 的 C# 编译器和系统程序集，无需下载依赖。去掉 `-Test` 可仅编译。可分发的单文件位于 `out\ExplorerJumpFix.exe`。根目录的 `folder.ico` 和 `out` 下的文件均为构建产物。编译生成的 EXE 未使用发布者证书签名。

## 权限与操作范围

- 工具按启动账户运行，只有点击修复按钮才写入当前账户设置。双击启动、重新检测和 `/check` 均只检测。检测到指定扩展不代表它在每台电脑上都已经造成卡死。
- 检测逻辑在 Repair.cs。程序检查系统原生注册表视图的右键处理程序、CLSID、本地 DLL 文件名和版本资源，不调用第三方 DLL。目标是 `{6D85624F-305A-491D-8848-C1927AA0D790}`。
- 写入范围是 `HKCU\Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked` 下与目标 CLSID 同名的单个字符串值。修复前若该值已经存在，即使是空字符串也会保留。程序在 `%LOCALAPPDATA%\ExplorerJumpFix` 写入唯一的原状态记录。撤销需要注册表中的标记与原状态记录一致，不改动其他值。
- JumpHelper.cs 通过 WMI 核对专用宿主身份。要求相同账户和会话、系统目录下的 rundll32.exe、符合 JumpViewExecuteHelper 的完整命令行、匹配的进程启动时间和连续两次指向目标类的直接 COM 等待。两次检查间隔 1.2 秒。信息不全时跳过结束进程，绝不结束 Explorer。后续激活交由 Windows 处理。
- 等待链解析使用微软文档中的 [GetThreadWaitChain](https://learn.microsoft.com/windows/win32/api/wct/nf-wct-getthreadwaitchain) 和 [WAITCHAIN_NODE_INFO](https://learn.microsoft.com/windows/win32/api/wct/ns-wct-waitchain_node_info)。设置调整后使用 [SHChangeNotify](https://learn.microsoft.com/windows/win32/api/shlobj_core/nf-shlobj_core-shchangenotify) 通知系统。

## 只读命令行检测

```powershell
$p = Start-Process -FilePath '.\out\ExplorerJumpFix.exe' -ArgumentList '/check' -Wait -PassThru -WindowStyle Hidden
$p.ExitCode
```

| 退出码 | 含义 |
| --- | --- |
| 0 | 发现匹配扩展，已有禁用记录 |
| 1 | 发现匹配扩展，尚无禁用记录 |
| 10 | 未检测到可处理的扩展 |
| 20 | 读取失败 |
| 64 | 参数不受支持 |

## 测试范围

Tests.cs 使用临时 HKCU 子项和临时文件验证写入、重复执行、保护既有值与撤销。测试也读取本机扩展状态，核对测试进程自身的 WMI 身份与等待链，并用构造的数据验证目标匹配和拒绝条件。它不会执行结束辅助进程的操作，也不会修改真实的扩展设置。界面预览使用测试数据在后台绘制。
