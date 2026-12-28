# 来源与联网说明

LittleCountdown 是独立桌面工具。项目代码采用 GPL-3.0-only。Windows、.NET Framework 和系统字体由本机提供。项目标识随源码提供。README 截图中的个人事项和 Codex 重置时间为示例。游戏活动名称与时间来自实际同步，相关内容属于各自权利人。公开版未附带个人倒数、账户信息或活动缓存。

## 更新检查

手动选择「检查更新」时，程序向 GitHub API 查询本项目的最新正式版。请求包含应用名称和版本号，不会附上个人日程、订阅地址或配置。确认后才会在浏览器打开发布页。

## 日历订阅

测试和刷新会读取指定的本地文件，或访问你提供的日历服务。webcal 地址使用 HTTPS。每份订阅最大 4 MiB，最多 1000 条待显示的日程。最多启用或保存 8 份日历。地址和缓存保存在数据目录的 `ics-subscriptions.json`，与个人倒数的历史备份分开。订阅地址可能包含访问令牌，请勿分享此文件。

## 活动来源

启用游戏同步后，程序访问所选来源获取日程和公告。上游可能调整接口、暂停服务或缺少某些区服。时间冲突请以游戏内公告为准。以下为部分上游和数据出处。

- [GameCal](https://github.com/cyrahs/game-cal) 提供活动汇总、详情和周期日程参考。
- [StarRailAssistant](https://github.com/Shasnow/starrailassistant.top) 的[公共接口](https://starrailassistant.top/reference/public-api/)提供多款游戏的活动日程。
- [PRTS](https://prts.wiki/) 提供《明日方舟》的活动、寻访和保全派驻日程。程序也可通过 [Jina Reader](https://jina.ai/reader/) 读取这些页面。[anything-ics](https://github.com/SmallZombie/anything-ics) 提供另一份可选的活动订阅（ark-event.json）。
- [AKEData](https://github.com/NagiYume/AKEDatabase) 提供《明日方舟：终末地》国服的配置表，程序在本地解析活动与角色卡池的起止时间。
- [GameKee](https://www.gamekee.com/) 提供《蔚蓝档案》的活动日历与卡池信息。
- [米游社](https://www.miyoushe.com/)、[明日方舟](https://ak.hypergryph.com/news)、[终末地](https://endfield.hypergryph.com/news) 和 [蔚蓝档案](https://bluearchive-cn.com/) 提供官方公告。

支持范围和可用性以应用内当前选择为准。某些公开数据由第三方镜像或文本代理提供。联网请求会向相应站点暴露常规连接信息。活动标题、链接、时间和已完成状态在本机缓存。使用、转载或分发上游内容前请核对相应站点的条件。

## 个人信息

个人倒数和历史备份保存在本地。Codex 集成默认关闭，启用后通过本机已登录的客户端查询额度信息。请避免公开本地缓存、配置和日志。
