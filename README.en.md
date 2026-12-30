# LittleCountdown

**[Windows x64 download](https://github.com/yesterdaydreamer/LittleCountdown/releases/latest)** · [v2.6.0 notes (中文)](docs/releases/v2.6.0.md) · [GPL-3.0-only](LICENSE) · [简体中文](README.md)

At 9 pm, “due tomorrow at 3 pm” can still sound like a whole day away. That leaves **18 hours**, and you’ll probably want to sleep through a few of them.

LittleCountdown started as a Windows desktop checklist for people who tend to leave things to the last minute. It shows how much time is left for each task. In the grouped view, tasks due within 24 hours appear at the top.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/preview-dark.png">
  <img src="docs/preview.png" width="582" alt="LittleCountdown groups a meeting and a package pickup under the next 24 hours, with paperwork, game events and a Codex quota reset due within three days">
</picture>

The personal reminders and Codex quota reset are examples. The Arknights event shop and Zenless Zone Zero preview stream came from live feeds.

Personal countdowns work entirely offline. You can also add read-only calendar subscriptions, game events and Codex quota resets to the same list.

## Get started

The interface is in Simplified Chinese. On Windows 10 or 11 x64 with .NET Framework 4.8, unpack the entire `LittleCountdown-2.6.0-windows-x64.zip` into a writable folder. Run `LittleCountdown.exe`.

1. Press **Ctrl+N** to add a countdown. Set a date, an optional time and a reminder. For anniversaries, choose **周年纪念日** and enter the original date. A February 29 anniversary falls on February 28 in non-leap years.
2. Choose 日, 周 or 月 for a day, week or month. The sort button groups upcoming deadlines by time left.
3. Press **Ctrl+I** to subscribe to a local ICS file or an HTTPS or webcal feed. Preview it with 测试并预览, then choose 添加订阅. Entries count down to their start time. Provide expanded events for repeating calendars. Changes to subscriptions leave personal reminders untouched.

### Optional integrations

- Enable 游戏活动 in settings for Genshin Impact, Zenless Zone Zero, Honkai: Star Rail, Wuthering Waves, Arknights, Arknights: Endfield or Blue Archive. All support CN. Blue Archive also supports JP and Global. Unsupported saved regions stay paused until you switch.
- Codex quota information requires an installed, signed-in `codex.exe`. The client may go online. Both integrations start disabled on new installations.

## Updates, backups and building

- Choose 检查更新 in the tray menu for a manual release check. The app never downloads or runs an update automatically.
- Exit from the tray and back up `Data` before upgrading. If the program directory is read-only, check `%LOCALAPPDATA%\LittleCountdown` instead. Keep subscription files and logs private.
- Click the tray icon to recover a hidden widget. Please redact personal information before sharing diagnostic details.

Run the following from the repository root in Windows PowerShell 5.1 to build and run offline checks.

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Tests\Verify.ps1
.\Source\bin\LittleCountdown.exe
```

[Contributing](CONTRIBUTING.md) · [Sources and network access](THIRD_PARTY.md) · [License](LICENSE)
