#requires -Version 5.1
<#
.SYNOPSIS
Build and verify a portable Windows ZIP from an isolated DunGlow build.
.EXAMPLE
.\tools\Pack-Release.ps1 -App .\app -Output D:\releases\DunGlow
.NOTES
Reads only the fixed release manifest. Never executes the application or
publishes anything. The ZIP version comes from DunGlow.exe, e.g. 1.4.2.0
produces DunGlow-1.4.2-Win64.zip. Use an empty destination for each release.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][ValidateNotNullOrEmpty()][string]$App,
    [Parameter(Mandatory=$true)][ValidateNotNullOrEmpty()][string]$Output
)
Set-StrictMode -Version 2.0
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.IO.Compression

function Assert-DunGlowPath([string]$Path,[switch]$Directory,[switch]$AllowMissing) {
    if ($Path -notmatch '^[A-Za-z]:\\' -or $Path.Substring(2).Contains(':') -or
        [IO.DriveInfo]::new($Path.Substring(0,3)).DriveType -notin 'Fixed','Removable','Ram') {
        throw "Expected a local path: $Path"
    }
    $cursor=$Path.Substring(0,3)
    foreach ($part in $Path.Substring(3).Split('\')) {
        if (!$part) { continue }
        $cursor=[IO.Path]::Combine($cursor,$part)
        if ($AllowMissing -and ![IO.Directory]::Exists($cursor) -and ![IO.File]::Exists($cursor)) { return }
        if (([IO.File]::GetAttributes($cursor) -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw "Release paths cannot contain links or junctions: $cursor"
        }
    }
    if ($Directory) {
        if (![IO.Directory]::Exists($Path)) { throw "Expected directory: $Path" }
    } elseif (![IO.File]::Exists($Path)) { throw "Missing release file: $Path" }
}

function Get-DunGlowDigest([IO.Stream]$Stream) {
    $sha=[Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha.ComputeHash($Stream)).Replace('-','').ToLowerInvariant() }
    finally { $sha.Dispose() }
}

if ($Output -notmatch '^[A-Za-z]:[\\/]') { throw '-Output must be an absolute local directory.' }
$root=[IO.Path]::GetFullPath($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($App))
$outDir=[IO.Path]::GetFullPath($Output)
$defaults=[IO.Path]::GetFullPath([IO.Path]::Combine($PSScriptRoot,'..\defaults'))
Assert-DunGlowPath $root -Directory
Assert-DunGlowPath $outDir -Directory -AllowMissing
if (($outDir.TrimEnd('\')+'\').StartsWith($root.TrimEnd('\')+'\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Keep the output directory outside the application folder.'
}

# These are archive names (forward slashes, exact spelling). No recursion,
# shell expansion, user configuration, launch shortcuts or diagnostic files.
$required=@(
    'DunGlow.exe','LICENSE','THIRD_PARTY_NOTICES.md','使用说明.txt',
    'docs/DreamSkin-LICENSE.txt','预览/应用背景.html',
    'Resources/Glide-Welcome.exe','Resources/Ink-Stream.mp4','Resources/Studio.frames',
    'Resources/Welcome.font','Resources/Welcome.style','Resources/Welcome.txt','Resources/使用说明.txt',
    'Resources/Fonts/round/Face.ttf','Resources/Fonts/round/OFL.txt','Resources/Fonts/round/source.txt',
    'Resources/Fonts/tech/Face.ttf','Resources/Fonts/tech/OFL.txt','Resources/Fonts/tech/source.txt'
)
$optional=@('预览.mp4','预览/冰蓝飘雪-本地示例-1080p60.mp4','预览/应用背景设置示例.png')
$sources=[ordered]@{}
$tempZip=$null
$tempSums=$null
try {
    # Hold read-only handles through verification. This prevents a personal
    # profile from being substituted between the default check and compression.
    foreach ($relative in ($required+$optional)) {
        $path=[IO.Path]::Combine($root,$relative.Replace('/','\'))
        if ($relative -cin $optional -and ![IO.File]::Exists($path)) { continue }
        Assert-DunGlowPath $path
        $stream=[IO.File]::OpenRead($path)
        $name='DunGlow/'+$relative
        $sources[$name]=@{File=$stream;Hash=$null}
        if (!$stream.Length) { throw "Empty release file: $relative" }
        if ($relative -clike 'Resources/Welcome.*') {
            $default=[IO.Path]::Combine($defaults,[IO.Path]::GetFileName($path))
            Assert-DunGlowPath $default
            $expected=[IO.File]::OpenRead($default)
            try {
                if ($stream.Length -ne $expected.Length -or (Get-DunGlowDigest $stream) -ne (Get-DunGlowDigest $expected)) {
                    throw "Personalized $relative refused. Build from a clean app directory."
                }
            } finally { $expected.Dispose() }
            $stream.Position=0
        }
    }
    $exe=[IO.Path]::Combine($root,'DunGlow.exe')
    $assembly=[Reflection.AssemblyName]::GetAssemblyName($exe)
    $version=$assembly.Version
    if ($assembly.Name -cne 'DunGlow' -or $version.Revision -ne 0 -or $version.Major -lt 1 -or
        [Diagnostics.FileVersionInfo]::GetVersionInfo($exe).FileVersion -cne $version.ToString(4)) {
        throw 'Expected a DunGlow executable with matching assembly and file version X.Y.Z.0.'
    }
    $zipName='DunGlow-'+$version.ToString(3)+'-Win64.zip'
    $zipPath=[IO.Path]::Combine($outDir,$zipName)
    $sumPath=[IO.Path]::Combine($outDir,'SHA256SUMS.txt')
    foreach ($target in $zipPath,$sumPath) {
        if ([IO.File]::Exists($target) -or [IO.Directory]::Exists($target)) { throw "Output already exists: $target" }
    }
    [void][IO.Directory]::CreateDirectory($outDir)
    Assert-DunGlowPath $outDir -Directory
    $prefix=[IO.Path]::Combine($outDir,'.dunglow-'+[guid]::NewGuid().ToString('N'))
    $file=[IO.File]::Open(($prefix+'.zip.tmp'),[IO.FileMode]::CreateNew,[IO.FileAccess]::ReadWrite,[IO.FileShare]::None)
    $tempZip=$prefix+'.zip.tmp'
    try {
        $zip=[IO.Compression.ZipArchive]::new($file,[IO.Compression.ZipArchiveMode]::Create,$true,[Text.Encoding]::UTF8)
        try {
            foreach ($name in $sources.Keys) {
                $source=$sources[$name]
                $source.Hash=Get-DunGlowDigest $source.File
                $source.File.Position=0
                $entry=$zip.CreateEntry($name,[IO.Compression.CompressionLevel]::Optimal)
                $entry.LastWriteTime=[DateTimeOffset]::new(2000,1,1,0,0,0,[TimeSpan]::Zero)
                $dest=$entry.Open()
                try { $source.File.CopyTo($dest) } finally { $dest.Dispose() }
            }
        } finally { $zip.Dispose() }

        # Reopen the completed ZIP and hash the actual decompressed bytes.
        $file.Position=0
        $zip=[IO.Compression.ZipArchive]::new($file,[IO.Compression.ZipArchiveMode]::Read,$true,[Text.Encoding]::UTF8)
        try {
            $names=@($sources.Keys)
            if ($zip.Entries.Count -ne $names.Count) { throw 'Unexpected release entry count.' }
            for ($i=0;$i -lt $names.Count;$i++) {
                $entry=$zip.Entries[$i]
                $name=$names[$i]
                $source=$sources[$name]
                if (![String]::Equals($entry.FullName,$name,[StringComparison]::Ordinal) -or $entry.Length -ne $source.File.Length) {
                    throw "Invalid release entry: $name"
                }
                $contents=$entry.Open()
                try {
                    if ((Get-DunGlowDigest $contents) -cne $source.Hash) { throw "Failed release digest: $name" }
                } finally { $contents.Dispose() }
            }
        } finally { $zip.Dispose() }
        $file.Position=0
        $hash=Get-DunGlowDigest $file
    } finally { $file.Dispose() }

    $data=[Text.Encoding]::ASCII.GetBytes("$hash  $zipName`n")
    $sums=[IO.File]::Open(($prefix+'.sums.tmp'),[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
    $tempSums=$prefix+'.sums.tmp'
    try { $sums.Write($data,0,$data.Length) } finally { $sums.Dispose() }
    # File.Move also rejects files created after the existence checks above.
    [IO.File]::Move($tempZip,$zipPath)
    $tempZip=$null
    [IO.File]::Move($tempSums,$sumPath)
    $tempSums=$null
    [pscustomobject]@{Archive=$zipPath;Checksums=$sumPath;Entries=$sources.Count;SHA256=$hash}
} finally {
    foreach ($source in $sources.Values) { $source.File.Dispose() }
    foreach ($temporary in $tempZip,$tempSums) {
        if ($temporary -and [IO.File]::Exists($temporary)) { [IO.File]::Delete($temporary) }
    }
}
