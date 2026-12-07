<p align="center">
  <img src="assets/screenshots/main-dark.png" alt="SillyTavern 托盘管理器" width="760">
</p>

<h1 align="center">SillyTavern 托盘管理器</h1>

<p align="center">
  <b>让 SillyTavern 安静地待在后台：托盘启动/停止、开机自启、一键更新、日志随手看。</b>
</p>

<p align="center">
  <a href="https://github.com/wacilimonster-source/SillyTavernDesktop/releases/latest"><img src="https://img.shields.io/github/v/release/wacilimonster-source/SillyTavernDesktop?label=release" alt="Release"></a>
  <a href="https://github.com/wacilimonster-source/SillyTavernDesktop/releases"><img src="https://img.shields.io/github/downloads/wacilimonster-source/SillyTavernDesktop/total?label=downloads&color=2EA043" alt="Downloads"></a>
  <a href="LICENSE"><img src="https://img.shields.io/github/license/wacilimonster-source/SillyTavernDesktop?label=license&color=2EA043" alt="License"></a>
  <a href="https://github.com/wacilimonster-source/SillyTavernDesktop/actions/workflows/release.yml"><img src="https://github.com/wacilimonster-source/SillyTavernDesktop/actions/workflows/release.yml/badge.svg" alt="Release workflow"></a>
  <img src="https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D4" alt="Platform">
  <img src="https://img.shields.io/badge/.NET-10-512BD4" alt=".NET">
  <img src="https://img.shields.io/badge/UI-light%20%26%20dark-3B5BDB" alt="Theme">
</p>

## 它解决什么问题

SillyTavern 很好用，但每天的开场白通常是：打开文件夹、找启动脚本、等终端跑起来、不小心关掉窗口、再重来一遍。

这个托盘管理器只做一件事：**把 SillyTavern 变成一个安静的后台服务**。它不替代 SillyTavern 的网页，也不接管你的配置，只把启动、停止、更新、看日志这些琐事收进一个托盘图标。

- 开机后自动在后台就绪，双击托盘就能看状态。
- 不用记 git/npm 命令，更新和依赖修复点一下就好。
- 关掉窗口不会关掉服务；想退出时再明确退出。
- 出问题时，日志、状态和下一步操作都在同一个窗口里。

## 功能

- **托盘常驻**：单击或右键托盘弹出 v3 快捷面板，双击直接恢复管理窗口；面板内可启动/停止/重启、打开 SillyTavern、复制地址、检查更新、修复依赖与退出。
- **状态一眼可见**：运行中 / 已停止 / 正在启动 / 端口占用 / 异常退出 / 未配置，各有明确文案和主操作；托盘图标右下角显示主服务状态色，TTS 就绪时右上角亮起青色微点。
- **双视图工作台**：`概览` 页集中服务卡片、维护与迷你日志；`日志` 页提供全高排查工作台，支持 5 来源筛选、关键词高亮、上下跳转、滚动暂停与完整时间戳复制。
- **一键打开与复制**：自动列出本机和局域网访问地址，复制即可分享；TTS 就绪后可直接复制局域网接口地址并打开 Swagger 文档。
- **更新与维护**：检查 ST 更新、执行官方 Git/npm 更新、依赖修复；更新前预检，失败保留日志，不强制重置。
- **看门狗**：通过官方 heartbeat 检测卡死；服务崩溃或心跳超时自动重启（最多 3 次 / 10 分钟，可在设置中关闭）。心跳看门狗需要 SillyTavern 1.16+；更早版本仍会在进程退出后自动重启。
- **本地 IndexTTS-2 语音服务（可选）**：与 SillyTavern 完全解耦的独立副服务，内置 FastAPI 桥接（兼容 OpenAI `/v1/audio/speech` 与情绪扩展），支持默认 FP16、单卡串行推理锁、按需启停释放显存、局域网地址一键复制，供手机端 PocketTavern 等客户端接入，默认端口 `10080`。详见 [IndexTTS-2 配置指南](tts_bridge/README.md)。
- **登录自启**：可选登录 Windows 后启动管理器，以及随后启动 ST / 打开浏览器。
- **管理器自更新**：从本仓库正式 Release 检查、下载并校验 SHA-256，退出后安装。
- **原生质感**：Windows 11 圆角、Fluent 图标、固定深色主题、125%–200% DPI；设置中心采用侧边导航与卡片分组。

## 界面

<p align="center">
  <img src="assets/screenshots/main-dark.png" width="760" alt="主界面（概览）">
</p>

<p align="center">
  <img src="assets/screenshots/main-logs.png" width="760" alt="日志工作台">
</p>

<p align="center">
  <img src="assets/screenshots/tray-flyout.png" width="36%" alt="托盘快捷面板">
  <img src="assets/screenshots/settings.png" width="50%" alt="设置中心">
</p>

## 快速开始

