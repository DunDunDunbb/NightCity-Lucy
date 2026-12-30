# DunGlow 软件许可与素材说明

*by DunDunDun*

DunGlow 是独立制作的 Windows 开屏与应用背景工具，与 OpenAI、《赛博朋克：边缘行者》的制作方及相关权利人没有隶属或背书关系。

## 代码

本仓库的原创程序代码、构建脚本、测试和文档文字按 [MIT](LICENSE) 许可发布。DunGlow Ink 的手写路径由程序实现，源文件为 `src/ScriptFace.cs`。分发代码的副本或实质部分时，请保留 MIT 许可中的版权与许可声明。

## 图像、视频和品牌

- Lucy 为《赛博朋克：边缘行者》（Cyberpunk: Edgerunners）中的角色。启动视频、面板帧缓存、内置壁纸、本地交互示例、预览视频与界面截图含角色画面，相关权利归各自权利人所有。
- `assets/dunglow.png` 是 AI 生成的 Q 版 Lucy 静态图标，用于程序和托盘等界面。原开屏视频和 Codex 标志保持不变。
- Codex、OpenAI 名称及相关标志归各自权利人所有。`assets/stroke-paths.json` 和 `assets/native-shell.json` 为衔接界面标志使用的轮廓数据。
- 上述角色、美术、图标、视频、截图与品牌素材不在代码的 MIT 许可范围内。需要另作使用、再分发或用于商业项目时，请自行确认相应的素材授权。发行包不含音乐或 Codex 客户端。

## 个人主题

导入的图片、视频和手写笔迹不因打包为 `.dunglow` 主题而取得本项目的 MIT 许可。主题会包含全部自定义开屏背景及问候语，手写笔迹需单独勾选才会导出。应用背景设置单独保存在本机。分享前请确认有权分享其中的素材，并检查是否含有个人信息。

## 字体

两款随包字体均保留各自的 SIL Open Font License 1.1 及来源记录。仓库构建脚本从校验通过的发布包读取字体和配套许可。

| 字体 | 上游版本 | 压缩包内的许可文件 |
| --- | --- | --- |
| Space Grotesk Medium | [Florian Karsten](https://github.com/floriankarsten/space-grotesk/tree/03507d024a01282884232081fc6011c09ff4e849) | `Resources/Fonts/tech/OFL.txt` |
| Quicksand Medium | [Andrew Paglinawan](https://github.com/andrew-paglinawan/QuicksandFamily/tree/be4b9d638e1c79fa42d4a0ab0aa7fe29466419c7) | `Resources/Fonts/round/OFL.txt` |

每个字体目录内的 `source.txt` 记录字体文件及许可原文的链接和 SHA-256。其余字体仅调用本机已安装字库，不随程序分发。

## 应用背景

应用背景参考 [Codex Dream Skin](https://github.com/Fei-Away/Codex-Dream-Skin/tree/5fd4c3593080e4a8ae76350e0e297744ae5868b6) 的页面选择器、全窗背景分层与原生表面兼容处理。Copyright (c) 2026 Codex Dream Skin Studio contributors。随附完整 [MIT 许可](docs/DreamSkin-LICENSE.txt)。独立编写的 DunGlow 样式使用本地图片，不包含对方安装器、主题图库、赞助内容或脚本运行时。

## 联系

若有素材署名或使用方面的问题，请在[仓库 Issues](https://github.com/DunDunDunbb/NightCity-Lucy/issues) 中提供相关页面、素材位置与需要更正的信息。请勿在公开 Issue 中上传私人聊天记录、个人签名、账户信息或凭据。
