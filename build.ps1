#requires -Version 5.1
[CmdletBinding()]
param(
    [string]$Package,
    [switch]$Test,
    [switch]$Playback,
    [string]$WallpaperImage
)
$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT' -or -not [Environment]::Is64BitProcess) {
    throw 'Use 64-bit PowerShell on Windows 11 x64.'
}
if ($Package) { $Package = (Get-Item -LiteralPath $Package).FullName }
if ($WallpaperImage) {
    $WallpaperImage = (Get-Item -LiteralPath $WallpaperImage -ErrorAction Stop).FullName
    if ((Get-FileHash -LiteralPath $WallpaperImage -Algorithm SHA256).Hash -ne 'A49CD3C344FA701B29FC8869FA482D95A9F4382536AD92F73E4158E39A54DD72') {
        throw 'Use the original local preview PNG. Other images must go through the user image decoder.'
    }
}
Push-Location -LiteralPath $PSScriptRoot
try {
    $fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    $wm = Join-Path $env:WINDIR 'System32\WinMetadata'
    foreach ($item in "$fx\csc.exe","$fx\MSBuild.exe","$fx\WPF\PresentationBuildTasks.dll","$wm\Windows.UI.winmd") {
        if (-not (Test-Path -LiteralPath $item)) { throw "Missing Windows build component $item" }
    }
    foreach ($dir in 'app\Resources','work','proof') {
        [void][IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot $dir))
    }
    . .\tools\Resources.ps1
    $wallFromPackage = Get-NightCityResources -Package $Package -Project $PSScriptRoot
    if (-not $WallpaperImage) { $WallpaperImage = $wallFromPackage }

    # Build directly with the desktop framework and Windows metadata.
    $meta=@('Windows.Foundation.winmd','Windows.UI.winmd','Windows.Graphics.winmd','Windows.System.winmd','Windows.Media.winmd','Windows.Storage.winmd','Windows.Data.winmd','Windows.Foundation.FoundationContract.winmd') | ForEach-Object { Join-Path $wm $_ } | Where-Object { Test-Path -LiteralPath $_ }
    $fxlibs=@('System.Runtime.dll','System.Runtime.WindowsRuntime.dll','System.Numerics.Vectors.dll','System.Numerics.dll','System.Runtime.InteropServices.WindowsRuntime.dll','System.Runtime.InteropServices.dll','System.ObjectModel.dll','System.IO.dll','System.Runtime.Numerics.dll','System.Collections.dll') | ForEach-Object { Join-Path $fx $_ } |Where-Object {Test-Path -LiteralPath $_}
    $refs=($meta+$fxlibs) -join ','
    $csc=@('/nologo','/codepage:65001','/utf8output','/platform:x64','/optimize+','/win32manifest:app.manifest',"/lib:$fx\WPF",'/r:WindowsBase.dll,UIAutomationClient.dll,UIAutomationTypes.dll,System.Windows.Forms.dll,System.Drawing.dll','/r:PresentationCore.dll,PresentationFramework.dll,System.Xaml.dll,System.IO.Compression.dll,System.Net.Http.dll,System.Runtime.Serialization.dll',"/r:$refs")
    $csc+=@('/resource:assets\stroke-paths.json,motion.json','/resource:assets\native-shell.json,landing.json','/define:CLEAR,DOCK,STROKE,SHORT_CUT')
    $shape=@('src\Style.cs','src\SceneProfile.cs','src\RecordedInk.cs','src\OpeningPolicy.cs','src\PhotoReader.cs','src\WelcomeFace.cs','src\WelcomeText.cs','src\ScriptFace.cs','src\StrokePlan.cs')
    $native=$shape+@('src\Windows\DockGeometry.cs','src\Windows\LandingStatus.cs','src\Windows\FramePresenter.cs','src\Windows\SceneVisual.cs','src\WelcomeLayer.cs','src\Windows\MarkLocator.cs','src\Windows\WindowFeed.cs','src\WelcomeGeometry.cs','src\LetterMotion.cs')
    function New-NightCityBinary([string]$file,[string[]]$line) {
        $options=@($line | Where-Object { $_.StartsWith('/') })
        $sources=@($line | Where-Object { -not $_.StartsWith('/') })
        & "$fx\csc.exe" @csc @options "/out:$file" @sources
        if ($LASTEXITCODE -ne 0){throw "Build failed for $file"}
        Write-Host "Built $file"
    }
    New-NightCityBinary 'work\Icon.exe' @('/target:exe','tools\Icon.cs')
    & .\work\Icon.exe 'work\DunGlow.ico'
    if ($LASTEXITCODE) { throw 'Cannot build the icon.' }
    $playerFiles = @('src\WelcomePlayer.cs','src\Windows\CodexLaunch.cs','src\Windows\FadeReady.cs','src\Windows\ThemeColor.cs')
    if ($WallpaperImage) {
        $playerFiles += @('/define:WALL_PLAYER',"/r:$wm\Windows.ApplicationModel.winmd",
            'src\Wallpaper\WallOwner.cs','src\Wallpaper\WallProgram.cs','src\Wallpaper\WallIntro.cs')
    }
    New-NightCityBinary 'app\Resources\Glide-Welcome.exe' ($native + @('/target:winexe','/win32icon:work\DunGlow.ico') + $playerFiles)

    $player = (Get-FileHash -LiteralPath 'app\Resources\Glide-Welcome.exe').Hash
    $movie = (Get-FileHash -LiteralPath 'app\Resources\Ink-Stream.mp4').Hash
    $atlas = (Get-FileHash -LiteralPath 'app\Resources\Studio.frames').Hash
    $tpl = 'internal static class FileStamps {{internal const string Player="{0}",Movie="{1}",Atlas="{2}";}}'
    $tpl -f $player,$movie,$atlas | Set-Content -Encoding utf8 -LiteralPath 'work\Integrity.cs'

    & "$fx\MSBuild.exe" .\Bake.targets /nologo /v:minimal /t:Bake
    if ($LASTEXITCODE) { throw 'Cannot compile the settings panel.' }
    $studio = @('/define:STUDIO','/resource:work\DunGlow.png,dunglow.png','/resource:work\DunGlow.ico,dunglow.ico','src\StudioPlayer.cs','src\PreferenceStore.cs','src\SceneLibrary.cs','src\ThemePack.cs','src\ReleaseCheck.cs','src\ShareHost.cs',
        'src\StudioSurface.cs','src\StudioScene.cs','src\Studio.cs','src\PersonalStudio.cs','src\SignaturePad.cs','work\Integrity.cs','src\Windows\WatchControl.cs','src\Windows\WatchTray.cs',
        'src\UpdateStudio.cs','src\UpdateArchive.cs','src\UpdateInstaller.cs')
    $desk = @($native | Where-Object { $_ -ne 'src\Windows\WindowFeed.cs' }) + $studio + @('src\Windows\CodexLaunch.cs')
    if ($WallpaperImage) {
        Copy-Item -LiteralPath $WallpaperImage -Destination 'work\wall-source.png' -Force
        $desk += @('/define:WALLPAPER',"/r:$wm\Windows.ApplicationModel.winmd",'/resource:work\wall-source.png,dunglow.lucy.png',
            '/resource:src\Wallpaper\Panel.xaml,dunglow.wall.xaml','/resource:src\Wallpaper\Wallpaper.css,dunglow.wallpaper.css',
            'src\Wallpaper\WallProfile.cs','src\Wallpaper\WallImage.cs','src\Wallpaper\WallOwner.cs','src\Wallpaper\WallClip.cs',
            'src\Wallpaper\WallTheme.cs','src\Wallpaper\WallSheet.cs','src\Wallpaper\WallSession.cs',
            '/r:System.Management.dll','src\Wallpaper\WallOrigin.cs',
            'src\Wallpaper\WallProgram.cs','src\Wallpaper\WallIntro.cs',
            'src\Wallpaper\WallActions.cs','src\Wallpaper\WallStudio.cs')
        [void][IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot 'app\docs'))
        Copy-Item -LiteralPath 'docs\DreamSkin-LICENSE.txt' -Destination 'app\docs'
        New-NightCityBinary 'work\WallPreview.exe' @('/target:exe','/main:WallPreview',
            '/resource:work\wall-source.png,dunglow.lucy.png','/resource:src\Wallpaper\Wallpaper.css,dunglow.wallpaper.css',
            'src\Wallpaper\WallProfile.cs','src\Wallpaper\WallImage.cs','src\Wallpaper\WallTheme.cs','src\Wallpaper\WallClip.cs','tools\WallPreview.cs')
        & .\work\WallPreview.exe
        if ($LASTEXITCODE) {throw 'Could not build the interactive wallpaper demo.'}
        $desk += 'work\WallStamp.cs'
    }
    New-NightCityBinary 'app\DunGlow.exe' ($desk + @('/target:winexe',
        '/resource:work\markup\Studio.g.resources,DunGlow.g.resources',
        '/win32icon:work\DunGlow.ico','/main:NightCity.WelcomeDesk.StartStudio'))

    if ($Test -or $Playback) {
        function New-DunGlowTestProfile([string]$Location) {
            $testAssets = Join-Path $Location 'Resources'
            [void][IO.Directory]::CreateDirectory($testAssets)
            foreach($file in 'Glide-Welcome.exe','Ink-Stream.mp4','Studio.frames','Fonts'){
                Copy-Item -LiteralPath (Join-Path 'app\Resources' $file) -Destination $testAssets -Recurse
            }
            foreach($file in 'Welcome.txt','Welcome.style','Welcome.font'){
                Copy-Item -LiteralPath (Join-Path 'defaults' $file) -Destination $testAssets
            }
        }
        # --check only performs resource and offscreen rendering checks.
        $hostPath = Join-Path $PSScriptRoot 'app\DunGlow.exe'
        $run = Start-Process -FilePath $hostPath -ArgumentList '--check' -PassThru -Wait -WindowStyle Hidden
        if ($run.ExitCode) { throw "Package check returned $($run.ExitCode)" }
        Write-Host 'PASS local --check'
        # ThemeChecks adds 133 characters for its nested, content-addressed
        # JPEG. Keep each test run isolated without wasting the Win32 path budget.
        $tempDir = Join-Path $PSScriptRoot ('work\' + [IO.Path]::GetRandomFileName())
        if ($tempDir.Length + 133 -ge 260) {
            Write-Warning 'Theme test paths may exceed MAX_PATH. If import fails, try a shorter checkout such as D:\src\DunGlow.'
        }
        New-Item -Path $tempDir -ItemType Directory -ErrorAction Stop | Out-Null
        $check = Join-Path $tempDir 'Checks.exe'
        New-NightCityBinary $check ($native + $studio + $playerFiles + @('tests\Checks.cs','tests\LandingChecks.cs','tests\WatchChecks.cs',
            'tests\SignatureChecks.cs','tests\ReleaseChecks.cs','tests\ThemeChecks.cs','tests\PolicyChecks.cs',
            'tests\UpdateArchiveChecks.cs','tests\UpdateInstallChecks.cs',
            '/target:exe','/define:TEST_HOST','/main:Checks'))
        & $check | Tee-Object -FilePath .\proof\core.txt
        if ($LASTEXITCODE) { throw 'Core checks failed.' }
        if ($WallpaperImage) {
            $wallTest = Join-Path $tempDir 'walls'
            # Keep personal settings, paths, imported media and signatures out of tests.
            New-DunGlowTestProfile $wallTest
            [IO.File]::WriteAllText((Join-Path $wallTest 'label.test'),'Isolated test')
            $testExe = Join-Path $wallTest 'PanelChecks.exe'
            New-NightCityBinary $testExe ($desk + @('/target:exe','/define:TEST_HOST,WALL_TEST',
                '/resource:work\markup\Studio.g.resources,PanelChecks.g.resources','/main:PanelChecks',
                'tests\Wallpaper\PanelChecks.cs','tests\Wallpaper\SheetChecks.cs',
                'tests\WallImageChecks.cs','tests\WallProfileChecks.cs','tests\WallOwnerChecks.cs'))
            & $testExe '.\proof\wall' | Tee-Object -FilePath .\proof\wall-panel.txt
            if ($LASTEXITCODE) { throw 'Wallpaper checks failed.' }
        }
    }
    if ($Playback) {
        $layoutTest=Join-Path $tempDir 'layout'
        New-DunGlowTestProfile $layoutTest
        $layoutExe=Join-Path $layoutTest 'LayoutCheck.exe'
        New-NightCityBinary $layoutExe ($desk + @('/target:exe',
            '/resource:work\markup\Studio.g.resources,LayoutCheck.g.resources',
            '/define:TEST_HOST','/main:LayoutCheck','tests\Layout.cs','tests\StudioChecks.cs'))
        & $layoutExe trial | Tee-Object -FilePath .\proof\layout.txt
        if ($LASTEXITCODE) { throw 'Settings or full-screen rendering checks failed.' }
        # Provision separate resources for tests that intentionally save and
        # reopen their own preferences. Never copy the editor's user profile.
        $sceneTest=Join-Path $tempDir 'editor'
        New-DunGlowTestProfile $sceneTest
        [IO.File]::WriteAllText((Join-Path $sceneTest 'test-sandbox'),'DunGlow')
        $editorFlow=Join-Path $sceneTest 'EditorFlow.exe'
        New-NightCityBinary $editorFlow ($desk + @('/target:exe','/resource:work\markup\Studio.g.resources,EditorFlow.g.resources',
            '/define:TEST_HOST','/main:EditorFlow','tests\EditorFlow.cs'))
        & $editorFlow | Tee-Object -FilePath .\proof\editor-flow.txt
        if($LASTEXITCODE){throw 'Isolated editor flow failed.'}
        foreach ($tool in 'StreamTest','LiveLayerCheck') {
            New-NightCityBinary "work\$tool.exe" ($native + @('/target:exe','/define:OWN_LAYER_TEST',"tests\$tool.cs"))
            foreach ($scene in 'photo','ink') {
                & ".\work\$tool.exe" $scene | Tee-Object -FilePath ".\proof\$tool-$scene.txt"
                if ($LASTEXITCODE) { throw "$tool failed for $scene." }
            }
        }
    }
    Write-Host 'Ready: app\DunGlow.exe'
} finally {
    Pop-Location
}
