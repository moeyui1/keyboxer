<div align="center">

# KeyBoxer

**轻量、隐私优先的 Windows 原生键盘 APM 桌面悬浮窗，支持 3 小时峰值折线图与动态情绪 Emoji。**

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

- **隐私优先的底层监听** — 基于 Win32 Raw Input（`RIDEV_INPUTSINK`）被动统计按键节奏，不记录、不保存、不展示任何具体输入字符。
- **智能防连发与防刷数** — 按物理键自动过滤系统长按连发（带 `1.5s` 丢失抬起自恢复），默认忽略连续重复按键输入（如连按空格，可在设置内关闭）。
- **灵敏顺滑的实时 APM** — 支持 `5 / 10 / 30 / 60` 秒滑动窗口（默认 `10` 秒），`30Hz` 指数平滑阻尼刷新，等宽数字显示并带 `APM` 单位。
- **极简 / 标准双模式** — **极简模式**专注紧凑数字；一键切换 **标准模式** 即可在右侧展开 **过去 3 小时最高 APM 微型折线图**（每 5 分钟采样、共 36 点），关闭重启数据不丢失。
- **独立开关的 30fps 真动态 Emoji** — 内嵌源自 [Google Noto Animated Emoji](https://googlefonts.github.io/noto-emoji-animation/)（`CC BY 4.0`）的 6 阶透明动图。与 3h 折线图一样作为独立开关，可自由叠加在任意主题上，空闲清闲、越快越狂暴（含切换弹跳与愤怒微震）。
- **自适应速度变色** — 按输入阈值（`80 / 160 / 240+ APM`）自动变色，并根据背景明暗自动匹配高对比色板，深浅主题都清晰锐利。
- **原生 Windows 桌面体验** — 始终置顶且不抢占前台焦点、不出现在任务栏与 `Alt+Tab`（`WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE`）；支持拖动贴边自动吸附、多屏防丢失钳位、锁定鼠标穿透、托盘常驻与开机自启。

---

## 下载与快速上手

前往 **[GitHub Releases](https://github.com/moeyui1/keyboxer/releases/latest)** 下载最新预构建版本：

| 发布包 | 适用场景 | 运行环境要求 |
| --- | --- | --- |
| `KeyBoxer-v*-win-x64-standalone.zip` *（推荐）* | 解压直接运行 `KeyBoxer.exe`，开箱即用 | 无需安装任何运行库 |
| `KeyBoxer-v*-win-x64-portable.zip` | 体积更小，适合本机已装 .NET 9 桌面运行时的用户 | .NET 9 Desktop Runtime |

### 基本操作
- **自由拖动与贴边吸附**：左键按住悬浮窗任意位置拖动，靠近屏幕四边时自动磁吸贴边。
- **快捷菜单**：右键悬浮窗或右下角系统托盘图标，可一键开关 **标准模式（3h 峰值图）**、**动态情绪 Emoji**、**锁定并鼠标穿透**、**重置窗口位置** 与 **开机自动启动**。
- **解除鼠标穿透**：开启“锁定并鼠标穿透”后点击将直接穿透到底层窗口，随时通过右下角系统托盘菜单取消勾选即可恢复拖动。

---

## 情绪阶段与速度变色档位

| APM 区间 | 动态表情 | 动画表现 | 自动变色档位 |
| --- | :---: | --- | --- |
| `0` | 😴 | 清闲打盹、飘起蓝色 `Zzz` | 主题默认色 |
| `1 – 59` | 😌 | 舒缓呼吸微笑 | 主题默认色 |
| `60 – 79` | 🤨 | 挑眉专注 | 主题默认色 |
| `80 – 119` | 🤨 | 挑眉专注 | 天青 / 深蓝（`80+`） |
| `120 – 159` | 😤 | 鼻孔喷白气 + 轻微发抖 | 天青 / 深蓝（`80+`） |
| `160 – 179` | 😤 | 鼻孔喷白气 + 轻微发抖 | 琥珀橙（`160+`） |
| `180 – 239` | 😡 | 红脸暴怒 + 明显微震 | 琥珀橙（`160+`） |
| `240+` | 🤬 | 红温爆粗 `#$!@` + 高频狂震 | 珊瑚红（`240+`） |

---

## 外观与设置面板

内置 `Obsidian`、`Transparent`、`Frosted Light`、`Cyber Neon` 四套配色主题（默认 `60%` 透明度），支持背景色自定义（色块 / `#RRGGBB` / 系统取色器）、`0%–100%` 透明度滑块与三档紧凑字号，所有改动实时生效并原子写入 `%APPDATA%\KeyBoxer\settings.json`（3 小时峰值历史保存在 `%APPDATA%\KeyBoxer\peak-history.json`）。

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
- **游戏兼容性**：完美支持桌面应用与 **无边框全屏（Borderless Windowed）** 游戏；程序不注入 DirectX/Vulkan 渲染管线，不触发反作弊拦截，因此不会覆盖独占全屏（Exclusive Fullscreen）画面。

---

## 致谢与协议

- 本项目采用 [MIT License](LICENSE) 开源。
- 动态表情资源衍生自 [Google Noto Animated Emoji](https://googlefonts.github.io/noto-emoji-animation/)，遵循 [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) 许可协议。