1. 从 [Releases](https://github.com/wacilimonster-source/SillyTavernDesktop/releases/latest) 下载 `SillyTavernTray-win-x64.exe`，双击运行。自包含单文件，不需要另外安装 .NET。
2. 程序会尝试查找已有 SillyTavern；找不到时，在设置里选择包含 `server.js` 的目录。服务以 `node server.js --listen` 的方式后台启动。
3. 需要登录自启时，在设置中勾选“登录 Windows 后启动管理器”。只作用于当前 Windows 用户。
4. 更新与依赖修复使用电脑已有的 Git、npm 和 Node.js，可能需要网络。

> 端口 8000 被占用时，说明可能已有另一个实例在运行。请先自行停止原有实例；管理器不会结束或接管不是它启动的进程。

## 系统要求

- Windows 10 / 11 x64
- 已有一个 SillyTavern 安装（本程序不包含 SillyTavern 本体）
- Node.js（运行 ST）；Git 与 npm（更新与依赖修复）
- 心跳看门狗需要 SillyTavern 1.16 或更新版本；更早版本仍支持崩溃自动重启

## 它不会做什么

- **不修改** SillyTavern 的配置、白名单或认证；默认保留你现有的设置。
- **不接管** 不是它启动的进程；不会为了启动而结束别的程序。
- **不上传** 日志或聊天数据；日志只在本机 `%LOCALAPPDATA%\SillyTavernTray\logs\`。
- **不强制** 更新：预检发现本地修改会停止流程；失败保留日志并保持服务停止，不自动重置或回退。
- 代理设置只传给本次 Git/npm 子进程，不修改 Windows、Git 或 npm 的持久配置；SSH 远端仍按 SSH 自身配置连接。

## 常见问题

**关掉管理窗口，服务会停吗？**  
不会。点关闭或最小化只是收进托盘；要停止服务，请用“停止服务”或托盘里的“退出并停止服务”。

**服务卡死了怎么办？**  
管理器默认开启看门狗：通过官方 heartbeat 检测，崩溃或心跳超时后自动重启；如果关闭了该选项，可在设置中重新开启。

**为什么显示“端口 8000 被占用”？**  
已有实例占用了端口。请先停止那个实例，再点“重新检测”或“启动服务”。

**局域网设备访问不了？**  
检查 SillyTavern 的白名单、认证配置和 Windows 防火墙。管理器不会修改这些设置。

**更新失败了怎么办？**  
打开日志查看具体报错。管理器在失败时不会强制覆盖本地修改，也不会自动回滚；确认问题后重新执行即可。

**需要安装 .NET 吗？**  
不需要。发布的是自包含单文件；但运行 SillyTavern 本身仍需要 Node.js。

## 开发与构建

项目使用 .NET 10 Windows 桌面框架和 .NET 10 SDK。

```powershell
dotnet test 'tests\TrayUnitTests\TrayUnitTests.csproj' -c Release
dotnet run --project 'tests\TraySmokeTests\TraySmokeTests.csproj' -c Release
dotnet publish 'SillyTavernTray.csproj' -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o 'publish\win-x64'
```

发布文件是自包含的 Windows x64 程序，不要求目标电脑另行安装 .NET；仍需要可用的 Node.js、npm 和 Git。单元测试覆盖纯逻辑（日志轮转、发布解析、看门狗、状态映射）；冒烟测试使用临时目录、临时 Git 仓库和隔离的注册表键，不操作实际 SillyTavern 安装或真正的登录启动项。CI 在 push / PR 时自动运行构建与单元测试。

发布新版本推荐直接在 GitHub 上完成：

1. 在 `CHANGELOG.md` 写入对应版本的小节并合并到 `main`（发布说明会据此生成）。
2. 打开 Actions → **Release manager** → **Run workflow**，填入版本号（例如 `1.3.0`），需要时勾选预发布。
3. 工作流会校验版本号与 CHANGELOG，更新 `SillyTavernTray.csproj` 的 `Version`，以 `github-actions[bot]` 提交并推送，然后运行测试、构建 Windows x64 单文件、打 `v版本号` 标签并创建 Release。本地不需要构建或打标签。

仍然支持传统方式：先更新 `SillyTavernTray.csproj` 的 `Version` 并推送，再推送匹配的 `v版本号` 标签；工作流会校验标签与版本一致后发布。

发布说明由 `CHANGELOG.md` 对应小节和 `.github/release-notes-*.md` 自动生成。自动更新只读取正式 Release，要求资产名为 `SillyTavernTray-win-x64.exe`，并校验 GitHub 提供的资产 SHA-256。

## English

A lightweight Windows tray manager for SillyTavern. It starts/stops/restarts your existing install, opens the web UI, copies LAN addresses, runs the official Git/npm update and dependency repair, and keeps logs in one place — without modifying your SillyTavern configuration or taking over processes it did not start. Self-contained single-file build; light/dark Windows 11-style UI.

## 许可证

本项目以 [MIT License](LICENSE) 发布。

## 致谢

程序图标取自 [SillyTavern Launcher](https://github.com/SillyTavern/SillyTavern-Launcher)，其许可见 [assets/SillyTavern-Launcher-LICENSE.txt](assets/SillyTavern-Launcher-LICENSE.txt)。

如果这个项目帮你省下了每天找启动脚本的时间，欢迎点一个 ⭐。
