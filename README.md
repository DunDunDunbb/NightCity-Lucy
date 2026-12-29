# NightCity Lucy

给 Windows 版 Codex 加一段冰蓝色开场。Lucy 的线稿逐渐显色，镜头收暗，Codex 标志和你的手写签名依次浮现。窗口准备好后，动画自然淡出。

**[下载 Windows 11 x64 便携版 · 88 MB](https://github.com/DunDunDunbb/NightCity-Lucy/releases/download/v1.1.0/NightCity-Lucy-1.1-Win64.zip)**　·　[发布记录](https://github.com/DunDunDunbb/NightCity-Lucy/releases/latest)　·　[构建源码](docs/BUILD.md)　·　[English](docs/README.en.md)

![从 Lucy 蓝色线稿到冰蓝原画，再到 Codex 标志和手写欢迎语的动画预览](docs/opening.webp)

*上图为压缩后的循环预览。实际开屏只播放一次。压缩包附带 4K 60 FPS 无声样片，片尾用纯色背景演示图标落点。*

## 第一次用，三步就好

1. **下载** [NightCity-Lucy-1.1-Win64.zip](https://github.com/DunDunDunbb/NightCity-Lucy/releases/download/v1.1.0/NightCity-Lucy-1.1-Win64.zip)，完整解压到可写的本地文件夹。GitHub 的 `Source code` 压缩包仅供开发使用。
2. **双击 `NightCity.exe`**，把默认的 `Welcome ：）` 改成你的名字。按 **F11** 全屏试播，按 **Esc** 返回。试播无需安装或打开 Codex。
3. **启动 Codex**。先安装并登录 Windows 桌面版 Codex，再从 NightCity 面板点击「启动 Codex」。想下次直接播放，勾选「下次直接启动」并保存。以后从 `NightCity.exe` 进入，按住 **Shift** 再双击即可回到设置。

原来的 Codex 图标仍然直接打开官方应用。NightCity 是独立的非官方启动器，不修改客户端、不注册开机启动项或后台服务。

## 把欢迎语换成自己的签名

![NightCity 设置面板，左侧有两种开场，右侧可以编辑欢迎语、字体、动效、字号和颜色](docs/studio.png)

| 设置 | 可以怎么调 |
| --- | --- |
| 开场 | 线稿显色，预览约 6.38 秒。冰蓝原画，预览约 4.58 秒。实际入场等待窗口就绪 |
| 欢迎语 | 一行，最多 40 个字符。可隐藏，重新开启会保留输入 |
| 字体 | 10 款可选。连笔签名、Space Grotesk、Quicksand 随包提供，其他字体依赖系统字库 |
| 文字动效 | 逐笔写入、轻盈上浮、柔和淡入 |
| 颜色和大小 | 冰蓝、薄荷、暮紫、珍珠白、暖杏。字号可调至 75%–145% |
| 预览 | 单击画面播放或暂停，拖动进度条定位。输入框中按回车可单独重播文字，Ctrl+S 保存 |

喜欢一笔一划写出来的感觉，试试「连笔签名」和「逐笔写入」。英文字母、数字及常用标点使用手绘路径。汉字和其他字体先描绘字形轮廓，再渐渐填色。

## 常见问题

**为什么没对齐到新对话图标？**

空白新对话里，如果能连续定位到原生图标，动画会向它靠拢。在已有对话、布局变化或无法可靠定位时，程序会柔和淡出。请让 Codex 在开屏时保持前台。

**为什么「启动 Codex」按钮是灰色的？**

启动需要本机已安装受支持的 Windows 版 Codex。先从原图标登录一次，确认能正常使用。只有预览需求时，可以直接打开包内的 `预览.mp4`。

**画面清晰度和帧率如何？**

面板使用缩小的画面缓存，方便拖动。全屏试播和开屏读取 3840 × 2160、60 FPS 的片源，实际清晰度与流畅度取决于显示器、系统媒体组件、显卡和负载。无需 Wallpaper Engine。

**提示缺少资源，或者无法保存？**

请先完整解压，保留 `NightCity.exe` 旁的 `Resources` 文件夹。配置保存在本地，请使用有写权限的普通文件夹。此版本为未签名的 x64 便携程序，可在 [发布页](https://github.com/DunDunDunbb/NightCity-Lucy/releases/tag/v1.1.0) 核对 SHA-256。

**会读取我的对话吗？**

正常启动时，程序在本机检查目标窗口的控件状态，并在内存中分析窗口画面以判断就绪状态、主题色和标志位置。窗口里可能出现的对话内容不会保存或上传。预览使用随包素材。配置和上一份备份保存在 `Resources`，分享时请发送原始 ZIP。

## 开发与反馈

- [从源码编译、离线检查和播放测试](docs/BUILD.md)
- [反馈问题](https://github.com/DunDunDunbb/NightCity-Lucy/issues) 时请附上 Windows 版本、屏幕缩放、出现问题的步骤，以及问题发生在面板、试播还是启动阶段。请先遮住截图中的个人信息。
- 原创代码使用 [MIT 许可证](LICENSE)。Lucy 画面、视频、相关标志及第三方字体另见 [素材与授权说明](THIRD_PARTY_NOTICES.md)。本项目与 OpenAI 及相关作品权利人无隶属或背书关系。
