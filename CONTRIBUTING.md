# 参与开发

请用 Windows PowerShell 5.1 在仓库根目录运行 `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Tests\Verify.ps1`。测试会先编译，再把程序复制到独立的临时目录运行。持续集成只依赖离线测试，不要求有游戏账号。

涉及桌面行为时，在有图形桌面的本机运行 `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Tests\Test-Desktop.ps1`。测试窗口位于单独创建的非交互桌面。另请实机检查 Win+D、主动隐藏、休眠唤醒和多显示器切换。

## 准备发布

运行 `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Set-Repository.ps1 -Owner USERNAME`，将 `USERNAME` 换成仓库所有者的公开名称。脚本会把下载入口指向本仓库的 Releases，并写入 `Source/GitHubOwner.txt`。重新编译后程序只检查指定仓库的正式版。此脚本不会登录、创建仓库或上传文件。

没有配置仓库时可正常离线使用。GitHub Actions 在对应仓库构建时可用 `GITHUB_REPOSITORY` 自动识别所有者。无绑定的本地构建也支持在程序旁放置 `GitHubOwner.txt`，填写所有者名称后重启程序。

## 公共代码

小倒数和游戏日历分别构建。两个仓库各自保存 [共享文件清单](SharedFiles.txt) 中的一份源码，修改后把对应改动同步到另一边。执行 `.\Tests\Compare-Shared.ps1 -OtherRepository ..\GameCalendar` 可以检查差异。目录和插件接入放在各自的 `GameEventCatalog.cs`。

扩展活动来源时，使用虚构的固定样例测试区服、时区、复刻和多截止点。同一期活动的开放、商店和领奖截止可各自独立。提交修改时说明验证步骤和失败时的降级行为。

## 反馈问题

附上 Windows 版本、应用版本、最小复现步骤和期望结果。桌面显示问题可从托盘复制诊断。涉及游戏时注明游戏、区服、来源和截止时间。请勿附上个人配置、备份、完整运行日志或带私人参数的订阅地址。

提交代码时请确认有权按 GPL-3.0-only 提供相应改动。不要提交第三方游戏素材、真实账户或未脱敏的导出文件。
