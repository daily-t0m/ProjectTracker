# Runs the real status line script the way Claude Code does, in Windows' own PowerShell.
$script:bad = 0; function Check($what, $ok) { if ($ok) { "  ok    $what" } else { "  FAIL  $what"; $script:bad++ } }
$dir = "$env:RUNNER_TEMP\usage test"; New-Item -ItemType Directory -Force $dir | Out-Null; $file = "$dir\claude-usage.json"; $ps = "$dir\usage-status.ps1"
[IO.File]::WriteAllText($ps, [IO.File]::ReadAllText("$PWD\app\Core\Setup\usage-status.ps1").Replace('__FILE__', $file)); $now = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds(); $five = $now + 6000; $week = $now + 300000
function Send($json) { $json | powershell -NoProfile -ExecutionPolicy RemoteSigned -File $ps }
function Saved { Get-Content $file -Raw | ConvertFrom-Json }
$null = Send '{"model":{"display_name":"x"}}'; Check 'nothing is saved before Claude gives numbers' (!(Test-Path $file))
$said = Send "{`"rate_limits`":{`"five_hour`":{`"used_percentage`":42.25,`"resets_at`":$five},`"seven_day`":{`"used_percentage`":61,`"resets_at`":$week}}}"; $s = Saved
Check "saves both limits and prints them: $said" ($s.five_hour.used -eq 42.2 -and $s.seven_day.used -eq 61 -and $s.five_hour.resets_at -eq $five -and $said -match '5-hour 42%, weekly 61%')
$null = Send "{`"rate_limits`":{`"five_hour`":{`"used_percentage`":10,`"resets_at`":$five}}}"; $s = Saved; Check "an older session can't lower it" ($s.five_hour.used -eq 42.2 -and $s.seven_day.used -eq 61)
$null = Send "{`"rate_limits`":{`"five_hour`":{`"used_percentage`":3,`"resets_at`":$($five + 18000)}}}"; $s = Saved; Check 'a new 5-hour window starts over' ($s.five_hour.used -eq 3)
$null = Send 'not json'; Check 'broken input changes nothing' ((Saved).five_hour.used -eq 3); Check 'no leftover files' (@(Get-ChildItem $dir -Filter *.tmp).Count -eq 0); if ($script:bad) { exit 1 }
