$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$app = 'LittleCountdown'
& powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File "$root\Source\build.ps1"
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
$test = Join-Path ([IO.Path]::GetTempPath()) ("$app-" + [Guid]::NewGuid().ToString('N'))
New-Item -Path $test -ItemType Directory | Out-Null
try {
    foreach ($file in @("$app.exe","$app.exe.config","app-logo.png")) {
        Copy-Item -LiteralPath "$root\Source\bin\$file" -Destination $test
    }
    $output = & "$test\$app.exe" --self-test | Out-String
    $output
    if ($LASTEXITCODE -ne 0 -or $output -notmatch '(?m)^SELF_TEST_OK\s*$') {
        if (Test-Path "$test\Data\runtime.log") { Get-Content "$test\Data\runtime.log" -Encoding UTF8 -Tail 12 }
        throw "Self-test failed ($LASTEXITCODE)"
    }
    if ($app -eq 'LittleCountdown') {
        & "$test\$app.exe" --storage-test | Out-Host
        if ($LASTEXITCODE -ne 0) { throw "Storage check failed ($LASTEXITCODE)" }
    }
}
finally {
    if ((Split-Path -Leaf $test) -match ('^'+$app+'-[a-f0-9]{32}$') -and
        (Split-Path -Parent $test) -eq [IO.Path]::GetTempPath().TrimEnd('\')) {
        Remove-Item -LiteralPath $test -Force -Recurse
    }
}
