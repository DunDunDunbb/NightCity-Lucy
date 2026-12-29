# Use only the media and font assets from the fixed Windows release.
# No EXE, DLL, PowerShell script or path supplied by the archive is run.
function Get-NightCityResources {
    param([string]$Package, [string]$Project)
    $name = 'NightCity-Lucy-1.1-Win64.zip'
    $expected = 'CB2E2D969F654E55EF629F32C8CA184A38B7B2F5D6B9BD456928B6C42F8CD62E'
    $uri = "https://github.com/DunDunDunbb/NightCity-Lucy/releases/download/v1.1.0/$name"
    if (-not $Package) {
        $Package = Join-Path $Project "work\$name"
        if (-not (Test-Path -LiteralPath $Package -PathType Leaf)) {
            Write-Host "Getting media from $uri (88 MiB)"
            $temp = Join-Path $Project ('work\download-' + [Guid]::NewGuid().ToString('N') + '.tmp')
            $ProgressPreference = 'SilentlyContinue'
            try {
                Invoke-WebRequest -Uri $uri -UseBasicParsing -OutFile $temp -TimeoutSec 300
                if ((Get-FileHash -LiteralPath $temp -Algorithm SHA256).Hash -ne $expected) {
                    throw 'Unexpected release download. Please download the original ZIP and use -Package.'
                }
                [IO.File]::Move($temp, $Package)
            } finally {
                if (Test-Path -LiteralPath $temp -PathType Leaf) { Remove-Item -LiteralPath $temp }
            }
        }
    }
    $archive = (Get-Item -LiteralPath $Package -ErrorAction Stop).FullName
    if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $expected) {
        throw "Expected the unmodified $name from v1.1.0. Check -Package or the cached file in work."
    }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $assets = @('Ink-Stream.mp4','Studio.frames')
    foreach ($family in 'round','tech') {
        foreach ($entry in 'Face.ttf','OFL.txt','source.txt') {
            $assets += "Fonts/$family/$entry"
        }
    }
    $resources = Join-Path $Project 'app\Resources'
    $zip = [IO.Compression.ZipFile]::OpenRead($archive)
    try {
        foreach ($file in $assets) {
            $item = $zip.GetEntry("NightCity Lucy/Resources/$file")
            if ($null -eq $item) { throw "Missing $file" }
            $target = Join-Path $resources $file
            [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
            [IO.Compression.ZipFileExtensions]::ExtractToFile($item,$target,$true)
        }
    } finally {
        $zip.Dispose()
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
