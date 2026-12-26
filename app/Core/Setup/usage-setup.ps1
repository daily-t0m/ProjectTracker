& {
# Shows Claude's 5-hour and weekly usage in Project Tracker. Run this once, in the Windows account where you use Claude Code.
# It adds one small script and one line to Claude Code's settings. It needs no administrator rights and reads no keys.
$folder = '__FOLDER__'
$claude = if ($env:CLAUDE_CONFIG_DIR) { $env:CLAUDE_CONFIG_DIR } else { Join-Path $env:USERPROFILE '.claude' }
$script = Join-Path $claude 'usage-status.ps1'
$settings = Join-Path $claude 'settings.json'
$plain = New-Object Text.UTF8Encoding $false
Write-Host "Windows account: $env:USERNAME"
if (-not (Test-Path -LiteralPath $folder)) { Write-Host "STOPPED. $folder doesn't exist on this PC. Nothing was changed." -ForegroundColor Yellow; return }
if (-not (Test-Path -LiteralPath (Join-Path $claude 'projects'))) { Write-Host "STOPPED. Claude Code hasn't been used in this Windows account. Run this in the account that uses it. Nothing was changed." -ForegroundColor Yellow; return }

$code = @'
__SCRIPT__
'@
$run = 'powershell -NoProfile -ExecutionPolicy RemoteSigned -File "' + $script.Replace('\', '/') + '"'
$entry = '"statusLine": { "type": "command", "command": ' + ($run | ConvertTo-Json) + ' }'
$old = if (Test-Path -LiteralPath $settings) { [IO.File]::ReadAllText($settings) } else { '' }
$new = $null
if ($old.Trim()) {
    try { $now = $old | ConvertFrom-Json } catch { Write-Host "STOPPED. $settings isn't plain JSON, so it was left alone." -ForegroundColor Yellow; return }
    if ($now.statusLine) {
        if ("$($now.statusLine.command)" -notlike '*usage-status.ps1*') { Write-Host "STOPPED. You already have a status line, so it was left alone: $($now.statusLine.command)" -ForegroundColor Yellow; return }
    } else {
        $at = $old.IndexOf('{') + 1; $rest = $old.Substring($at); $comma = if ($rest.TrimStart().StartsWith('}')) { "`r`n" } else { ',' }
        $new = $old.Substring(0, $at) + "`r`n  " + $entry + $comma + $rest
    }
} else { $new = "{`r`n  $entry`r`n}`r`n" }
if ($new) { try { $null = $new | ConvertFrom-Json } catch { Write-Host 'STOPPED. The settings could not be changed safely. Nothing was changed.' -ForegroundColor Yellow; return } }

try {
    [IO.File]::WriteAllText($script, $code, $plain)
    if ($new) {
        if ($old.Trim()) { [IO.File]::WriteAllText("$settings.before-usage", $old, $plain) }
        [IO.File]::WriteAllText($settings, $new, $plain)
    }
} catch { Write-Host "STOPPED. $($_.Exception.Message)" -ForegroundColor Yellow; return }
Write-Host 'DONE. The numbers arrive after the next Claude Code reply.' -ForegroundColor Green
}
