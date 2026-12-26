# Saves Claude's 5-hour and weekly usage for Project Tracker. Claude Code runs this by itself. It uses no tokens.
$file = '__FILE__'
$now = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
try { $limits = ([Console]::In.ReadToEnd() | ConvertFrom-Json).rate_limits } catch { exit 0 }
if (-not $limits) { exit 0 }
$old = $null; try { $old = [IO.File]::ReadAllText($file) | ConvertFrom-Json } catch { }

# Several sessions can run at once. An older one must not put back a lower number.
function Pick($new, $was) {
    if ($null -eq $new -or $null -eq $new.used_percentage -or -not $new.resets_at) { return $was }
    if ($was) {
        if ([long]$was.resets_at -gt [long]$new.resets_at + 300) { return $was }
        $same = [Math]::Abs([long]$was.resets_at - [long]$new.resets_at) -le 300
        if ($same -and [double]$was.used -gt [double]$new.used_percentage -and $now - [long]$old.saved -lt 1800) { return $was }
    }
    return [pscustomobject]@{ used = [Math]::Round([double]$new.used_percentage, 1); resets_at = [long]$new.resets_at }
}
$hour = Pick $limits.five_hour $old.five_hour
$week = Pick $limits.seven_day $old.seven_day
$text = [pscustomobject]@{ format = 1; five_hour = $hour; seven_day = $week; saved = $now } | ConvertTo-Json -Depth 4
try { [IO.File]::WriteAllText("$file.$PID.tmp", $text); Move-Item -LiteralPath "$file.$PID.tmp" -Destination $file -Force } catch { }
$line = @(); if ($hour) { $line += "5-hour $([Math]::Round($hour.used))%" }; if ($week) { $line += "weekly $([Math]::Round($week.used))%" }
Write-Output ($line -join ', ')
