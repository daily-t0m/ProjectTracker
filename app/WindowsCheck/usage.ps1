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
$null = Send 'not json'; Check 'broken input changes nothing' ((Saved).five_hour.used -eq 3); Check 'no leftover files' (@(Get-ChildItem $dir -Filter *.tmp).Count -eq 0)

# The setup command, as the app copies it.
$folder = "$env:RUNNER_TEMP\it's my work"; $claude = "$env:RUNNER_TEMP\claude home"; New-Item -ItemType Directory -Force $folder, $claude | Out-Null; $cmd = "$dir\setup.ps1"; $set = "$claude\settings.json"
$env:SETUP_OUT = $cmd; $env:SETUP_FOLDER = $folder; dotnet run --project app/Tests -c Release | Out-Null; $env:SETUP_OUT = ''; $env:CLAUDE_CONFIG_DIR = $claude
function Setup { powershell -NoProfile -ExecutionPolicy RemoteSigned -File $cmd 6>&1 | Out-String }
$r = Setup; Check 'stops where Claude Code was never used' ($r -match 'STOPPED' -and !(Test-Path $set)); New-Item -ItemType Directory "$claude\projects" | Out-Null
$r = Setup; $j = Get-Content $set -Raw | ConvertFrom-Json; Check 'sets up from nothing' ($r -match 'DONE' -and $j.statusLine.command -like '*usage-status.ps1*' -and (Test-Path "$claude\usage-status.ps1"))
$line = "{`"rate_limits`":{`"five_hour`":{`"used_percentage`":12,`"resets_at`":$five},`"seven_day`":{`"used_percentage`":34,`"resets_at`":$week}}}"
$line | & cmd /c $j.statusLine.command | Out-Null; $u = Get-Content "$folder\claude-usage.json" -Raw | ConvertFrom-Json; Check 'the exact command it saved works' ($u.five_hour.used -eq 12 -and $u.seven_day.used -eq 34)
$bash = "$env:ProgramFiles\Git\bin\bash.exe"; Remove-Item "$folder\claude-usage.json"; $line | & $bash -c $j.statusLine.command.Replace('"', "'") | Out-Null; Check 'and through Git Bash' (Test-Path "$folder\claude-usage.json")
$r = Setup; Check 'running it twice is fine' ($r -match 'DONE' -and ([regex]::Matches((Get-Content $set -Raw), 'statusLine').Count -eq 1))
$mine = "{`r`n  `"model`": `"opus`",`r`n  `"permissions`": { `"allow`": [`"Bash(ls:*)`"], `"deny`": [] },`r`n  `"when`": `"2026-12-26T01:02:03Z`"`r`n}"; [IO.File]::WriteAllText($set, $mine); $r = Setup; $t = Get-Content $set -Raw
Check 'other settings stay exactly as they were' ($r -match 'DONE' -and $t.EndsWith($mine.Substring(1)) -and ($t | ConvertFrom-Json).permissions.allow -eq 'Bash(ls:*)' -and (Get-Content "$set.before-usage" -Raw) -eq $mine)
[IO.File]::WriteAllText($set, '{ }'); $r = Setup; Check 'empty settings work' (($r -match 'DONE') -and (Get-Content $set -Raw | ConvertFrom-Json).statusLine)
$own = '{"statusLine":{"type":"command","command":"my-own"}}'; [IO.File]::WriteAllText($set, $own); $r = Setup; Check "someone's own status line is left alone" ($r -match 'STOPPED' -and (Get-Content $set -Raw) -eq $own)
[IO.File]::WriteAllText($set, '{ broken'); $r = Setup; Check 'broken settings are left alone' ($r -match 'STOPPED' -and (Get-Content $set -Raw) -eq '{ broken')
Remove-Item $set; $r = Get-Content $cmd -Raw | powershell -NoProfile -Command - 6>&1 | Out-String; Check 'pasting it in works too' (Test-Path $set); $env:CLAUDE_CONFIG_DIR = ''
if ($script:bad) { exit 1 }
