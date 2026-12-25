# Turns the CPU temperature on and off for real. This machine is virtual, so it may have no sensor to read.
$script:bad = 0; function Check($what, $ok) { if ($ok) { "  ok    $what" } else { "  FAIL  $what"; $script:bad++ } }
$exe = "$PWD\out\ProjectTracker.exe"; $dir = "$env:ProgramFiles\Project Tracker CPU Reader"
function Service { Get-Service ProjectTrackerCpu -ErrorAction SilentlyContinue }
function Driver { Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO' }
function Age { try { $m = [IO.MemoryMappedFiles.MemoryMappedFile]::OpenExisting('Global\ProjectTracker.CpuTemp', 'Read'); $v = $m.CreateViewAccessor(0, 32, 'Read'); $r = [pscustomobject]@{ Age = ([DateTime]::UtcNow.Ticks - $v.ReadInt64(16)) / 1e7; Heat = $v.ReadDouble(8) }; $v.Dispose(); $m.Dispose(); $r } catch { "        $($_.Exception.InnerException.Message)" | Out-Host; $null } }
Check 'the driver is not there to begin with' (!(Driver))
$p = Start-Process $exe '--cpu-reader-install' -PassThru -Wait; Check "turns on (answer $($p.ExitCode))" ($p.ExitCode -in 0, 5)
Check 'the driver is installed' (Driver); Check 'the reader runs' ((Service).Status -eq 'Running')
Start-Sleep 12; $a = Age; Check "it shares a fresh reading ($($a.Heat), $([math]::Round($a.Age, 1)) s old)" ($a -and $a.Age -lt 6)
$q = Get-Process -Id (Get-CimInstance Win32_Service -Filter "Name='ProjectTrackerCpu'").ProcessId; "        memory {0:N0} MB, processor time {1:N1} s" -f ($q.WorkingSet64 / 1MB), $q.CPU
$who = (Get-Acl $dir).Access | Where-Object { $_.IdentityReference -match 'Users|Everyone' -and $_.FileSystemRights -match 'Write|Modify|FullControl' }; Check 'only administrators can change its files' (!$who)
Check 'its unpacked parts stay in its own folder' (Test-Path "$dir\parts")
$p = Start-Process $exe '--cpu-reader-install' -PassThru -Wait; Check 'turning it on twice is fine' ($p.ExitCode -eq 0 -and (Service).Status -eq 'Running')
$p = Start-Process $exe '--cpu-reader-remove' -PassThru -Wait; Check "turns off (answer $($p.ExitCode))" ($p.ExitCode -in 0, 5)
Check 'the reader is gone' (!(Service)); Check 'the driver is gone' (!(Driver)); Check 'its folder is gone' (!(Test-Path $dir)); if ($script:bad) { exit 1 }
