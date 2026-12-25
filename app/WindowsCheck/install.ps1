# Installs, installs over, breaks an update on purpose and uninstalls, the way it happens on a real PC.
param($Setup, $Broken, $Version)
$script:bad = 0; function Check($what, $ok) { if ($ok) { "  ok    $what" } else { "  FAIL  $what"; $script:bad++ } }
$dir = "$env:LOCALAPPDATA\Programs\Project Tracker"; $exe = "$dir\ProjectTracker.exe"; $link = "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\Project Tracker.lnk"; $data = "$env:APPDATA\ProjectTracker"
function Listed { Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*' -ErrorAction SilentlyContinue | Where-Object DisplayName -eq 'Project Tracker' }
function Run($file) { $p = Start-Process $file '/SILENT /SP- /NOCANCEL /SUPPRESSMSGBOXES' -PassThru; if (!$p.WaitForExit(120000)) { "setup hung"; $p.Kill() }; Start-Sleep 6 }
function Open { @(Get-Process ProjectTracker -ErrorAction SilentlyContinue) }
"Installer: {0:N0} MB" -f ((Get-Item $Setup).Length / 1MB); Get-Process ProjectTracker -ErrorAction SilentlyContinue | Stop-Process -Force
Run $Setup; Check 'installs without administrator rights, in the user folder' (Test-Path $exe); Check 'Start menu entry' (Test-Path $link); Check "in Windows' app list as version $((Listed).DisplayVersion)" ((Listed).DisplayVersion -eq $Version); Check 'opens by itself afterwards' ((Open).Count -eq 1)
New-Item -ItemType Directory -Force $data | Out-Null; Set-Content "$data\marker.json" 'keep'; $first = (Open)[0].Id; $hash = (Get-FileHash $exe).Hash
Run $Setup; Check 'installs over a running copy and reopens it' ((Open).Count -eq 1 -and (Open)[0].Id -ne $first); Check 'still one entry in the app list' (@(Listed).Count -eq 1); Check 'settings are kept' ((Get-Content "$data\marker.json") -eq 'keep')
Run $Broken; Check 'an update that cannot start is undone' ((Get-FileHash $exe).Hash -eq $hash); Check 'and the old version is running again' ((Open).Count -eq 1)
$un = (Listed).UninstallString.Trim('"'); Start-Process $un '/VERYSILENT /SUPPRESSMSGBOXES' -Wait; Start-Sleep 5; Check 'uninstalls cleanly' (!(Test-Path $exe) -and !(Test-Path $link) -and !(Listed) -and (Open).Count -eq 0); Remove-Item "$data\marker.json"
if ($script:bad) { exit 1 }
