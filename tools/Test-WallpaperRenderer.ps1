#requires -Version 5.1
<#
.SYNOPSIS
Build the isolated wallpaper CSS test helper and run the local rendering checks.
.EXAMPLE
.\tools\Test-WallpaperRenderer.ps1 -WallpaperImage .\work\wall14-media\Lucy.png
.EXAMPLE
.\tools\Test-WallpaperRenderer.ps1 -WallpaperImage D:\art\Lucy.png -CompileOnly
.EXAMPLE
.\tools\Test-WallpaperRenderer.ps1 -WallpaperImage D:\art\Lucy.png -Demo -Stage .\work\isolated
.NOTES
Use 64-bit PowerShell on Windows. Rendering uses Node.js 22+ and a fresh
headless Chrome/Edge test profile. -Demo also checks the staged HTML preview.
Pass -Stage with -Demo to select a build root or its app directory explicitly.
Otherwise check app first, then work/w142/app, work/w141/app and work/w14/app.
No production build, installation, network download or application launch.
#>
[CmdletBinding(DefaultParameterSetName='Render')]
param(
    [Parameter(Mandatory=$true)][ValidateNotNullOrEmpty()][string]$WallpaperImage,
    [Parameter(ParameterSetName='Compile')][switch]$CompileOnly,
    [Parameter(ParameterSetName='Render')][switch]$Demo,
    [Parameter(ParameterSetName='Render')][ValidateNotNullOrEmpty()][string]$Stage
)
$ErrorActionPreference='Stop'
if ($env:OS -ne 'Windows_NT' -or -not [Environment]::Is64BitProcess) {
    throw 'Use 64-bit PowerShell on Windows 11 x64.'
}
if ($PSBoundParameters.ContainsKey('Stage') -and (-not $Demo -or [string]::IsNullOrWhiteSpace($Stage))) {
    throw 'Specify -Demo -Stage <local build root or app directory>.'
}

