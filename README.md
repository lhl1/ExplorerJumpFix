# ExplorerJumpFix

当右键单击任务栏上的文件资源管理器图标时，菜单能正常展开，但点击固定或常用文件夹后，窗口迟迟没有打开，甚至出现 `explorer.exe` 无响应。**ExplorerJumpFix 针对百度网盘右键扩展导致的这类卡顿。**

**[下载便携版 ZIP](https://github.com/lhl1/ExplorerJumpFix/releases/download/v1.0/ExplorerJumpFix-v1.0.zip)**　·　[直接下载 EXE](https://github.com/lhl1/ExplorerJumpFix/releases/download/v1.0/ExplorerJumpFix.exe)　·　[发布说明与校验值](https://github.com/lhl1/ExplorerJumpFix/releases/tag/v1.0)

中文界面，免安装，离线运行。面向 Windows 10 和 Windows 11，已在 Windows 10 x64 上测试。发布的 EXE 未签名。

<img src="docs/preview.png" alt="ExplorerJumpFix 检测到适用的百度网盘右键扩展，显示一键修复按钮" width="600">

## 使用方法

1. 解压 ZIP，在遇到问题的 Windows 账户下双击 `ExplorerJumpFix.exe`。启动时只做检测。
2. 如果遇到了上述症状，并且界面显示“检测到适用的右键扩展”，点击 **一键修复**。
3. 在任务栏右键单击文件资源管理器图标，单击一个固定或常用文件夹，确认可以打开。

> 如果积压了多次点击，解除卡顿后可能一起弹出多个文件夹窗口。先等一会儿再试，避免重复点击。

| 检测结果 | 建议操作 |
| --- | --- |
| 右键扩展已禁用 | 若仍然卡顿，点 **检查并修复**。工具会检查已在运行的任务栏辅助进程。 |
| 未检测到适用扩展 | 工具会跳过。文件夹卡顿可能有其他原因。 |
| 无法完整核实辅助进程 | 工具会保留未确认的进程。若问题持续，先保存工作，再注销并重新登录 Windows。 |

## 修复会改动什么

- 只为当前账户禁用匹配的百度网盘右键扩展。部分网盘右键选项会隐藏，网盘程序、文件、固定项和常用记录都会保留。
- 只在确认专用辅助进程的身份，且同一线程连续两次等待该扩展时，才结束这个辅助进程。工具不会重启整个资源管理器。
- 如果文件夹一直能正常打开，无需仅因为检测到该扩展而执行修复。

## 如何撤销

在同一账户下重新打开程序，点 **撤销修复**。重新启用扩展后卡顿可能复发。

工具将修改前的记录保存在 `%LOCALAPPDATA%\ExplorerJumpFix`。已有的禁用设置会保留。只有记录与本工具写入的值一致时才提供撤销按钮。

## 从源码构建

在仓库根目录打开 PowerShell，运行下列命令即可编译并执行测试。

```powershell
.\build.ps1 -Test
```

生成的程序位于 `out\ExplorerJumpFix.exe`。详见[技术说明、只读命令行检测和测试范围](docs/technical.md)。
