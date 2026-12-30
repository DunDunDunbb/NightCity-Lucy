# 从源码构建 DunGlow

## Windows 11 x64

使用 64 位 Windows PowerShell 5.1 或 PowerShell 7。构建脚本会调用系统自带的 .NET Framework 4.8 系列编译器、WPF、MSBuild 和 Windows 运行时元数据。编译不需要安装 Codex 或 Visual Studio。实际播放需要可交互的桌面会话、Windows 媒体组件和 H.264 解码能力。

### 从干净的工作目录开始

建议把仓库放在较短的本机路径，例如 `D:\src\NightCity-Lucy`。主题测试会在单独的临时目录中导入图片，文件名包含完整的 SHA-256。如果看到 `MAX_PATH` 警告，随后在 `SceneLibrary.Collect` 出现找不到路径的错误，请在更短的目录重新运行测试。便携版导入背景也建议避开层级过深的目录。

```powershell
git clone https://github.com/DunDunDunbb/NightCity-Lucy.git
Set-Location NightCity-Lucy
.\build.ps1 -Test
```

完整构建包含启动动画和应用背景。入口为 `app\DunGlow.exe`，请保留整个 `app` 目录。两个可执行文件和交互预览均由本仓库源码生成。`-Test` 不会激活 Codex。

脚本依次在 `work` 和仓库上两级目录查找 `DunGlow-1.4.2-Win64.zip`。如果找不到，脚本会将 [v1.4.2 通用包](https://github.com/DunDunDunbb/NightCity-Lucy/releases/download/v1.4.2/DunGlow-1.4.2-Win64.zip) 下载到 `work`。首次下载和后续使用都会核对压缩包的 SHA-256。遇到校验失败时，重新下载同版本原包并用 `-Package` 指定正确文件。

脚本从已验证的发布包中读取开屏视频、帧缓存、字体和许可说明。内置壁纸由 `tools\Resources.ps1` 从包内唯一的 `DunGlow/预览/应用背景.html` 提取。预览文件解压上限为 4 MiB。脚本仅读取固定的壁纸字段，校验 PNG 的 SHA-256 后将其缓存到 `work\wall-from-package.png`。无需单独下载原图。构建不会执行下载包中的程序、脚本或网页。

### 离线构建

提前准备 v1.4.2 原包，在仓库根目录运行以下命令。请将路径换成本机文件位置。

```powershell
.\build.ps1 -Package "$HOME\Downloads\DunGlow-1.4.2-Win64.zip" -Test
```

如果手头只有已支持的旧版素材包，例如 v1.3.0 或 v1.2.3，还可配合已有的原始壁纸构建。`-WallpaperImage` 仅接受构建脚本指定的原图哈希。使用旧包时省略该参数只构建开屏功能。要在使用过程中更换个人图片，请在完整版本的「应用背景」中选择图片。

```powershell
.\build.ps1 -Package "$HOME\Downloads\DunGlow-1.3.0-Win64.zip" -WallpaperImage "D:\art\Lucy.png" -Test
```

脚本会保留已有的本地欢迎语与设置。请在全新的目录验证出厂默认值。请勿将 `app`、`work` 或 `proof` 目录提交到仓库，里面可能含有个人配置、备份和测试截图。

### 验证

| 命令 | 检查范围 |
| --- | --- |
| `.\build.ps1 -Test` | 资源完整性、面板离屏渲染、配置保存与回滚、主题校验、签名时序、随机列表、按日播放、版本响应解析、文字布局、笔迹进度、模拟窗口就绪状态、深浅主题图标定位、静态帧与延迟绘制、监听事件去重与隔离目录下的登录快捷方式 |
| `.\build.ps1 -Playback` | 包含上一行检查，另在桌面外运行设置面板、全屏试播、两种开场、淡出透明度测试。测试窗口只采集自己创建的图层 |
| `.\app\DunGlow.exe --check` | 检查本地资源及面板渲染，不显示窗口，不启动 Codex，成功退出码为 0 |
| `.\app\DunGlow.exe --check-background` | 完整版额外检查本机商店版 Codex 注册信息、预览文件及背景样式，不启动 Codex。未安装受支持版本时可单独使用 `--check` 验证构建 |

`-Playback` 需要本机媒体解码、桌面合成与 Windows 窗口采集可用，适合在登录后的 Windows 11 交互会话中执行。`EditorFlow` 使用独立的空白配置和测试素材串联背景导入、签名、全屏试播、主题导入、保存及重新打开。测试把外部链接重定向到断言，不启动浏览器。检查结果位于 `proof`。`LiveLayerCheck-ink.txt` 记录实际使用的播放路径、线稿段采到的不同画面数、最大采样间隔及超过 25 毫秒的次数。采样结果也会受到系统负载和显示器刷新率的影响。以上测试不等同于在真实客户端里完成侧栏点击和输入验证。

### 对照正式版与源码构建

在 v1.4.2 源码目录构建完整版后，可以用 Python 3.9 或更新版本核对正式包。脚本只读取文件，无需第三方 Python 库。

```powershell
python .\tests\compare_release.py "$HOME\Downloads\DunGlow-1.4.2-Win64.zip"
```

脚本先核对原包 SHA-256 和 22 个文件，检查示例、交互预览、说明与默认值，再校验两个版本的主程序都引用了各自的播放器。比较时在内存中排除编译时间、模块 ID 和相应的播放器摘要。编译器或系统资源版本不同也可能导致差异。发布时测试使用的桌面 C# 编译器版本为 `14.8.10001.0`。

### 打包便携版

使用干净的完整构建，选择 `app` 之外的绝对输出目录。打包不会联网或发布。

```powershell
.\tools\Pack-Release.ps1 -App .\app -Output D:\releases\DunGlow-1.4.2
```

脚本按主程序版本生成 `DunGlow-1.4.2-Win64.zip` 和 `SHA256SUMS.txt`。压缩包只有一个顶层 `DunGlow` 目录。脚本按清单读取 19 个必需文件，另可包含 `预览.mp4`、`预览\冰蓝飘雪-本地示例-1080p60.mp4` 和 `预览\应用背景设置示例.png`。发布前请检查自己提供的示例中是否包含私人内容。三项 `Welcome` 配置必须与 `defaults` 完全一致。已有输出不会覆盖，配置、运行日志和快捷方式不会自动加入压缩包。

### 托盘与登录项

常规测试只在隔离目录测试快捷方式，默认不会更改登录项。命令行操作针对当前文件夹。请在固定目录中使用。

| 参数 | 效果 |
| --- | --- |
| `--settings` | 忽略快速启动偏好，打开设置 |
| `--watch` | 只运行本次托盘监听，已有实例时返回 11 |
| `--enable-watch` | 开启监听并为当前用户创建登录快捷方式 |
| `--check-watch` | 只读。0 代表监听和自启正常，20 未运行，21 未连接，22 暂停，23 缺少匹配的登录项，24 系统禁用，25 操作失败 |
| `--check-landing` | 仅读取本次托盘会话内的最近一次结果。0 已对齐，30 暂无记录，31 播放中，33 无图标，34 未稳定，35 没有有效画面，36 界面未就绪，37 前台改变，38 交接未确认，39 资源不可用，40 等待超时，41 当天已播放 |
| `--exit-tray` | 退出当前监听，保留登录项 |
| `--disable-watch` | 停止监听，移除指向当前程序的登录项 |

订阅范围为 AppModel-Runtime/Admin 的 Codex 应用事件 201。监听器忽略启动前的历史记录，并检查进程创建时间、包身份、用户会话和前台窗口。它不会在登录时激活 Codex，不改系统服务。已有的其他程序启动项应由用户自行处置。

## 项目结构

| 位置 | 用途 |
| --- | --- |
| `src/Studio.xaml`、`src/Studio.cs`、`src/PersonalStudio.cs` | 设置面板、播放控制与快捷键 |
| `src/SignaturePad.cs`、`src/RecordedInk.cs` | 记录本地笔迹和采样时间，合并可选文字 |
| `src/SceneProfile.cs`、`src/SceneLibrary.cs`、`src/ThemePack.cs` | 个性化设置、媒体导入和主题包校验 |
| `src/StudioScene.cs`、`src/Windows/SceneVisual.cs` | 自定义背景的面板预览和原生全屏绘制 |
| `src/OpeningPolicy.cs` | 时段、频率和随机背景 |
| `src/ReleaseCheck.cs`、`src/UpdateStudio.cs`、`src/UpdateArchive.cs`、`src/UpdateInstaller.cs` | 手动检查正式版、下载校验、安装确认、文件替换与失败回退 |
| `src/ScriptFace.cs`、`src/StrokePlan.cs`、`src/LetterMotion.cs` | 手绘字迹、轮廓、布局及动画时间轴 |
| `src/WelcomePlayer.cs`、`src/WelcomeLayer.cs` | 4K 视频、透明图层与就绪后交接 |
| `src/Windows/FramePresenter.cs` | 线稿开场的 D3D11 共享纹理与三缓冲显示，设备不兼容时回到系统视频表面 |
| `src/StudioPlayer.cs`、`src/StudioSurface.cs` | 本地试播和快速拖动预览 |
| `src/Windows` | 登录快捷方式、托盘监听、进程校验、窗口状态、标志定位、主题色与桌面合成 |
| `src/Wallpaper`、`tests/Wallpaper` | 应用背景、图片处理与隔离测试。详见[背景构建和验证说明](Wallpaper.md) |
| `defaults`、`assets` | 出厂配置、使用说明与标志轮廓数据 |
| `tools`、`tests` | 构建素材读取、图标生成和检查程序 |

## Build in English

Use a short local checkout path such as `D:\src\NightCity-Lucy`. Theme tests stage images under their SHA-256 filenames. If you see a `MAX_PATH` warning followed by a missing path in `SceneLibrary.Collect`, rerun the build in a shorter directory.

On an interactive Windows 11 x64 machine, run `.\build.ps1 -Test` in 64-bit Windows PowerShell 5.1 or PowerShell 7. The script uses the .NET Framework desktop compiler and WPF to build both executables from this checkout. Keep the entire `app` folder and launch `app\DunGlow.exe`.

The default build includes the startup animation and in-app wallpaper. The build looks for `DunGlow-1.4.2-Win64.zip` in `work` and two levels above the checkout. It downloads the pinned GitHub release if needed, verifies the archive SHA-256, and reads only the selected media, fonts and notices. It reads the wallpaper field from the bundled HTML preview as data, verifies the PNG digest, and caches it under `work`. No downloaded program, script or page runs during the build. For offline builds use `.\build.ps1 -Package <path-to-v1.4.2-zip> -Test`. With a supported older archive such as v1.3.0, also supply `-WallpaperImage <original-png-path>` for a full build.

For a local desktop with H.264 decoding and window capture available, `.\build.ps1 -Playback` also runs offscreen playback and UI checks without launching Codex. Real-world window focus, sidebar clicks and typing require a separate live test with Codex. To package a clean build, run `.\tools\Pack-Release.ps1 -App .\app -Output D:\releases\DunGlow-1.4.2`. The packer verifies the default greeting files and every decompressed entry before writing the ZIP and `SHA256SUMS.txt`.
