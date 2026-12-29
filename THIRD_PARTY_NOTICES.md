# 软件许可与素材说明

NightCity Lucy 是独立制作的 Windows 启动工具。项目与 OpenAI、《赛博朋克：边缘行者》的制作方及相关权利人没有隶属或背书关系。

## 代码

本仓库的原创程序代码、构建脚本、测试和文档文字按 [MIT](LICENSE) 许可发布。NightCity Ink 的手写路径由程序实现，源文件为 `src/ScriptFace.cs`。MIT 许可中的版权与许可声明需随代码的副本或实质部分保留。

## 图像、视频和品牌

- Lucy 为《赛博朋克：边缘行者》（Cyberpunk: Edgerunners）中的角色。启动视频、面板帧缓存、预览视频与界面截图含角色画面，相关权利归各自权利人所有。
- Codex、OpenAI 名称及相关标志归各自权利人所有。`assets/stroke-paths.json` 和 `assets/native-shell.json` 为衔接界面标志使用的轮廓数据。
- 上述角色、美术、视频与品牌素材不在代码的 MIT 许可范围内。需要另作使用、再分发或用于商业项目时，请自行确认相应的素材授权。发行包不含音乐或 Codex 客户端。

## 字体

两款随包字体均保留各自的 SIL Open Font License 1.1 及来源记录。仓库构建脚本只从相同校验值的发布包读取字体和配套许可。

| 字体 | 上游版本 | 压缩包内的许可文件 |
| --- | --- | --- |
| Space Grotesk Medium | [Florian Karsten](https://github.com/floriankarsten/space-grotesk/tree/03507d024a01282884232081fc6011c09ff4e849) | `Resources/Fonts/tech/OFL.txt` |
| Quicksand Medium | [Andrew Paglinawan](https://github.com/andrew-paglinawan/QuicksandFamily/tree/be4b9d638e1c79fa42d4a0ab0aa7fe29466419c7) | `Resources/Fonts/round/OFL.txt` |

每个字体目录内的 `source.txt` 记录字体文件及许可原文的链接和 SHA-256。其余字体仅调用本机已安装字库，不随程序分发。

## 联系

若有素材署名或使用方面的问题，请在仓库 Issues 中提供相关页面、素材位置与需要更正的信息。请勿在公开 Issue 中上传私人聊天记录、账户信息或凭据。
