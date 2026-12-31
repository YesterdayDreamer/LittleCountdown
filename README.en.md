# LittleCountdown

**[Windows x64 download](https://github.com/yesterdaydreamer/LittleCountdown/releases/latest)** · [v2.6.0 notes (中文)](docs/releases/v2.6.0.md) · [GPL-3.0-only](LICENSE) · [简体中文](README.md)

Ever dismissed a reminder on Thursday because the report isn’t due until Friday at three? “I’ve got all day tomorrow.” The next time you think about it, someone in the group chat asks if everyone’s handed it in. **It’s 3:01 p.m. on Friday.**

LittleCountdown keeps the deadline in sight on a translucent Windows desktop widget. Close a document on Thursday afternoon and you’ll see 23 hours left. Open your laptop on Friday morning and the same row shows six.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/preview-dark.png">
  <img src="docs/preview.png" width="582" alt="LittleCountdown groups a meeting and a package pickup under the next 24 hours, with paperwork, game events and a Codex quota reset due within three days">
</picture>

Choose the week view (周) and click the sort button next to 月 to group deadlines by time left. In this example, only the meeting and the package pickup fall within the next 24 hours. You can adjust the opacity of the background and the cards separately.

<sub>The personal countdowns and Codex reset are examples. The Arknights event shop and Zenless Zone Zero preview stream came from live feeds.</sub>

## Add your first deadline

The interface is in Simplified Chinese. On Windows 10 or 11 x64 with .NET Framework 4.8, unpack the entire `LittleCountdown-2.6.0-windows-x64.zip` into a writable folder. Run `LittleCountdown.exe`.

Press **Ctrl+N**, type `明天下午三点交报告` (“hand in the report tomorrow at 3 p.m.”) and select the suggestion to fill in the title, time and reminder. Personal countdowns work offline.

For recurring tasks, checking one off schedules the next one. For anniversaries, choose 周年纪念日 and enter the original date. A February 29 anniversary falls on February 28 in non-leap years. Open 我的倒数 to see personal items outside the current date range.

## Do I have to enter every class, game and livestream by hand?

If your school, league or favorite game publishes an **ICS calendar**, you can see the whole schedule alongside your own deadlines.

### Subscribe to start times

1. Press **Ctrl+I** or click the calendar icon next to the sort button. Give the calendar a name.
2. Paste an `https://` or `webcal://` subscription link, or choose a local `.ics` file.
3. Click 测试并预览 to check the times, then 添加订阅 to subscribe.

Try the [sample calendar](examples/day.ics). Download it and use 选择文件 to preview a calculus class at 08:00, a basketball final at 19:30 and a game update stream at 21:30. The sample uses March 15, 2030. It will appear on your desktop once that date falls within the selected day, week or month.

Read-only entries count down to their start time. All-day events stay visible through the end of the day. LittleCountdown checks each source every six hours and keeps the last successful result if a refresh fails. For a local file, it picks up changes to that file. Refresh, pause or remove a subscription without changing personal reminders. A recurring timetable needs a separate event for each class.

### Track game deadlines

You might want to catch a stream as it starts, but an event shop is different. How long do you have to spend your tokens before it closes?

For built-in games, open 游戏活动 in settings, choose a game, server and source, and enable online sync. You’ll see the deadlines for weekly activities, banners and shops without having to find a calendar link. You can collapse each game’s entries.

Using an ICS feed instead? Check that the shop closing time appears as its own event. A single calendar entry with a start and end time only counts down to the start.

<details>
<summary>Supported games and servers</summary>

Genshin Impact, Zenless Zone Zero, Honkai: Star Rail, Wuthering Waves, Arknights, Arknights: Endfield and Blue Archive support CN servers. Blue Archive also supports JP and Global. Unsupported saved regions remain paused.

For a timeline of overlapping events or additional community feeds, see [GameCalendar](https://github.com/YesterdayDreamer/GameCalendar). The two apps have separate settings.

</details>

### See when your Codex quota resets

Enable 通过本机 Codex 读取并显示额度重置时间 in settings to show weekly resets and reset card expirations. This requires an installed, signed-in `codex.exe` and may go online. Game and Codex sync are off by default and can be enabled independently.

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
