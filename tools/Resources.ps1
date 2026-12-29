# Use only the media and font assets from the fixed Windows release.
# No EXE, DLL, PowerShell script or path supplied by the archive is run.
function Get-NightCityResources {
    param([string]$Package, [string]$Project)
    $releaseName = 'DunGlow-1.3.0-Win64.zip'
    $releaseHash = '4DB4BC4D82C583D02F506F826E5AD1E1F6893AB89A3085468794C8B6F91F92B2'
    # The media in v1.2.3 is identical. A clean build must also work before
    # the first DunGlow package is published and its digest is known.
    $mediaName = 'NightCity-Lucy-1.2.3-Win64.zip'
    $mediaHash = '711E04494129EDD1CC27C1080C876A39FE7662F2F4A7A300F322837DD077CED5'
    $legacyHash = 'CB2E2D969F654E55EF629F32C8CA184A38B7B2F5D6B9BD456928B6C42F8CD62E'
    $timingHash = '4B32C4F69CF50E3358E894990F6C66EDA239135FD3B1040BA526CC6E1692518E'
    $landingHash = '7475898013CB44AB6188F79E7469826DAD49C5945E1A0B0286770645F5977CEC'
    $priorHash = 'AB06B9702402E9C9231935538FE104E5CCBAB4AC01C0978B03D70A2475BE8256'
    if (-not $Package) {
        $names = @($mediaName)
        if ($releaseHash -ne ('0' * 64)) { $names = @($releaseName, $mediaName) }
        foreach ($name in $names) {
            foreach ($dir in @('work','..\..')) {
                $candidate = Join-Path (Join-Path $Project $dir) $name
                if (Test-Path -LiteralPath $candidate -PathType Leaf) {
                    $Package = $candidate
                    break
                }
            }
            if ($Package) { break }
        }
    }
    if (-not $Package) {
        $uri = "https://github.com/DunDunDunbb/NightCity-Lucy/releases/download/v1.2.3/$mediaName"
        $Package = Join-Path $Project "work\$mediaName"
        if (-not (Test-Path -LiteralPath $Package -PathType Leaf)) {
            Write-Host "Getting media from $uri (86 MiB)"
            $temp = Join-Path $Project ('work\download-' + [Guid]::NewGuid().ToString('N') + '.tmp')
            $ProgressPreference = 'SilentlyContinue'
            try {
                Invoke-WebRequest -Uri $uri -UseBasicParsing -OutFile $temp -TimeoutSec 300
                if ((Get-FileHash -LiteralPath $temp -Algorithm SHA256).Hash -ne $mediaHash) {
                    throw 'Unexpected release download. Please download the original ZIP and use -Package.'
                }
                [IO.File]::Move($temp, $Package)
            } finally {
                if (Test-Path -LiteralPath $temp -PathType Leaf) { Remove-Item -LiteralPath $temp }
            }
        }
    }
    $archive = (Get-Item -LiteralPath $Package -ErrorAction Stop).FullName
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $assets = @('Ink-Stream.mp4','Studio.frames')
    foreach ($family in 'round','tech') {
        foreach ($entry in 'Face.ttf','OFL.txt','source.txt') {
            $assets += "Fonts/$family/$entry"
        }
    }
    $resources = Join-Path $Project 'app\Resources'
    # Read from the same file handle we hash, even if the ZIP was renamed.
    $stream = [IO.File]::OpenRead($archive)
    $zip = $null
    try {
        $archiveHash = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash
        $root = 'NightCity Lucy'
        if ($archiveHash -eq $releaseHash) {
            $root = 'DunGlow'
        } elseif ($archiveHash -in @($timingHash,$landingHash,$priorHash,$legacyHash)) {
            Write-Warning 'Building with an older opening. Use v1.3.0 or v1.2.3 to reproduce the smoother transition.'
        } elseif ($archiveHash -ne $mediaHash) {
            throw "Expected $releaseName, $mediaName or a supported v1.2.2, v1.2.1, v1.2.0 or v1.1.0 release. Check -Package or the cached file in work."
        }
        $stream.Position = 0
        $zip = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Read)
        foreach ($file in $assets) {
            $item = $zip.GetEntry("$root/Resources/$file")
            if ($null -eq $item) { throw "Missing $file" }
            $target = Join-Path $resources $file
            [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
            [IO.Compression.ZipFileExtensions]::ExtractToFile($item,$target,$true)
        }
    } finally {
        if ($null -ne $zip) { $zip.Dispose() }
        $stream.Dispose()
    }
    foreach ($file in 'Welcome.font','Welcome.style','Welcome.txt','使用说明.txt') {
        $target = Join-Path $resources $file
        if (-not (Test-Path -LiteralPath $target) -or $file -eq '使用说明.txt') {
            Copy-Item -LiteralPath (Join-Path $Project "defaults\$file") -Destination $target
        }
    }
    foreach ($file in 'LICENSE','THIRD_PARTY_NOTICES.md') {
        Copy-Item -LiteralPath (Join-Path $Project $file) -Destination (Join-Path $Project 'app')
    }
    Write-Host 'Verified release media, fonts and font notices.'
}
