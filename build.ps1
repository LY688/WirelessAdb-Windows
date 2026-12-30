param(
    [string]$PlatformTools,
    [string]$OutputFile = (Join-Path $PSScriptRoot 'dist\无线调试.exe'),
    [switch]$Test
)
$ErrorActionPreference = 'Stop'
$bundleFiles = @('AdbWinApi.dll','AdbWinUsbApi.dll','libwinpthread-1.dll','NOTICE.txt','source.properties','adb.exe')

function Resolve-WirelessPlatformTools([string]$Directory) {
    if ($Directory) {
        $candidates = @($Directory)
    } else {
        $candidates = @(Get-Command adb.exe -All -CommandType Application -ErrorAction SilentlyContinue |
            ForEach-Object { Split-Path -Parent $_.Source })
        foreach ($sdk in @($env:ANDROID_HOME, $env:ANDROID_SDK_ROOT)) {
            if ($sdk) { $candidates += (Join-Path $sdk 'platform-tools') }
        }
    }
    foreach ($candidate in ($candidates | Select-Object -Unique)) {
        $properties = Join-Path $candidate 'source.properties'
        if (!(Test-Path -LiteralPath $properties -PathType Leaf)) { continue }
        if (!(Select-String -LiteralPath $properties -Pattern '^Pkg\.Revision\s*=\s*35\.0\.2\s*$' -Quiet)) { continue }
        $missing = @($bundleFiles | Where-Object { !(Test-Path -LiteralPath (Join-Path $candidate $_) -PathType Leaf) })
        if (!$missing.Count) { return (Resolve-Path -LiteralPath $candidate).ProviderPath }
    }
    throw 'Android Platform-Tools 35.0.2 for Windows is required. Supply -PlatformTools with the full platform-tools directory.'
}

$PlatformTools = Resolve-WirelessPlatformTools $PlatformTools
$OutputFile = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputFile)
[void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($OutputFile))
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$build = Join-Path ([IO.Path]::GetTempPath()) 'WirelessAdb-build'
[void][IO.Directory]::CreateDirectory($build)
$archive = Join-Path $build 'tools.zip'
$icon = Join-Path $build 'app.ico'

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
Add-Type -AssemblyName System.Drawing

function New-WirelessIcon([string]$File) {
    $sizes = @(16,20,24,32,40,48,64,128,256)
    $images = [Collections.Generic.List[byte[]]]::new()
    foreach ($size in $sizes) {
        $bmp = [Drawing.Bitmap]::new($size, $size)
        $g = [Drawing.Graphics]::FromImage($bmp)
        $g.SmoothingMode = 'AntiAlias'
        $g.ScaleTransform(($size / 64.0), ($size / 64.0))
        $path = [Drawing.Drawing2D.GraphicsPath]::new()
        $path.AddArc(1,1,28,28,180,90)
        $path.AddArc(35,1,28,28,270,90)
        $path.AddArc(35,35,28,28,0,90)
        $path.AddArc(1,35,28,28,90,90)
        $path.CloseFigure()
        $paint = [Drawing.Drawing2D.LinearGradientBrush]::new(
            [Drawing.Point]::new(0,0), [Drawing.Point]::new(40,64),
            [Drawing.Color]::FromArgb(42,144,255), [Drawing.Color]::FromArgb(24,76,212))
        $g.FillPath($paint,$path)
        $pen = [Drawing.Pen]::new([Drawing.Color]::White,5)
        $pen.StartCap = 'Round'
        $pen.EndCap = 'Round'
        foreach ($r in @(31,21,11)) {
            $g.DrawArc($pen,(32-$r),(48-$r),(2*$r),(2*$r),228,84)
        }
        $g.FillEllipse([Drawing.Brushes]::White,28,44,8,8)
        $ms = [IO.MemoryStream]::new()
        $bmp.Save($ms,[Drawing.Imaging.ImageFormat]::Png)
        $images.Add($ms.ToArray())
        $ms.Dispose()
        $pen.Dispose()
        $paint.Dispose()
        $path.Dispose()
        $g.Dispose()
        $bmp.Dispose()
    }
    $writer = [IO.BinaryWriter]::new([IO.File]::Create($File))
    try {
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]$sizes.Count)
        $offset = 6 + 16 * $sizes.Count
        for ($i = 0; $i -lt $sizes.Count; $i++) {
            $writer.Write([byte]($sizes[$i] % 256))
            $writer.Write([byte]($sizes[$i] % 256))
            $writer.Write([uint16]0)
            $writer.Write([uint16]1)
            $writer.Write([uint16]32)
            $writer.Write([int]$images[$i].Length)
            $writer.Write([int]$offset)
            $offset += $images[$i].Length
        }
        foreach ($bytes in $images) { $writer.Write([byte[]]$bytes) }
    } finally { $writer.Dispose() }
}

New-WirelessIcon $icon
$out = [IO.File]::Create($archive)
try {
    $zip = [IO.Compression.ZipArchive]::new($out, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($name in $bundleFiles) {
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,(Join-Path $PlatformTools $name),$name)
        }
    } finally { $zip.Dispose() }
} finally { $out.Dispose() }

$options = @('/nologo','/codepage:65001','/optimize+','/platform:anycpu',
    "/lib:$framework\WPF",'/r:PresentationCore.dll,PresentationFramework.dll,WindowsBase.dll,System.Xaml.dll,System.IO.Compression.dll',
    "/resource:$archive,tools.zip","/resource:$PSScriptRoot\src\Window.xaml,window.xaml",
    "$PSScriptRoot\src\Ui.cs","$PSScriptRoot\src\Storage.cs","$PSScriptRoot\src\AdbClient.cs","$PSScriptRoot\src\LanDiscovery.cs",
    "$PSScriptRoot\src\PhoneReceiver.cs","$PSScriptRoot\src\App.cs")
& $compiler /target:winexe "/win32icon:$icon" "/out:$OutputFile" @options
if ($LASTEXITCODE) { throw 'Compilation failed' }
Get-Item -LiteralPath $OutputFile | Select-Object FullName,Length
if ($Test) {
    & $compiler /nologo /target:exe "/out:$build\FakeAdb.exe" "$PSScriptRoot\tests\FakeAdb.cs"
    if ($LASTEXITCODE) { throw 'Fake ADB build failed' }
    & $compiler /target:exe /main:WirelessAdb.Checks "/out:$build\Checks.exe" @options "$PSScriptRoot\tests\Checks.cs"
    if ($LASTEXITCODE) { throw 'Test build failed' }
    & "$build\Checks.exe" $build
    if ($LASTEXITCODE) { throw 'Tests failed' }
}
