# MC MOTD 查看器

> [!WARNING]
> **该项目使用了 AI，请仔细辨别。**
> 本项目的代码、协议实现、界面与文案均由 AI 辅助生成，可能存在错误、遗漏或不符合预期之处。
> 使用前请自行核验；不要将本工具用于生产环境或作为唯一依据。

基于 **WinUI 3 / Windows App SDK 2.7** 的 Minecraft 服务器 MOTD 查看器。
**同时支持 Java 版与基岩版**，可自定义端口；输入服务器地址即可读取状态图标、
MOTD、在线人数、玩家样本与模组列表，并完整渲染 § 颜色/格式代码与 JSON 聊天组件。

界面风格与 `LiteMCLauncher` 保持一致（自绘 TitleBar + NavigationView + Fluent 卡片）。
页面切换使用 `NavigationThemeTransition` 入场动画，卡片与列表项使用错开的 `EntranceThemeTransition`。

<img src="https://raw.githubusercontent.com/Lite-Galaxy3309/MotdViewer/main/src/MotdViewer/Assets/app.ico" width="96" alt="图标" />

## 下载

前往 [Releases](https://github.com/Lite-Galaxy3309/MotdViewer/releases/latest) 下载 `MotdViewer.exe`。

**单文件、免安装**，已内置 .NET 10 运行时与 Windows App SDK 运行时，目标机器无需安装任何东西：

1. 下载 `MotdViewer.exe`（约 92 MB）
2. 放到任意位置（U 盘、桌面、路径带中文或空格都行），双击运行

要求：**Windows 10 1809 及以上 / x64**。设置与历史写在 `%LocalAppData%\MotdViewer\`。

> 单文件打包会把原生库与 `resources.pri` 嵌入 exe，首次启动时自解压到 `%TEMP%\.net\`，
> 因此首次启动会稍慢 1–2 秒，之后正常。

## 功能

| 分类 | 说明 |
| --- | --- |
| 版本 | **Java 版**（TCP Server List Ping）、**基岩版**（RakNet UDP unconnected ping）、**自动检测**（先 Java 后基岩） |
| 端口 | 独立的端口输入框，留空用版本默认端口（Java 25565 / 基岩 19132）；`host:port` 写法会覆盖端口框 |
| 协议 | Java：握手 → 状态请求 → Ping/Pong 测延迟，失败时自动回退到 1.6 及更早的旧版 Ping；基岩：`0x01`/`0x02` 未连接 Ping，解析分号分隔的 `MCPE;...` 记录 |
| 地址 | `host`、`host:port`、`[::1]:port`、`minecraft://host`；Java 未填端口时按 SRV 记录（`_minecraft._tcp`）解析 |
| 颜色 | §0-§f 16 色、§k-§o 格式、§r 重置、BungeeCord RGB（`§x§R§R§G§G§B§B`）、`§#RRGGBB`、`&#RRGGBB` |
| JSON | 组件树展开、颜色与格式继承、显式 `false` 关闭继承、`extra`、`translate`/`with`、`\n` 换行 |
| 渲染 | 前景色/粗体/斜体/下划线/删除线，§k 混淆文字按游戏内效果定时随机动画 |
| 其它 | 服务器图标（favicon）、玩家样本、Forge/NeoForge 模组列表、基岩版双行 MOTD 与游戏模式、原始数据、查询历史与收藏、格式速查页（实时预览） |

## 界面

- **查看 MOTD** — 地址 / 版本 / 端口 → 服务器摘要、MOTD 渲染、连接信息、玩家样本、模组列表、原始数据
- **最近查询** — 收藏置顶、一键重查、删除
- **格式速查** — 16 色与格式代码一览、自定义 RGB 预览、JSON 组件示例，均可实时编辑预览
- **设置** — 超时、SRV、旧版回退、MOTD 字号、§k 动画开关
- **关于** — 版本、功能与技术栈

## 项目结构

```
src/MotdViewer.Core/        协议与 MOTD 解析（纯 .NET 类库，无 UI 依赖，可复用）
  Chat/                     颜色、样式、§ 代码解析、JSON 聊天组件解析
  Protocol/                 VarInt、SLP、RakNet、SRV、地址解析、状态模型
src/MotdViewer/             WinUI 3 应用
  Controls/MotdDisplay.*    ChatText → RichTextBlock 渲染器（含 §k 动画）
  Pages/                    QueryPage / HistoryPage / ReferencePage / SettingsPage / AboutPage
  Services/                 设置与历史持久化
  ViewModels/               QueryViewModel 等
tests/MotdViewer.Core.Tests  xUnit 测试（解析器 + 本地假服务器协议测试，59 项）
tools/MotdProbe              命令行探测工具（复用 Core，排查/验证用）
tools/make-icon.ps1          图标生成脚本（像素风草方块 + 聊天气泡）
```

## 从源码构建

需要：.NET 10 SDK、Windows 10 1809+、Windows App Runtime 2.7（Debug 构建需要）。

```powershell
dotnet build src\MotdViewer\MotdViewer.csproj -c Debug -p:Platform=x64
dotnet run --project src\MotdViewer\MotdViewer.csproj -p:Platform=x64
```

> Debug 构建是框架依赖的，需要本机装好 Windows App Runtime 2.7（含 DDLM / Main / Singleton），
> 否则启动时会提示 “Required components of the Windows App Runtime are missing”。
> Release 构建自动切换为自包含，直接发布即可脱离系统运行时。

### 打包单文件 exe

```powershell
dotnet publish src\MotdViewer\MotdViewer.csproj -c Release -p:Platform=x64 `
  -p:RuntimeIdentifier=win-x64 -p:WindowsAppSDKSelfContained=true -p:SelfContained=true `
  -p:PublishSingleFile=true -o dist
```

ARM64 设备把 `Platform` / `RuntimeIdentifier` 换成 `ARM64` / `win-arm64`。
`EnableMsixTooling` 必须为 `true`（Windows App SDK 单文件前提，已在 csproj 中设好）。

发布后 `dist` 目录会多出 `.pdb` / `.pri`，它们用于调试，**单文件运行时不需要**，可以删掉。

## 测试

```powershell
dotnet test tests\MotdViewer.Core.Tests
```

测试覆盖：§ 代码（颜色/格式/重置/BungeeCord RGB/未知代码）、JSON 组件继承与 translate、
数组/深层嵌套、VarInt 编解码、地址解析、Java SLP 与基岩 RakNet（通过本机假 TCP/UDP 服务器跑通完整收发）。

## 命令行探测工具

`tools\MotdProbe` 用同一套 Core 库做纯命令行查询，方便排查服务器或验证解析结果：

```powershell
dotnet run --project tools\MotdProbe -c Release                 # 内置样例（Java+基岩+失败场景）
dotnet run --project tools\MotdProbe -c Release -- mc.hypixel.net java
dotnet run --project tools\MotdProbe -c Release -- play.cubecraft.net bedrock 19132
```

## 数据位置

设置与查询历史保存在 `%LocalAppData%\MotdViewer\settings.json`。

## 许可

[MIT](LICENSE)

## 声明

**该项目使用了 AI，请仔细辨别。** 本仓库的代码、协议实现、界面布局与文案都由 AI 辅助生成。
虽然配有单元测试并针对真实服务器（Hypixel、2b2t、CubeCraft、NetherGames 等）做过验证，
但仍可能存在错误、遗漏或不符合你预期之处。使用前请自行核验，发现问题欢迎提 Issue。
