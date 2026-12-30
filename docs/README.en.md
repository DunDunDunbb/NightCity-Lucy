# DunGlow

*by DunDunDun*

DunGlow adds a personal opening and an optional wallpaper behind conversations in Codex on Windows 11 x64. Start with Lucy's line-art reveal or a photo or video of your own, then watch your signature appear stroke by stroke.

**[Download DunGlow v1.4.2 for Windows x64](https://github.com/DunDunDunbb/NightCity-Lucy/releases/download/v1.4.2/DunGlow-1.4.2-Win64.zip)** · [Release notes and checksums](https://github.com/DunDunDunbb/NightCity-Lucy/releases/tag/v1.4.2) · [中文](../README.md)

![Looping preview of the built-in Lucy opening and handwritten greeting](opening.webp)

The compressed web preview loops. The opening plays once per eligible launch. The built-in full-screen footage is 3840 × 2160 at 60 FPS.

If you like DunGlow, [give it a star on GitHub](https://github.com/DunDunDunbb/NightCity-Lucy). DunGlow keeps the original NightCity-Lucy repository URL. The optional Star prompt opens the repository and can be dismissed.

## Get started

1. Extract `DunGlow-1.4.2-Win64.zip` to a writable local folder. Open `DunGlow/DunGlow.exe` and keep `Resources` and `预览` beside it. The interface is in Simplified Chinese.
2. In **启动动画** (Opening), edit the greeting, press **F11** for a full-screen preview and **Esc** to return. The **应用背景** (Wallpaper) tab has its own preview. Both work without Codex. **Ctrl+S** saves the current tab.
3. To launch Codex, install the Microsoft Store desktop app for your Windows account. With wallpaper disabled and saved, click **启动 Codex** to save and launch the opening. Enable **下次直接启动** to skip settings next time. Hold **Shift** while opening DunGlow to restore settings access. With wallpaper enabled, quick launch takes you to the wallpaper tab for confirmation.

## Show a wallpaper behind the conversation

> **Use this mode only on a computer you trust.** Each time you confirm a wallpaper launch, DunGlow asks Codex to use a separate profile at `%LOCALAPPDATA%\DunGlow\WallpaperProfile`. You may need to sign in again. This mode requests an **unauthenticated debugging port on `127.0.0.1`**. Other processes on the computer could read or control your session. Removing the wallpaper or closing DunGlow leaves the port open. **Fully quit Codex** to close it, then use the regular Codex icon to return to ordinary launches.

1. Open **应用背景** and enable **使用应用背景**. Choose Lucy, a local JPG or PNG, or an animated GIF. **沿用开屏图** uses the saved opening image or video poster. Keep external files in place because wallpaper settings store the path.
2. Compare **新对话** (New chat) and **阅读中** (Reading). Wallpaper strength starts at 36%. Turn on **聊天时自动调暗** to use a separate reading strength, initially 17%. Adjust the crop focus and frosted panels to taste.
3. Save your work and fully quit any running Codex instance. Select **本次同时播放启动动画** if you want the opening as well. Click **带背景启动** and review the confirmation. Saving settings alone or launching from the regular Codex icon leaves the wallpaper off.
4. Keep that DunGlow window open. Click **应用到本次** to apply changes to this session or **移除当前背景** to remove the style. If a page reload removes the wallpaper, try **应用到本次** again.

![Wallpaper controls and a local Lucy preview](wallpaper.png)

**动态壁纸** adds two layers of drifting snow, cool light and subtle camera motion to still images. GIFs loop on their own. Turning motion off or using reduced motion shows the first frame. GIF limits are 12 MiB, 2–180 frames, 32–2048 pixels per side, up to 2,073,600 pixels per frame and 36 million pixels in total. MP4 playback is available for openings only.

**交互预览** opens `预览/应用背景.html`, an offline example with Lucy and sample conversation text. A live Codex update can change page layouts or block the launch options. A successful style readback alone cannot confirm that the wallpaper is visible. See the [wallpaper notes in Chinese](Wallpaper.md).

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

For the opening alone, enable **静默监听** for this session or **开机自启** for future sign-ins, then click **保存设置**. Both are off by default. The per-user Startup shortcut `DunGlow.lnk` starts only the tray listener. DunGlow leaves Codex and its shortcuts unchanged.

Fully quit Codex and reopen it from its usual icon. The listener waits for a new Codex process to come to the foreground. Switching back to an existing window does not replay the opening. If DunGlow cannot locate the new-chat mark reliably, the opening fades out.

Double-click the tray icon for settings. Right-click to check the last opening, pause or resume. If the icon is missing after sign-in, check **Settings → Apps → Startup** in Windows.

## Updates and migration

Starting with v1.4.2, save pending changes on both tabs. If you launched Codex with a wallpaper, save your work and fully quit that session. Click **更新** in the top bar of either tab to check [GitHub Releases](https://github.com/DunDunDunbb/NightCity-Lucy/releases/latest) for a newer stable version. Checks are manual.

When a new package is available, click **下载** to download the Win64 ZIP. DunGlow verifies its size, GitHub's SHA-256 digest, the file list and the program version. Click **安装并重启** to confirm installation and restart DunGlow. The update preserves personal settings, signatures and media. Closing the update dialog before installation discards the download.

![Manual update controls in DunGlow](update.png)

**Earlier versions need one manual upgrade.**

1. Optionally export a theme from the old version. Right-click its tray icon, select **停用监听并移除自启** and close the settings window. Extract the new ZIP separately and keep the old folder until migration is complete.
2. In the new version, open **主题 → 主题分享**. Under **从旧版本迁移**, click **迁移设置** and select the old `Resources/Welcome.style`. Keep `Welcome.txt`, `Welcome.font` and existing personal data alongside it. For an exported theme use **导入主题 → 选择文件** instead.
3. Preview and save. Configure wallpaper, tray, sign-in and direct-launch options separately.

To share your settings, use **主题 → 主题分享 → 导出主题**. Check **all** custom opening backgrounds and greetings before sharing. The `.dunglow` file includes them even when unused. Select **包含手写笔迹** only if you want to include handwriting. Wallpaper preferences and launch options stay local.

## Privacy and credits

The tray listener subscribes to Windows startup events for Codex. During an opening, DunGlow checks the foreground Codex window's controls and processes frames in memory to detect readiness, theme color and the new-chat mark. Frames may contain visible conversations. DunGlow neither saves nor uploads them. Wallpaper styling uses page layout without requesting conversation text. The separate Codex profile may contain sign-in data. Keep it private. DunGlow stores preferences, backups, imported opening media and playback state in `Resources`. Share the original ZIP to distribute the app.

DunGlow is unsigned, independent software. The AI-generated chibi Lucy artwork is a static app icon. The original opening footage and Codex mark are unchanged. The [MIT license](../LICENSE) covers original code. Character art, video, screenshots, brand assets and third-party fonts have [separate terms](../THIRD_PARTY_NOTICES.md). This project is unaffiliated with OpenAI and the rights holders of *Cyberpunk: Edgerunners* and has no endorsement from them.

[Build and verification](BUILD.md) · [Report an issue](https://github.com/DunDunDunbb/NightCity-Lucy/issues)
