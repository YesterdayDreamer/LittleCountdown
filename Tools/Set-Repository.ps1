param([Parameter(Mandatory=$true)][ValidatePattern('^[a-zA-Z0-9](?:[a-zA-Z0-9-]*[a-zA-Z0-9])?$')][string]$Owner)
$ErrorActionPreference = 'Stop'
if ($Owner.Length -gt 39 -or $Owner.Contains('--') -or $Owner -ne $Owner.Trim()) { throw 'Invalid GitHub owner.' }
$root = Split-Path -Parent $PSScriptRoot
$app = 'LittleCountdown'
$url = "https://github.com/$Owner/$app/releases/latest"
$utf = [Text.UTF8Encoding]::new($false)
$updates = @{}
foreach ($readme in 'README.md','README.en.md') {
    $file = Join-Path $root $readme
    $contents = [IO.File]::ReadAllText($file)
    $pattern = '(?m)^(\*\*\[[^\r\n\]]+\]\()(?:docs/download\.md|https://github\.com/[\w-]+/' + $app + '/releases/latest)(\)\*\*)'
    if ([regex]::Matches($contents, $pattern).Count -ne 1) { throw "Check the download link in $readme" }
    $updates[$file] = [regex]::Replace($contents, $pattern, ('$1' + $url + '$2'))
}
foreach ($file in $updates.Keys) { [IO.File]::WriteAllText($file, $updates[$file], $utf) }
[IO.File]::WriteAllText((Join-Path $root 'Source\GitHubOwner.txt'), ($Owner + [char]10), [Text.Encoding]::ASCII)
Write-Output "Updated both READMEs and release owner for $Owner/$app. Rebuild to embed this value."
