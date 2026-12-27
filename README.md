# 小倒数 · LittleCountdown

小倒数是一张常驻 Windows 桌面的倒数清单。你可以只用它记自己的事，也可以把游戏活动和 Codex 周限额重置加进来，和个人待办一起**按剩余时间分组**。

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/preview-dark.png">
  <img src="docs/preview.png" width="582" alt="小倒数周视图，今天有项目周会和取快递，三天内还有交材料、Codex 周限额重置、明日方舟商店关闭和绝区零前瞻节目">
</picture>

图中的周会、取快递、交材料和 Codex 重置时间是示例。《明日方舟》的活动商店和《绝区零》的前瞻节目来自实际同步的日程。

## 记一件自己的事

点右上角的「＋」或按 `Ctrl+N`，输入 `明天下午三点交材料`。点一下识别结果，小倒数就会把标题填成「交材料」，时间设为明天 15:00，并开启提醒。

每周开会、每月还款，设好重复规则就只用记一次。勾选完成后，小倒数会自动算出下一次的日期。点左下角的「我的倒数」可以只看个人事项，包括已过期或还没进入当前时间范围的倒数。

## 把其他截止时间也放进来

首次打开只显示个人倒数。在右上角的设置里，你可以按需开启两项同步。

| 想看什么 | 怎么设置 |
| --- | --- |
| 游戏周常、卡池和商店什么时候结束 | 在「游戏活动」里选游戏、区服和来源，开启联网同步。同一游戏的条目可以折叠。 |
| Codex 周限额何时重置，重置卡何时到期 | 勾选「通过本机 Codex 读取并显示额度重置时间」。需要本机已安装并登录 Codex，查询可能联网。 |

选「周」，再点「月」右侧的排序按钮，小倒数会把未来一周的事项按 **24 小时内、3 天内、7 天内** 分组。图里的周会和取快递都在「24 小时内」，明天要交的材料和后天关闭的活动商店则在「3 天内」。

目前内置原神、绝区零、崩坏：星穹铁道、鸣潮、明日方舟、终末地和蔚蓝档案。想在一条时间轴上看活动重叠，或添加自己的游戏订阅，可以搭配独立的 **游戏日历 · GameCalendar**。两款应用各自保存设置。

## 运行与常见问题

适用于 Windows 10 / 11 x64，需要 .NET Framework 4.8。将 Windows 便携包完整解压到可写目录，双击 `LittleCountdown.exe` 即可运行。

<details>
<summary>误删了倒数，怎么恢复？</summary>

本次运行中可点「撤销删除」或按 `Ctrl+Z` 连续撤销。重启后可从托盘选择「从备份恢复」，从最近 12 份历史版本中选择一份。正常恢复只替换个人倒数，并保留当前设置。

如果启动时文件被占用，先关闭占用它的程序再重试。小倒数会暂停写入，保护原文件。

</details>

<details>
<summary>怎么迁移数据，或找回桌面窗口？</summary>

数据优先保存在程序旁的 `Data`，没有写入权限时改用 `%LOCALAPPDATA%\LittleCountdown`。升级或迁移前先从托盘退出，再备份整个数据目录，更新时保留原有数据。

单击托盘图标可找回窗口。如果反复消失，可在托盘菜单选择「复制桌面诊断」，反馈时说明是否刚切换显示器或从休眠唤醒。

</details>

<details>
<summary>从源码构建并运行离线自测</summary>

在仓库根目录用 Windows PowerShell 5.1 执行以下命令。脚本使用系统的 .NET Framework 编译器，程序输出到 `Source\bin`。

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Tests\Verify.ps1
.\Source\bin\LittleCountdown.exe
```

</details>

[GPL-3.0-only](LICENSE) · [联网与第三方说明](THIRD_PARTY.md) · [参与开发](CONTRIBUTING.md)
