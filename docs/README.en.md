# NightCity Lucy

An unofficial Windows 11 x64 launcher for Codex with a Lucy opening sequence and a customizable handwritten greeting.

**[Download Windows 11 x64 · v1.2.3 (86 MiB)](https://github.com/DunDunDunbb/NightCity-Lucy/releases/download/v1.2.3/NightCity-Lucy-1.2.3-Win64.zip)** · [Releases](https://github.com/DunDunDunbb/NightCity-Lucy/releases/latest) · [中文](../README.md)

![Compressed preview of the ink reveal, portrait and handwriting](opening.webp)

The web preview loops. The launcher plays the opening once and waits for the Codex window. The ZIP includes a silent 4K60 MP4 with a neutral background at the end to illustrate the handoff.

## Quick start

1. Extract the full ZIP to a writable local folder. Keep `Resources` next to `NightCity.exe`. The GitHub source archives are for developers.
2. Run `NightCity.exe`. The interface is in Simplified Chinese. Edit the greeting, press **F11** to preview, and use **Esc** to return. Preview works without Codex.
3. To launch, first install and sign in to the Codex Windows desktop app. Click **启动 Codex** in NightCity. To go straight to the opening on future runs, enable **下次直接启动** and click **保存设置**. Hold **Shift** while opening NightCity to return to the settings panel.

## Launch from the Codex icon

Enable **静默监听** for this session or **开机自启** to include future sign-ins, then click **保存设置**. Both are off by default. The shortcut in the current user's Startup folder runs `NightCity.exe --watch` without starting Codex. The original app and its shortcuts stay unchanged.

Fully quit Codex and launch it from its normal icon. The tray app subscribes to Windows AppModel startup events for the Codex desktop package and waits for the new main process to own the foreground. Returning to an existing window does not replay the opening. Double-click the moon icon for settings. Right-click for pause, resume or exit. Choose **停用监听并移除自启** before moving or deleting the folder. If the tray icon does not appear after login, check the Windows Startup Apps list.

To upgrade, turn off the old listener and its login shortcut using **停用监听并移除自启**, close the settings panel and extract the new ZIP to a separate folder. Before launching it, you can copy `Welcome.txt`, `Welcome.font` and `Welcome.style` from the old `Resources` folder. Enable the new listener if desired.

## Customization

Choose the line-art opening (about 6.38 seconds in preview) or the portrait opening (about 4.58 seconds), ten type choices, five colors and three motion styles. Actual timing depends on when Codex is ready. The line-art sequence reveals the moving shot beneath tracked strokes, with hair, fabric and snow already in motion. The line-art opening uses shared GPU frames when supported, with a system playback fallback. Both openings keep looking for the new-chat mark as the edges dim. For a stationary surface, a high-confidence contour also needs confirmation from the composer position and a stable window. Other conversations fade in without a guessed landing. The tray menu shows the most recent handoff status, held in memory until the tray exits.

NightCity Ink includes hand-drawn paths for Latin letters, digits and common punctuation. Chinese characters and other faces use a contour reveal and fill. Space Grotesk and Quicksand are bundled. Other fonts use Windows fonts when available. The 4K60 source is displayed at the resolution and rate supported by your hardware.

![NightCity settings with the two opening scenes, a greeting and tray options](studio.png)

## Local processing

During a launch, the program checks the foreground Codex window's control states and processes window frames in memory for readiness, theme color and logo alignment. These frames may contain visible conversations. They are not stored or transmitted. The editor keeps your settings and previous values in the local `Resources` directory. Share the original ZIP instead of your configured folder.

This is unsigned, independent software. [Build and verification](BUILD.md) · [MIT license for original code](../LICENSE) · [Artwork, marks and font notices](../THIRD_PARTY_NOTICES.md).

The MIT license does not extend to character art, video, screenshots, brand assets, or third-party fonts. Their respective rights and notices apply. This project is not affiliated with or endorsed by OpenAI or the rights holders of Cyberpunk: Edgerunners.