function Assert-RendererPath([string]$Path, [switch]$Directory) {
    if ($Path -notmatch '^[a-z]:\\' -or $Path.Substring(2).Contains(':') -or
        [IO.DriveInfo]::new($Path.Substring(0,3)).DriveType -notin 'Fixed','Removable','Ram') {
        throw "Expected a local filesystem path: $Path"
    }
    $item=$Path.Substring(0,3)
    foreach ($part in $Path.Substring(3).Split('\')) {
        $item=Join-Path $item $part
        if (([IO.File]::GetAttributes($item) -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw "Links and junctions are not allowed: $item"
        }
    }
    if ($Directory) {
        if (-not [IO.Directory]::Exists($Path)) { throw "Missing directory: $Path" }
    } elseif (-not [IO.File]::Exists($Path)) { throw "Missing file: $Path" }
}

$project=Split-Path -Parent $PSScriptRoot
$image=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($WallpaperImage)
Assert-RendererPath $project -Directory
Assert-RendererPath $image
$expected='A49CD3C344FA701B29FC8869FA482D95A9F4382536AD92F73E4158E39A54DD72'
if ((Get-FileHash -LiteralPath $image -Algorithm SHA256).Hash -ne $expected) {
    throw 'Use the original local preview PNG required by build.ps1.'
}
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler=Join-Path $fx 'csc.exe'
Assert-RendererPath $compiler
$sources=@(
    'src\Wallpaper\WallSheet.cs','src\Wallpaper\WallTheme.cs','src\Wallpaper\WallClip.cs',
    'src\Wallpaper\WallProfile.cs','src\Wallpaper\WallOwner.cs','src\Wallpaper\WallImage.cs',
    'tests\Wallpaper\SheetChecks.cs'
)
foreach ($inputPath in $sources+@('app.manifest','src\Wallpaper\Wallpaper.css')) {
    Assert-RendererPath (Join-Path $project $inputPath)
}
if (-not $CompileOnly) {
    $node=(Get-Command node.exe -CommandType Application -ErrorAction Stop | Select-Object -First 1).Source
    foreach ($fixture in 'offline.mjs','Desk.html','Verify.js') {
        Assert-RendererPath (Join-Path $project "tests\Wallpaper\$fixture")
    }
    if ($Demo) {
        # Keep this script ASCII for Windows PowerShell 5.1.
        $demoPath=[regex]::Unescape('\u9884\u89c8\\\u5e94\u7528\u80cc\u666f.html')
        if ($Stage) {
            $root=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Stage)
            Assert-RendererPath $root -Directory
            $candidates=@($root,(Join-Path $root 'app'))
        } else {
            $candidates='app','work\w142\app','work\w141\app','work\w14\app' | ForEach-Object { Join-Path $project $_ }
        }
        $demoApp=$null
        foreach ($candidate in $candidates) {
            $page=Join-Path $candidate $demoPath
            if (-not [IO.File]::Exists($page)) { continue }
            Assert-RendererPath $page
            $demoApp=$candidate
            break
        }
        if (-not $demoApp) { throw "Missing wallpaper HTML preview under: $($candidates -join ', ')" }
    }
}

$engine=$project
foreach ($folder in 'work','wall14','engine') {
    $engine=Join-Path $engine $folder
    if (-not [IO.Directory]::Exists($engine)) { [void][IO.Directory]::CreateDirectory($engine) }
    Assert-RendererPath $engine -Directory
}
$helper=Join-Path $engine 'SheetChecks.exe'
if (Test-Path -LiteralPath $helper) {
    Assert-RendererPath $helper
    if ([Reflection.AssemblyName]::GetAssemblyName($helper).Name -ne 'SheetChecks') {
        throw "Unexpected existing binary: $helper"
    }
}
# The fixture writes screenshots to this folder. Reject redirected files.
if (Get-ChildItem -LiteralPath $engine -Force -Attributes ReparsePoint) {
    throw "Remove links from the test output folder: $engine"
}

Push-Location -LiteralPath $project
try {
    # Stage the exact bytes to avoid commas in a user-selected resource path.
    # Compile away from the published test executable so a failed build never runs.
    $scratch=Join-Path 'work\wall14\engine' ([Guid]::NewGuid().ToString('N'))
    $folderPath=Join-Path $project $scratch
    [void](New-Item -Path $folderPath -ItemType Directory)
    $stagedImage=Join-Path $folderPath 'Lucy.png'
    $stagedExe=Join-Path $folderPath 'SheetChecks.exe'
    try {
        [IO.File]::Copy($image,$stagedImage)
        if ((Get-FileHash -LiteralPath $stagedImage -Algorithm SHA256).Hash -ne $expected) {
            throw 'Image changed while preparing the test.'
        }
        $options=@(
            '/nologo','/platform:x64','/codepage:65001','/utf8output','/optimize+',
            '/win32manifest:app.manifest','/target:exe','/define:WALL_TEST',
            '/main:DunGlow.Wallpaper.SheetChecks',"/lib:$fx\WPF",
            '/r:WindowsBase.dll,System.Drawing.dll,System.Windows.Forms.dll',
            '/r:PresentationCore.dll,PresentationFramework.dll,System.Xaml.dll,System.Runtime.Serialization.dll',
            "/resource:$scratch\Lucy.png,dunglow.lucy.png",
            '/resource:src\Wallpaper\Wallpaper.css,dunglow.wallpaper.css',
            "/out:$scratch\SheetChecks.exe"
        )
        & $compiler @options @sources
        if ($LASTEXITCODE -ne 0 -or -not [IO.File]::Exists($stagedExe)) { throw 'SheetChecks compilation failed.' }
        # A PowerShell $null binds to the empty string on .NET Framework.
        if ([IO.File]::Exists($helper)) { [IO.File]::Replace($stagedExe,$helper,[Management.Automation.Language.NullString]::Value) }
        else { [IO.File]::Move($stagedExe,$helper) }
    } finally {
        foreach ($owned in $stagedImage,$stagedExe) {
            if ([IO.File]::Exists($owned)) { Remove-Item -LiteralPath $owned }
        }
        [IO.Directory]::Delete($folderPath,$false)
    }
    Write-Host "Built $helper"
    if (-not $CompileOnly) {
        & $helper
        if ($LASTEXITCODE -ne 0) { throw 'Offline stylesheet checks failed.' }
        & $node 'tests/Wallpaper/offline.mjs'
        if ($LASTEXITCODE -ne 0) { throw 'Offline renderer checks failed.' }
        if ($Demo) {
            & $node 'tests/Wallpaper/offline.mjs' '--demo' '--stage' $demoApp
            if ($LASTEXITCODE -ne 0) { throw 'Staged HTML preview checks failed.' }
        }
    }
} finally {
    Pop-Location
}
