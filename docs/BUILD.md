# 从源码构建 NightCity Lucy

## Windows 11 x64

使用 64 位 Windows PowerShell 5.1 或 PowerShell 7。构建脚本会调用系统自带的 .NET Framework 4.8 系列编译器、WPF、MSBuild 和 Windows 运行时元数据。编译不需要安装 Codex 或 Visual Studio。实际播放需要可交互的桌面会话、Windows 媒体组件和 H.264 解码能力。

### 从干净的工作目录开始

```powershell
git clone https://github.com/DunDunDunbb/NightCity-Lucy.git
Set-Location NightCity-Lucy
.\build.ps1 -Test
```

构建产物在 `app\NightCity.exe`。保留旁边的 `Resources` 文件夹。脚本只执行自行构建的程序，测试不会激活 Codex。首次构建会下载约 88 MiB 的 [v1.1.0 通用包](https://github.com/DunDunDunbb/NightCity-Lucy/releases/tag/v1.1.0) 到 `work`，核对 SHA-256 后仅读取动画、面板帧缓存、两款字体及其许可文件。面板和播放器均由本仓库代码编译。

如果已有原包，可直接离线构建。请把下面的路径换成本机 ZIP 的实际位置。

```powershell
.\build.ps1 -Package "$HOME\Downloads\NightCity-Lucy-1.1-Win64.zip" -Test
```

脚本会保留已有的本地欢迎语与设置。请在全新的目录验证出厂默认值。请勿将 `app`、`work` 或 `proof` 目录提交到仓库，里面可能含有个人配置、备份和测试截图。

### 验证

| 命令 | 检查范围 |
| --- | --- |
| `.\build.ps1 -Test` | 资源完整性、面板离屏渲染、配置保存与回滚、文字布局、笔迹进度与模拟窗口就绪状态 |
| `.\build.ps1 -Playback` | 包含上一行检查，另在桌面外运行设置面板、全屏试播、两种开场、淡出透明度测试。测试窗口只采集自己创建的图层 |
| `.\app\NightCity.exe --check` | 检查本地资源及面板渲染，不显示窗口，不启动 Codex，成功退出码为 0 |

`-Playback` 需要本机媒体解码、桌面合成与 Windows 窗口采集可用，适合在登录后的 Windows 11 交互会话中执行。检查结果位于 `proof`。以上测试不等同于在真实客户端里完成侧栏点击和输入验证。

有 Python 3.9 或更新版本时，还可用下面的只读脚本对比本机构建与 v1.1.0 发布包。此步骤不依赖第三方 Python 库。

```powershell
python .\tests\compare_release.py "$HOME\Downloads\NightCity-Lucy-1.1-Win64.zip"
```

脚本先核对原包 SHA-256，再校验两个版本的主程序都引用了各自的播放器。比较时在内存中排除编译时间、模块 ID 和相应的播放器摘要。编译器或系统资源版本不同也可能导致差异。发布时测试使用的桌面 C# 编译器版本为 `14.8.10001.0`。

## 项目结构

| 位置 | 用途 |
| --- | --- |
| `src/Studio.xaml`、`src/Studio.cs` | 设置面板、播放控制与快捷键 |
| `src/ScriptFace.cs`、`src/StrokePlan.cs`、`src/LetterMotion.cs` | 手绘字迹、轮廓、布局及动画时间轴 |
| `src/WelcomePlayer.cs`、`src/WelcomeLayer.cs` | 4K 视频、透明图层与就绪后交接 |
| `src/StudioPlayer.cs`、`src/StudioSurface.cs` | 本地试播和快速拖动预览 |
| `src/Windows` | Windows 窗口状态、标志定位、主题色与桌面合成 |
| `defaults`、`assets` | 出厂配置、使用说明与标志轮廓数据 |
| `tools`、`tests` | 构建素材读取、图标生成和检查程序 |

## Build in English

On an interactive Windows 11 x64 machine, run `.\build.ps1 -Test` in a 64-bit PowerShell session. The script uses the .NET Framework desktop compiler and WPF. It downloads the pinned v1.1.0 ZIP once for media, fonts and their notices. Pass `-Package <local-zip-path>` to build offline. It compiles both executables from this checkout. The output is `app\NightCity.exe`.

For a local desktop with H.264 decoding and window capture available, `.\build.ps1 -Playback` also runs offscreen playback and UI checks without launching Codex. The optional Python comparison above checks the release against a build made with the same compiler. Real-world window focus, sidebar clicks and typing require a separate live test with Codex.
