# BiliDanmakuCrawler - B站弹幕爬虫

一个用于抓取 B 站指定 `CID` 视频历史弹幕的工具，支持时间区间选择、多 SESSDATA / User-Agent 轮换、防风控等待机制，并导出为标准 XML 弹幕文件。

---

## ✨ 功能特性

- ✅ 支持指定起止月份抓取历史弹幕
- 🚀 FastMode 快速模式（每月仅抓取最后一天，速度飞快）
- 🧠 防风控策略（请求间隔、错误自动重试、IP风控检测）
- 💾 弹幕导出为标准 XML 格式，兼容多种播放器
- 🎲 支持多组 SESSDATA 和 User-Agent 随机轮换

---

## ⚙️ 配置说明

首次运行程序会自动生成配置文件 `BiliDanmakuCrawler.Config.json`，字段含义如下：

| 字段名          | 说明 |
|----------------|------|
| `SessData`     | 一组有效的 `SESSDATA` Cookie（必须登录状态，支持多个，程序将随机选取） |
| `CID`          | 视频的 CID（非 AV/BV 号），可通过 `https://api.bilibili.com/x/player/pagelist?bvid=BV...` 获取 |
| `StartMonth`   | 起始月份，格式为 `yyyy-MM`，为空则默认当前月 |
| `EndMonth`     | 终止月份（应**早于等于**起始月份），为空则获取至最早有弹幕的月份 |
| `DelaySeconds` | 每次请求间隔时间，防止触发风控（建议不小于 5 秒） |
| `FastMode`     | 是否启用快速模式：启用后仅抓取每月最后一天的弹幕，适合长时间跨度爬取；禁用则按月完整抓取所有可用日期的弹幕。 |
| `UserAgents`   | 可选多个 User-Agent，用于请求头轮换，缓解封锁风险 |

---

## 🛠 使用方法

1. 下载 Release
2. 安装 [.NET 9](https://dotnet.microsoft.com/zh-cn/download/dotnet/9.0)
3. 运行程序以生成默认配置文件
4. 修改 `BiliDanmakuCrawler.Config.json`
5. 重新运行，开始抓取历史弹幕！

生成结果为 `{CID}.xml`，可直接用于 [BiliLocal](https://github.com/AncientLysine/BiliLocal) 等本地播放器。

---

## ⚠ 注意事项

- 弹幕抓取依赖已登录用户的 `SESSDATA`，需自行从浏览器导出
- 若频繁请求失败，建议切换 IP / 调整 `DelaySeconds` / 添加更多 UA 和 Cookie
- 程序支持 Ctrl+C 中断抓取，并会自动保存已获取部分的弹幕数据，避免丢失
- 本工具仅用于学习和测试，请勿滥用！

---

## 🙏 鸣谢

- [SocialSisterYi/bilibili-API-collect](https://github.com/SocialSisterYi/bilibili-API-collect)：提供详细的 B 站接口文档 💖
