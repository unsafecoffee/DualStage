# 投屏软件

## [⬇ 下载最新版 · Windows x64 免安装版](https://github.com/unsafecoffee/tou-ping/releases/latest/download/tou-ping-win-x64.zip)

[![最新正式版](https://img.shields.io/github/v/release/unsafecoffee/tou-ping?label=latest&color=2563eb)](https://github.com/unsafecoffee/tou-ping/releases/latest) · [版本说明与校验值](https://github.com/unsafecoffee/tou-ping/releases/latest) · [所有版本](https://github.com/unsafecoffee/tou-ping/releases)

下载后**完整解压 ZIP**，双击 `投屏软件.exe` 即可启动。请保留同目录下的 DLL 和 `libvlc` 文件夹。无需单独安装 .NET，放映 PPT 需安装 Microsoft PowerPoint 或 WPS 演示。

投屏软件是一款 Windows 双屏控制台。你可以在电脑上预览下一份素材，同时让大屏继续播放当前内容。音乐独立控制，切换图片或翻阅 PPT 时可以继续播放。

![投屏软件主界面，左侧为素材库，中间为预览，右侧为大屏监看，底部为音乐播放器](docs/main.png)

## 第一次投屏

1. **连接大屏**。按 `Win + P` 选择「扩展」，在软件右上角确认输出显示器。
2. **拖入素材**。把 PPT、图片、视频或音乐拖入窗口，也可以导入整个文件夹。
3. **单击预览**。选择素材不会改变大屏画面。预览 PPT 时可点页码跳转，或用缩略图选页。
4. **点击投屏**。图片和视频直接投放，PPT 可选「从当前页投屏」或「从首页投屏」。选择音频后点击「播放音乐」。

> **想让大屏在切换素材时保持画面？** 右键一张图片，选择「设为默认背景」。点击「结束投屏」会返回背景，未设置时显示黑色。「关闭输出」会退出全屏并露出 Windows 桌面。

## 常用操作

| 想做什么 | 操作 |
| --- | --- |
| 提前准备下一份素材 | 在素材库单击预览，确认后再投屏。右侧始终用于监看当前输出。 |
| 保留 PPT 动画 | 在「设置」里选择 PowerPoint 或 WPS。预览区显示静态页，正式放映由所选软件完成。 |
| 在大屏翻页或批注 | 使用悬浮工具栏。书写后切回「指针」即可点击翻页。触控笔需能在 Windows 中操作目标屏幕。 |
| 保存批注 | 结束或切换前点击「存笔迹」，导出按页编号的 ISF 压缩包。未保存的笔迹会丢失，目前不支持写回 PPT 或重新载入。 |
| 播放视频并保留伴奏 | 右键视频，选择「视频静音」。有声视频上屏时，独立音乐会自动暂停。预览视频默认静音。 |
| 设置视频结束画面 | 右键视频，可选恢复背景、停留末帧、循环播放或黑屏。底栏会显示实际状态。 |
| 换一台电脑使用 | 在「工程」菜单打包 ZIP，在另一台电脑选择「打开工程或导入 ZIP」。外链文件、字体和办公软件需另行准备。 |

### 主控窗口快捷键

| 按键 | 功能 |
| --- | --- |
| `Page Up` / `Page Down` | PPT 上一步 / 下一步 |
| `F8` | 黑屏 / 恢复画面 |
| `F9` | 结束当前展示，返回默认背景 |
| `F10` | 内置播放器静音 / 恢复声音，PowerPoint 和 WPS 的声音由各自软件控制 |

## 使用前注意

- **工程保存**。导入时会复制素材，工程默认自动保存在 `%LOCALAPPDATA%\TouPing\Projects`。移除素材不会删除磁盘文件，打包时会排除已移除素材。仅打开可信来源的工程和文稿。
- **屏幕变化**。主控窗口与目标屏幕重合时，开启输出会自动移动主控窗口。显示器配置变化后，程序会关闭输出，请重新确认设备。
- **现场排练**。监看画面可能包含其他置顶窗口。正式使用前请在现场设备上检查触控、动画、嵌入音视频和试听设备。视频按原比例解码，最高 1920 × 1080，格式支持取决于解码组件。

<details>
<summary>验证范围与已知限制</summary>

已在 1920 × 1080 扩展屏上用 PowerPoint 和 WPS 测试指定页起播、翻页、切换窗口、预览其他素材，以及主控结束和原生退出。还测试了工程迁移、图片切换、音乐独立播放、视频首帧预览、跳转和结束状态。

放映窗口识别依赖办公软件版本，无法唯一定位时会提示失败。其他显示组合、真实笔输入、监看延迟、复杂动画与嵌入媒体、音频设备隔离和热插拔恢复尚未充分验证。程序无法保证遮挡所有系统提示或应用崩溃后的桌面。

</details>

<details>
<summary>从源码构建与运行测试</summary>

在 Windows 上安装 .NET 10 SDK，在仓库根目录执行以下命令构建 WPF 自包含版本。

```powershell
dotnet publish TouPing.csproj -c Release -o dist/Windows
```

如需生成带许可文件和 SHA-256 校验值的完整压缩包，请在 PowerShell 7 中运行 `./Build-Release.ps1 -Version 1.2.3`，将示例版本替换为实际版本。维护者推送 `v主版本.次版本.修订号` 格式的标签后，GitHub Actions 会编译并发布正式版。推送到 main 或手动运行工作流只验证构建，不发布。

`Desk.cs` 和 `Main.xaml` 管理控制台，`Project.cs` 负责工程读写，`Output.cs` 和 `Player.cs` 控制媒体输出，`Slides.cs` 和 `Picker.cs` 负责原生放映、批注和选页。

| 启动参数 | 测试内容 |
| --- | --- |
| `--test` | 窗口、工程迁移、媒体预览和输出层自测 |
| `--test video-end <视频路径> <背景图路径>` | 离屏验证五种结束状态，建议使用 5 至 10 秒 MP4 |
| `--test slides` | 使用 PowerPoint 生成临时 PPTX 并测试 |
| `--test wps <测试文稿路径>` | 使用 WPS 测试同一份文稿 |
| `--test dual <三色测试文稿路径>` 或 `--test dual wps <三色测试文稿路径>` | 使用指定三页三色文稿验证实际双屏输出、切换焦点、翻页和退出 |

办公软件测试可能短暂全屏。双屏测试会占用副屏、切换前台窗口并可能点击测试窗口标题栏，请在非演示期间执行。结果见 `%LOCALAPPDATA%\TouPing\check.txt`，异常见同目录的 `error.log`。

</details>

## 许可与第三方组件

本项目原创代码及文档采用 [MIT + No Capture License 1.1](LICENSE)（`LicenseRef-MITNC-1.1`）。这是源码可用许可，未获 OSI 认可。NC 指 No Capture，允许未被排除的使用者商用。

第三方组件保留各自许可。Windows 包包含 [.NET 10 运行时](https://github.com/dotnet/runtime)、[LibVLCSharp 3.10.2](https://code.videolan.org/videolan/LibVLCSharp) 和 [VideoLAN.LibVLC.Windows 3.0.24](https://code.videolan.org/videolan/vlc)。LibVLC 及其绑定以动态库方式加载，可使用接口兼容的替代版本。详见随包许可。未包含 Microsoft Office 或 WPS。
