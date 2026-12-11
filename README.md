# KeyBoxer

Windows 原生极简键盘 APM 桌面悬浮窗（C# WPF / .NET 9）。

## 核心特性

- **全局键盘频率统计**：基于 Win32 Raw Input（`RIDEV_INPUTSINK`）后台监听，仅计数按键频率，不记录、不展示任何具体按键字符。
- **自动连发去重与平滑显示**：按物理键过滤长按自动连发（含 1.5s 防卡键自恢复），支持 `5 / 10 / 30 / 60` 秒滑动窗口与指数平滑缓动。
- **极简置顶悬浮窗**：无边框纯数字显示，隐藏出任务栏与 `Alt+Tab`，置顶且不抢占当前前台窗口焦点，支持左键自由拖动与多屏防丢失钳位。
- **主题与背景微调**：内置 `Obsidian`、`Minimal Transparent`、`Frosted Light`、`Cyber Neon` 四套配色主题，支持自定义背景色（快捷色块 / `#RRGGBB` / 系统取色器）、`0%–100%` 透明度与字号档位实时生效。
- **托盘与穿透锁定**：支持系统托盘图标与右键菜单，可一键切换“锁定位置并鼠标穿透”、重置位置与 Windows 开机自启，配置自动保存至 `%APPDATA%\KeyBoxer\settings.json`。

## 构建、测试与运行

需要 `.NET 9 SDK`（Windows）。如通过 `dotnet-install.ps1` 安装在用户目录，请使用 `%LOCALAPPDATA%\Microsoft\dotnet\dotnet.exe`：

```powershell
# 运行全部单元测试
dotnet test KeyBoxer.sln

# 编译 Release 版本
dotnet build KeyBoxer.sln -c Release

# 启动悬浮窗
.\src\KeyBoxer\bin\Release\net9.0-windows\KeyBoxer.exe
```

## 使用说明与边界

- **拖动与设置**：左键按住悬浮窗任意位置自由拖动；右键悬浮窗或双击/右键系统托盘图标即可打开设置弹窗。
- **鼠标穿透解除**：开启“锁定并鼠标穿透”后，悬浮窗不再拦截鼠标点击，可通过右下角系统托盘菜单随时解除。
- **提权窗口与独占全屏**：普通权限下受 Windows UIPI 限制无法捕获管理员提权窗口的按键（如有需要请以管理员身份运行 KeyBoxer）；叠加层兼容桌面与无边框全屏游戏，不注入 DirectX/Vulkan，因此不覆盖独占全屏画面。
