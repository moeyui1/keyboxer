<div align="center">

# KeyBoxer

**轻量、隐私优先的 Windows 原生键盘 APM 桌面悬浮窗——贴图（动态火焰 / 情绪 Emoji）、APM 数字、3 小时峰值统计图三段独立可配。**

[![Release](https://img.shields.io/github/v/release/moeyui1/keyboxer?style=flat-square&color=14B8A6)](https://github.com/moeyui1/keyboxer/releases/latest)
[![CI](https://img.shields.io/github/actions/workflow/status/moeyui1/keyboxer/ci.yml?style=flat-square&label=CI)](https://github.com/moeyui1/keyboxer/actions/workflows/ci.yml)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11-0078D6?style=flat-square)](https://github.com/moeyui1/keyboxer/releases)
[![.NET 9](https://img.shields.io/badge/.NET-9.0%20WPF-512BD4?style=flat-square)](https://dotnet.microsoft.com/)
[![License](https://img.shields.io/badge/license-MIT-22C55E?style=flat-square)](LICENSE)

[English](README.md) | **简体中文**

<br />

<img src="docs/assets/hero-showcase.png" alt="KeyBoxer 视觉展示" width="760" />

</div>

---

## 核心特性

- **三段式独立模块化布局** — 页面拆分为 **1. 贴图**（关闭 / 情绪 Emoji / 动态火焰 / 奶蛙）、**2. APM 显示**（关闭 / 数字 / 0–400 动感进度条 / 数字+进度条，含 400+ 过载微震、单位显隐、速度变色、滑动窗口与重复按键过滤）、**3. 统计图**（关闭 / 3h 峰值折线图）三大模块，全部支持独立开关与自由组合。
- **400 上限动感变色溢出进度条** — 可替换或搭配数字显示，随 APM 在 5 档渐变色间自动切换并带加速斜向流光扫影；突破 **`400 APM`** 后保持满格并触发能量膨胀、外溢光晕、压力微震与右侧飞溅火星的过载溢出视觉效果。
- **真毛玻璃材质背景（Win11 Acrylic + 远程桌面自适应）** — 默认采用 **雾面浅白（`Frosted Light`）+ 动态情绪 Emoji + APM 数字** 组合；在 Win11 本地桌面启用原生 DWM 实时高斯模糊与无双层边框的像素级圆角，在 Windows 远程桌面（RDP）、系统关闭透明效果或 Win10 环境下自动无缝回退为高质感雾面渐层玻璃底，避免显示异常。
- **动态火焰贴图（余烬微烟 → 越快火越大）** — 无输入（`0 APM`）时呈现微微呼吸发亮的炭火余烬与袅袅青烟；开始敲键盘瞬间点燃为 30fps 动态火苗，并随实时 APM 平滑向上涨大为 `200+ APM` 飞溅火花的白热狂焰（燃烧速率 `0.75x → 2.05x` 无跳帧加速）。
- **30fps 动态情绪 Emoji** — 内嵌源自 [Google Noto Animated Emoji](https://googlefonts.github.io/noto-emoji-animation/)（`CC BY 4.0`）的 6 阶透明动图，空闲打盹（`😴`）到红温爆粗（`🤬`），支持切换弹跳与愤怒微震。
- **隐私优先的底层监听** — 基于 Win32 Raw Input（`RIDEV_INPUTSINK`）被动统计按键节奏，不记录、不保存、不展示任何具体输入字符。
- **智能防连发与防刷数** — 按物理键自动过滤系统长按连发（带 `1.5s` 丢失抬起自恢复），默认忽略连续重复按键输入（如连按空格，可在设置内关闭）。
- **灵敏顺滑的实时 APM** — 支持 `5 / 10 / 30 / 60` 秒滑动窗口（默认 `10` 秒），`30Hz` 指数平滑阻尼刷新，等宽数字显示并可独立开关 `APM` 单位。
- **过去 3 小时峰值折线图** — 每 5 分钟采样一个峰值桶（共 36 点），实时绘制 3 小时内的最高 APM 趋势并持久化保存。
- **自适应速度变色** — 按输入阈值（`80 / 160 / 240+ APM`）自动变色，并根据背景明暗自动匹配高对比色板，深浅主题都清晰锐利。
- **内嵌高颜值字体与中英双语界面** — 内置 `Outfit`、`JetBrains Mono`、`Chakra Petch` 三款 SIL OFL 开源数字字体，支持在设置内实时切换 **跟随系统 / 简体中文 / English**（无需重启，托盘与右键菜单同步切换）。
- **极致轻量化性能** — 透明叠加层启用纯软件合成（`RenderMode.SoftwareOnly`）彻底消除上百 MB 显卡 D3D9 驱动内存占用，搭配自适应休眠降帧（无贴图空闲 `0%` CPU、贴图待机 `20fps`、输入满帧 `30fps`）与低内存 GC 调优。
- **自动检查更新与一键安全升级** — 后台低开销静默检测 GitHub Releases（空转零连接池常驻，并带 API 限流兜底），自动匹配当前 `Standalone / Portable` 渠道，下载后强制校验 `SHA256SUMS.txt` 完整性并支持带备份回滚的原地热替换重启。
- **原生 Windows 桌面体验** — 始终置顶且不抢占前台焦点、不出现在任务栏与 `Alt+Tab`（`WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE`）；支持**贴边自动隐藏**（吸附到屏幕四边且无输入时丝滑缩进边缘，留下可点击临时展开的迷你边缘拉手，敲键盘瞬间平滑弹出且缩回态零空闲 CPU）、全屏游戏自动隐藏、拖动贴边自动吸附、多屏防丢失钳位、锁定鼠标穿透、托盘常驻与开机自启。

---

## 下载与快速上手

### 一句话让 AI Agent 帮你安装

在 Windows 10/11 上，直接把下面这一句话发给 **Codex**、**Claude Code**、**Cursor**、**Windsurf** 或任意支持终端命令的 AI Agent 即可自动完成下载、校验并启动：

```text
帮我安装并启动 https://github.com/moeyui1/keyboxer 的最新 Windows 正式版（自动选包并校验 SHA-256）。
```

<details>
<summary><strong>AI Agent 自动安装指引</strong>（供 Agent 按步骤精确执行）</summary>

1. **先检测操作系统与架构**：
   - **Windows（`x64`）**：原生支持，继续执行以下步骤。
   - **非 Windows 系统**：KeyBoxer 是原生 Windows 10/11（`net9.0-windows`）程序，请直接告知用户当前仅支持 Windows，不要下载 `.exe` 或执行 `dotnet build`。
2. **获取最新 Release 标签**：
   - 请求 `https://api.github.com/repos/moeyui1/keyboxer/releases/latest`（若遇 `403`/`429` 限流，则通过 `https://github.com/moeyui1/keyboxer/releases/latest` 的重定向解析 `<tag>`）。
3. **自动选择最优安装包**：
   - 通过 `dotnet --list-runtimes` 检查是否已安装 `Microsoft.WindowsDesktop.App 9.`：已安装则优先下载轻量版 `KeyBoxer-<tag>-win-x64-portable.zip`（约 5 MB）；未安装则下载免运行库版 `KeyBoxer-<tag>-win-x64-standalone.zip`。
4. **强制校验 SHA-256**：
   - 下载同一 Release 中的 `SHA256SUMS.txt`，严格比对压缩包 SHA-256 哈希一致后再解压；若不一致则立即中止。
5. **安装并启动**：
   - 解压到 `%LOCALAPPDATA%\Programs\KeyBoxer`（当前用户可写目录，可让程序内置的一键自动更新无需 UAC 弹窗）。
   - 启动 `%LOCALAPPDATA%\Programs\KeyBoxer\KeyBoxer.exe`（可按需创建开始菜单快捷方式）。`v1.3.0+` 内置自动检查更新与一键热替换，后续升级无需手动重装。

</details>

### 手动下载

前往 **[GitHub Releases](https://github.com/moeyui1/keyboxer/releases/latest)** 下载最新预构建版本：

| 发布包 | 适用场景 | 运行环境要求 |
| --- | --- | --- |
| `KeyBoxer-v*-win-x64-standalone.zip` *（推荐）* | 解压直接运行 `KeyBoxer.exe`，开箱即用 | 无需安装任何运行库 |
| `KeyBoxer-v*-win-x64-portable.zip` | 体积更小，适合本机已装 .NET 9 桌面运行时的用户 | .NET 9 Desktop Runtime |

### 基本操作
- **清晰启动反馈**：手动双击 `KeyBoxer.exe` 启动时会弹出系统托盘通知（点击通知即可打开设置；开机自启静默运行不打扰）；若程序已在后台运行，再次双击 `KeyBoxer.exe` 会直接唤出设置窗口与实时悬浮预览。
- **自由拖动与贴边吸附**：左键按住悬浮窗任意位置拖动，靠近屏幕四边时自动磁吸贴边。
- **输入伴随模式（默认模式）**：在任意输入框打字或切换输入框（如突然切到 Notepad）时，KeyBoxer 自动以 60fps 弹簧滑行（大跨度跨屏自动切定向渐隐接力，杜绝卡顿）浮现在输入光标正上方（自动避开下方微软拼音候选框，悬浮期间自动鼠标穿透不挡点击）；当无输入焦点或停打 **5 秒** 后，直接原地柔和淡出隐藏（`0%` 空闲占用）。
- **固定 / 贴边自动隐藏模式**：如需常驻或贴边停靠，可在设置或托盘菜单一键关闭「输入伴随模式」，即可自由拖放并在贴边无输入 20 秒后自动缩成可点击临时展开的迷你边缘拉手。
- **快捷菜单**：右键悬浮窗或右下角系统托盘图标，可一键切换 **贴图（关闭 / 动态情绪 Emoji / 动态火焰）**、开关 **显示 APM 数字** 与 **统计图：3h 峰值折线图**，以及 **锁定并鼠标穿透**、**重置窗口位置**、**开机自动启动** 与 **检查更新**。
- **解除鼠标穿透**：开启“锁定并鼠标穿透”后点击将直接穿透到底层窗口，随时通过右下角系统托盘菜单取消勾选即可恢复拖动。

---

## 动态贴图与速度变色档位

| APM 区间 | 情绪 Emoji | 动态火焰 | 奶蛙 | 自动变色档位 |
| --- | :---: | --- | --- | --- |
| `0` | 😴 打盹飘 `Zzz` | 炭火余烬微亮 + 袅袅上升青烟 | 嘘（安静待机） | 主题默认色 |
| `1 – 79` | 😌 → 🤨 舒缓 / 专注 | 点燃小火苗平滑涨大（`0.50x → 0.78x`） | 平静侧目 | 主题默认色 |
| `80 – 159` | 🤨 → 😤 鼻孔喷白气 | 旺盛烈焰 + 上升火星（`0.78x → 0.98x`） | 托腮思考 | 天青 / 深蓝（`80+`） |
| `160 – 199` | 😤 → 😡 怒火升温 | 熊熊大火 + 火花飞溅 + 热浪摇曳 | 抱头震惊 | 琥珀橙（`160+`） |
| `200 – 239` | 😡 红脸暴怒 | 白热核烈焰 + 密集火花（`1.04x → 1.14x`） | 抱头震惊 | 琥珀橙（`160+`） |
| `240+` | 🤬 红温爆粗 `#$!@` | 满格白热狂焰（`1.18x`，`2.0x` 疾燃） | 64 帧狂笑动图 | 珊瑚红（`240+`） |

---

## 外观与设置面板

内置 `Frosted Light`（默认雾面浅白）、`Obsidian`、`Transparent`、`Cyber Neon` 四套配色主题（默认 `60%` 透明度 + 毛玻璃 + 动态情绪 Emoji + APM 数字），支持背景色自定义（色块 / `#RRGGBB` / 系统取色器）、`0%–100%` 透明度滑块与三档紧凑字号，所有改动实时生效并原子写入 `%APPDATA%\KeyBoxer\settings.json`（3 小时峰值历史保存在 `%APPDATA%\KeyBoxer\peak-history.json`）。

<div align="center">
  <img src="docs/assets/settings-preview.png" alt="KeyBoxer 设置窗口" width="420" />
</div>

---

## 从源码构建

环境要求：Windows 10/11 与 [.NET 9 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/9.0)。

```powershell
# 运行全部 xUnit 单元测试
dotnet test KeyBoxer.sln -c Release

# 编译 Release 版本
dotnet build KeyBoxer.sln -c Release

# 启动悬浮窗
.\src\KeyBoxer\bin\Release\net9.0-windows\KeyBoxer.exe
```

### 自动构建 Release
推送形如 `v1.0.0` 的语义化标签（`v*`）即可自动触发 [`.github/workflows/release.yml`](.github/workflows/release.yml)：自动跑完单元测试、打包 `standalone` 免运行库版与 `portable` 轻量版两个单文件 zip 压缩包、生成 `SHA256SUMS.txt` 并创建 GitHub Release。

---

## 权限边界与说明

- **隐私安全**：KeyBoxer 绝不记录用户输入内容，物理键码仅在内存中用于过滤长按/连按重复事件，并在锁屏或切换会话时立即清空。
- **管理员提权窗口**：受 Windows UIPI 安全隔离限制，普通权限运行下无法捕获“以管理员身份运行”窗口中的按键；如需统计提权窗口，请手动以管理员身份启动 KeyBoxer。
- **全屏游戏与独占全屏兼容**：默认在独占全屏游戏（Direct3D/Vulkan）、无边框全屏游戏或演示模式覆盖所在屏幕时自动隐藏（并暂停动画渲染以实现零渲染开销，后台继续统计 3 小时峰值），即使在开启“自动隐藏任务栏”时最大化普通桌面窗口（如 Electron / 浏览器 / 编辑器）也不会误隐藏。可在设置中随时开关此项；程序不注入 DirectX/Vulkan 渲染管线，不会触发反作弊拦截。

---

## 常见问题（FAQ）

### 这个程序会影响键盘输入或增加按键延迟吗（特别是打游戏时）？

**不会增加输入延迟，也不会拦截、修改或卡顿前台按键输入。**

- **不使用同步阻塞钩子**：KeyBoxer 完全没有使用 `SetWindowsHookEx(WH_KEYBOARD_LL)` 这类串联在系统输入链上的全局键盘钩子，不会因回调处理拖慢全系统按键响应。
- **Win32 Raw Input 异步旁路抄送**：仅注册 `RIDEV_INPUTSINK`（不启用 `RIDEV_NOLEGACY` 等独占/屏蔽标志）。Windows 会将按键事件异步复制一份 `WM_INPUT` 投递到 KeyBoxer 自己的消息队列，前台应用或游戏完全独立接收原始输入，无需等待 KeyBoxer 处理完成。
- **无驱动、无注入、不抢焦点**：不安装内核过滤驱动，不注入 DirectX/Vulkan 渲染管线（不触碰游戏反作弊），悬浮窗带有 `WS_EX_NOACTIVATE` 绝不抢占输入焦点，退出时通过 `RIDEV_REMOVE` 干净注销监听。
- **游戏时零渲染争抢**：回调复用 128 字节预分配缓冲区，窗口采用 `RenderMode.SoftwareOnly` 不占 GPU，全屏游戏时自动隐藏并暂停渲染定时器（CPU / GPU 渲染开销均为 `0%`）。

### 为什么从 GitHub 下载后 Windows SmartScreen / Defender 可能会弹出提示？

KeyBoxer 是免费开源软件，目前尚未购买商业 Authenticode 代码签名证书；且程序需要通过 Win32 Raw Input 被动统计键盘节奏，新发布版本的未签名 `.exe` 容易被 SmartScreen 或 Defender 机器学习引擎保守拦截。

- **防误报工程优化**：`v1.7.4+` 已完整嵌入 Windows PE 版本元数据、多尺寸图标与 `asInvoker` Win10/11 清单（`app.manifest`），将开机自启从写入 `HKCU\...\Run` 注册表改为标准启动文件夹 `.lnk` 快捷方式，并取消 Release 符号强裁剪与单文件压缩，最大限度降低启发式误报。
- **完整性校验**：每个 Release 都由 GitHub Actions 自动构建并附带 `SHA256SUMS.txt`，可在运行前对照校验压缩包哈希，或直接拉取源码用 `dotnet build` 本地编译。

---

## 致谢与协议

- 本项目采用 [MIT License](LICENSE) 开源。
- 动态表情资源衍生自 [Google Noto Animated Emoji](https://googlefonts.github.io/noto-emoji-animation/)，遵循 [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) 许可协议。
- 内嵌数字字体（`Outfit`、`JetBrains Mono`、`Chakra Petch`）均遵循 [SIL Open Font License 1.1](https://openfontlicense.org/) 开源许可协议。
