param([Parameter(Mandatory=$true)][string]$OtherRepository)
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $PSScriptRoot
$other = (Resolve-Path -LiteralPath $OtherRepository).Path
if ($here -eq $other) { throw 'Select the sibling repository.' }
$names = Get-Content -LiteralPath (Join-Path $here 'SharedFiles.txt') -Encoding UTF8
$otherNames = Get-Content -LiteralPath (Join-Path $other 'SharedFiles.txt') -Encoding UTF8
if (Compare-Object $names $otherNames) { throw 'Different shared file lists.' }
$changed = foreach ($file in $names) {
    $a = [IO.File]::ReadAllText((Join-Path $here "Source\$file")).Replace([string][char]13, '')
    $b = [IO.File]::ReadAllText((Join-Path $other "Source\$file")).Replace([string][char]13, '')
    if ($a -cne $b) { $file }
}
if ($changed) { throw ("Shared sources differ: " + ($changed -join ', ')) }
Write-Output "SHARED_FILES_OK count=$($names.Count)"
