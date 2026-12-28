$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $MyInvocation.MyCommand.Path
$bin = Join-Path $project 'bin'
New-Item -ItemType Directory -Force -Path $bin | Out-Null

# Render each size directly from the vector mark. The small tray frames
# otherwise lose thin strokes when Windows resamples a large bitmap.
function New-MultiSizeIcon([string]$sourceXaml, [string]$destinationIco, [string]$logoPng) {
    Add-Type -AssemblyName PresentationFramework
    $full = [Windows.Markup.XamlReader]::Parse([IO.File]::ReadAllText($sourceXaml))
    $small = [Windows.Markup.XamlReader]::Parse([IO.File]::ReadAllText((Join-Path $project 'app-logo-small.xaml')))
    $sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
    $payloads = @()
    foreach ($size in $sizes + @(512)) {
        $mark = if ($size -le 32) { $small } else { $full }
        $mark.Measure([Windows.Size]::new($size, $size))
        $mark.Arrange([Windows.Rect]::new(0, 0, $size, $size))
        $mark.UpdateLayout()
        $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new($size, $size, 96, 96, [Windows.Media.PixelFormats]::Pbgra32)
        $bitmap.Render($mark)
        $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
        $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
        $memory = [IO.MemoryStream]::new()
        try {
            $encoder.Save($memory)
            if ($size -eq 512) { [IO.File]::WriteAllBytes($logoPng, $memory.ToArray()) }
            else { $payloads += ,$memory.ToArray() }
        }
        finally { $memory.Dispose() }
    }

    $stream = [System.IO.File]::Create($destinationIco)
    $writer = New-Object System.IO.BinaryWriter($stream)
    try {
        $writer.Write([UInt16]0)
        $writer.Write([UInt16]1)
        $writer.Write([UInt16]$sizes.Count)
        $offset = 6 + (16 * $sizes.Count)
        for ($index = 0; $index -lt $sizes.Count; $index++) {
            $size = $sizes[$index]
            $writer.Write([Byte]$(if ($size -eq 256) { 0 } else { $size }))
            $writer.Write([Byte]$(if ($size -eq 256) { 0 } else { $size }))
            $writer.Write([Byte]0)
            $writer.Write([Byte]0)
            $writer.Write([UInt16]1)
            $writer.Write([UInt16]32)
            $writer.Write([UInt32]$payloads[$index].Length)
            $writer.Write([UInt32]$offset)
            $offset += $payloads[$index].Length
        }
        foreach ($payload in $payloads) { $writer.Write($payload) }
    }
    finally {
        $writer.Dispose()
        $stream.Dispose()
    }
}

$logoPng = Join-Path $project 'app-logo.png'
$iconFile = Join-Path $project 'app.ico'
New-MultiSizeIcon (Join-Path $project 'app-logo.xaml') $iconFile $logoPng

$compiler = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$presentationCore = (Get-ChildItem -LiteralPath 'C:\Windows\Microsoft.NET\assembly\GAC_64\PresentationCore' -Filter 'PresentationCore.dll' -Recurse | Select-Object -First 1 -ExpandProperty FullName)
$presentationFramework = (Get-ChildItem -LiteralPath 'C:\Windows\Microsoft.NET\assembly\GAC_MSIL\PresentationFramework' -Filter 'PresentationFramework.dll' -Recurse | Select-Object -First 1 -ExpandProperty FullName)
$windowsBase = (Get-ChildItem -LiteralPath 'C:\Windows\Microsoft.NET\assembly\GAC_MSIL\WindowsBase' -Filter 'WindowsBase.dll' -Recurse | Select-Object -First 1 -ExpandProperty FullName)
$systemXaml = (Get-ChildItem -LiteralPath 'C:\Windows\Microsoft.NET\assembly\GAC_MSIL\System.Xaml' -Filter 'System.Xaml.dll' -Recurse | Select-Object -First 1 -ExpandProperty FullName)
$references = @(
    $presentationCore,
    $presentationFramework,
    $windowsBase,
    $systemXaml,
    'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Core.dll',
    'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.dll',
    'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Drawing.dll',
    'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Runtime.Serialization.dll',
    'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Windows.Forms.dll',
    'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Web.Extensions.dll'
)
$sources = Get-ChildItem -LiteralPath $project -Filter '*.cs' | Select-Object -ExpandProperty FullName
$arguments = @('/nologo', '/codepage:65001', '/target:winexe', '/platform:x64', '/optimize+', '/warn:4',
    ('/out:' + (Join-Path $bin 'LittleCountdown.exe')),
    ('/win32manifest:' + (Join-Path $project 'app.manifest')))
$arguments += '/win32icon:' + $iconFile
# A release is tied to a specific public owner. Local source builds can stay unbound.
$ownerFile = Join-Path $project 'GitHubOwner.txt'
if (Test-Path -LiteralPath $ownerFile -PathType Leaf) {
    $owner = [IO.File]::ReadAllText($ownerFile).Trim()
} elseif ($env:GITHUB_REPOSITORY -match '^([^/]+)/LittleCountdown$') {
    $owner = $Matches[1]
} else {
    $owner = ''
}
if ($owner) {
    if ($owner.Length -gt 39 -or $owner.Contains('--') -or $owner -notmatch '^[a-zA-Z0-9](?:[a-zA-Z0-9-]*[a-zA-Z0-9])?$') {
        throw 'Invalid GitHub owner.'
    }
    $stamp = Join-Path $bin 'release-owner.resource'
    [IO.File]::WriteAllText($stamp, $owner, [Text.Encoding]::ASCII)
    $arguments += '/resource:' + $stamp + ',GitHubOwner'
}
$arguments += '/resource:' + $iconFile + ',TileIcon'
$arguments += '/resource:' + (Join-Path $project 'app-logo-small.xaml') + ',TitleMark'
foreach ($reference in $references) { $arguments += '/reference:' + $reference }
$arguments += $sources

& $compiler $arguments
if ($LASTEXITCODE -ne 0) { throw "Compiler exited with code $LASTEXITCODE" }
Copy-Item -LiteralPath (Join-Path $project 'LittleCountdown.exe.config') -Destination (Join-Path $bin 'LittleCountdown.exe.config') -Force
if (Test-Path -LiteralPath $logoPng) { Copy-Item -LiteralPath $logoPng -Destination (Join-Path $bin 'app-logo.png') -Force }
Write-Output (Join-Path $bin 'LittleCountdown.exe')
