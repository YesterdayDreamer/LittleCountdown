param([string]$source = "$PSScriptRoot\..\Source")
$ErrorActionPreference = 'Stop'
$dst= Join-Path $PSScriptRoot 'GuardTests'
New-Item -ItemType Directory -Path $dst -Force | Out-Null
$bin=Join-Path $dst 'DesktopTests.exe'
$refs = foreach($lib in 'PresentationCore','PresentationFramework','WindowsBase','System.Xaml') {
 $arch = if ($lib -eq 'PresentationCore') {'64'} else {'MSIL'}
 '/r:'+(Get-ChildItem -Recurse -Path "C:\Windows\Microsoft.NET\assembly\GAC_$arch\$lib" -Filter "$lib.dll" | Select-Object -First 1 -ExpandProperty FullName)
}
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' /nologo /platform:x64 "/out:$bin" "/win32manifest:$source\app.manifest" @refs "$source\DesktopIntegration.cs" "$source\DesktopVisibilityGuard.cs" "$PSScriptRoot\DesktopTests.cs"
if($LASTEXITCODE -ne 0){throw 'Test build failed'}
& $bin
exit $LASTEXITCODE
