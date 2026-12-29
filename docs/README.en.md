# DunGlow

*by DunDunDun*

DunGlow adds a personal opening to Codex on Windows 11 x64. Start with Lucy's line-art reveal or a photo or video of your own, then watch your signature appear stroke by stroke.

**[Download DunGlow v1.3.0 for Windows x64](https://github.com/DunDunDunbb/NightCity-Lucy/releases/download/v1.3.0/DunGlow-1.3.0-Win64.zip)** · [Release notes and checksums](https://github.com/DunDunDunbb/NightCity-Lucy/releases/tag/v1.3.0) · [中文](../README.md)

![Looping preview of the built-in Lucy opening and handwritten greeting](opening.webp)

The web preview loops. The ZIP includes a silent 4K60 sample, `预览.mp4`, with a neutral background to illustrate the transition to Codex.

If you like DunGlow, [give it a star on GitHub](https://github.com/DunDunDunbb/NightCity-Lucy). The optional in-app prompt only opens the repository. You can dismiss it for this installation.

## Get started

1. Extract the entire ZIP to a writable local folder. Open `DunGlow/DunGlow.exe` and keep `Resources` beside it. The interface is in Simplified Chinese.
2. Edit the greeting, then press **F11** for a full-screen preview and **Esc** to return. Previewing works without Codex. Press **Ctrl+S** to save.
3. To launch Codex, install and sign in to the Windows desktop app first. Click **启动 Codex** to save and launch. Enable **下次直接启动** and save to skip settings next time. Hold **Shift** while opening DunGlow to return to settings.

## Make it yours

![DunGlow settings with the opening preview and greeting controls](studio.png)

| Control | What to try |
| --- | --- |
| **线稿显色** / **冰蓝原画** | Preview the line-art reveal (6.38 seconds) or portrait (4.58 seconds). Both use the original silent 4K60 footage. Actual timing depends on Codex and your hardware. |
| **欢迎语** | Type one line of up to 40 characters. Choose from ten fonts, five colors and three animations. Press **Enter** in the text box to replay the greeting. |
| **手写签名** | Draw with a mouse or pen and click **回放笔迹** to replay your strokes in order and at their relative speeds. Leave **启用手写签名** on and select **同时显示欢迎语** to show text alongside the signature. |
| **我的背景** | Add up to six local JPG, PNG or MP4 files. DunGlow keeps up to the first 4.1 seconds of video as a muted clip and uses a still image if playback cannot start. Your originals stay intact. |
| **背景库 → 随机播放** | Turn on shuffle, then check at least two backgrounds. With two or more available, shuffle skips the last one played. Previews use the selected scene. |
| **播放设置 → 分时问候** | Write a greeting for each local time slot. They start at 05:00, 11:00, 17:00 and 23:00. |
| **播放设置 → 播放频率** | Choose **每次启动** for every launch or **每天首次** for once per local day. Previews do not count. |

Click **返回预览** to try changes before saving, or **保存并返回** to save immediately.

The **连笔签名** font uses DunGlow Ink paths for Latin letters, digits and common punctuation. Chinese characters and other typefaces use an outline and fill. Space Grotesk and Quicksand are included. The remaining fonts depend on Windows.

## Keep using the Codex icon

Enable **静默监听** for this session or **开机自启** for future sign-ins, then click **保存设置**. Both are off by default. The per-user Startup shortcut `DunGlow.lnk` starts only the tray listener. DunGlow leaves Codex and its shortcuts unchanged.

Fully quit Codex and reopen it from its usual icon. The listener waits for a new Codex process to come to the foreground. Switching back to an existing window does not replay the opening. If DunGlow cannot locate the new-chat mark reliably, the opening fades out.

Double-click the tray icon for settings. Right-click to check the last opening, pause or resume. If the icon is missing after sign-in, check **Settings → Apps → Startup** in Windows.

## Share a theme or upgrade

- **Export.** Open **主题与更新 → 主题分享**. Review **all** custom backgrounds and greetings before sharing. The `.dunglow` file includes them even when unused, along with styling and playback preferences. Select **包含手写笔迹** only if you want to include your handwriting, then click **导出主题**. Original file paths, tray, sign-in and direct-launch options stay local.
- **Check for updates.** Under **主题与更新 → 关于与更新**, click **检查更新** to query GitHub for the latest stable release. DunGlow never downloads or installs an update automatically.
- **Upgrade.** Before moving or replacing the old folder, right-click its tray icon, select **停用监听并移除自启** and close the settings window. Extract the new ZIP separately. Keep the old folder until you finish migrating.
- **Restore.** Open **主题与更新 → 主题分享**. Under **从旧版本迁移**, click **迁移设置** and select the old `Resources/Welcome.style`. If you exported a theme, use **导入主题 → 选择文件** instead. Preview, save and re-enable the listener if desired.

## Privacy and credits

The tray listener subscribes to Windows startup events for Codex. During an opening, DunGlow checks the foreground Codex window's controls and processes frames in memory to detect readiness, theme color and the new-chat mark. Frames may contain visible conversations. DunGlow neither saves nor uploads them. Settings, backups, imported media and playback state live in `Resources`. Share the original ZIP to distribute the app.

DunGlow is unsigned, independent software. The AI-generated chibi Lucy artwork is a static app icon. The original opening footage and Codex mark are unchanged. The [MIT license](../LICENSE) covers original code. Character art, video, screenshots, brand assets and third-party fonts have [separate terms](../THIRD_PARTY_NOTICES.md). This project is unaffiliated with OpenAI and the rights holders of *Cyberpunk: Edgerunners* and has no endorsement from them.

[Build and verification](BUILD.md) · [Report an issue](https://github.com/DunDunDunbb/NightCity-Lucy/issues)
