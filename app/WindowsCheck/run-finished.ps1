# Starts the finished app the way a person will and checks that it leaves other files alone.
$ErrorActionPreference = 'Stop'; $script:bad = 0
function Check($what, $ok) { if ($ok) { "  ok    $what" } else { "  FAIL  $what"; $script:bad++ } }
$exe = Resolve-Path out/ProjectTracker.exe; "Finished app: {0:N0} MB, {1} file(s)" -f ((Get-Item $exe).Length / 1MB), (Get-ChildItem out).Count
New-Item -ItemType Directory -Force C:\ProjectTracker\RacingGame\maps, C:\ProjectTracker\SalesReport | Out-Null
Set-Content C:\ProjectTracker\RacingGame\STATUS.md "Adding the glow"; Set-Content C:\ProjectTracker\RacingGame\maps\volcano.js "x"; Set-Content C:\ProjectTracker\SalesReport\progress.json '{"state":"working"}'
function Print { Get-ChildItem C:\ProjectTracker -Recurse | ForEach-Object { "$($_.FullName)|$([IO.File]::GetLastWriteTimeUtc($_.FullName).Ticks)|$($_.CreationTimeUtc.Ticks)|$($_.Attributes)|$(if (!$_.PSIsContainer) { (Get-FileHash $_).Hash })" } }
Start-Sleep 3; $was = Print; $docs = Get-ChildItem $env:USERPROFILE -Force | Select-Object -Expand Name
$p = Start-Process $exe -PassThru; Start-Sleep 14; $p.Refresh()
Check "starts and shows its window ($($p.MainWindowTitle))" (!$p.HasExited -and $p.MainWindowTitle -eq 'Project Tracker' -and $p.Responding)
"        memory: {0:N0} MB" -f ($p.WorkingSet64 / 1MB); $a = $p.TotalProcessorTime; Start-Sleep 8; $p.Refresh(); "        load on one core with the settings page open: {0:N1}%" -f (100 * ($p.TotalProcessorTime - $a).TotalSeconds / 8)
try { Add-Type -AssemblyName System.Windows.Forms, System.Drawing; $s = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds; $b = New-Object System.Drawing.Bitmap $s.Width, $s.Height; $g = [System.Drawing.Graphics]::FromImage($b); $g.CopyFromScreen($s.Location, [System.Drawing.Point]::Empty, $s.Size); New-Item -ItemType Directory -Force pictures | Out-Null; $b.Save("$PWD\pictures\20-real-screen.png") } catch { "        no screen picture: $_" }
$q = Start-Process $exe -PassThru; Check 'a second copy just opens the first' ($q.WaitForExit(15000)); $p.CloseMainWindow() | Out-Null; Start-Sleep 3; $p.Refresh(); Check 'closing the window keeps it in the tray' (!$p.HasExited)
$diff = Compare-Object $was (Print); $diff | ForEach-Object { "        DIFF $($_.SideIndicator) $($_.InputObject)" }; Check 'C:\ProjectTracker is exactly as it was' (!$diff)
"        settings folder: " + ((Get-ChildItem "$env:APPDATA\ProjectTracker" -ErrorAction SilentlyContinue | Select-Object -Expand Name) -join ', ')
"        unpacked by Windows .NET into: " + ((Get-ChildItem "$env:TEMP\.net" -ErrorAction SilentlyContinue | Select-Object -Expand FullName) -join ', ')
Check 'nothing new in the user folder' (!(Compare-Object $docs (Get-ChildItem $env:USERPROFILE -Force | Select-Object -Expand Name)))
Check 'does not start with Windows unless asked' (!(Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -ErrorAction SilentlyContinue).ProjectTracker)
Stop-Process $p -Force; if ($script:bad) { exit 1 }
