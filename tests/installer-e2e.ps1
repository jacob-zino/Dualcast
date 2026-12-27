# Installs, reinstalls and uninstalls PodPC for real. Meant for a throwaway machine (GitHub's runners):
# it refuses to run anywhere else, because it would replace your own PodPC.
param([string]$Setup = "$PSScriptRoot\..\PodPCSetup.exe")
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true') { throw 'Only for a throwaway CI machine.' }
$Setup = (Resolve-Path $Setup).Path
$app = "$env:USERPROFILE\.airpods-autoswitch\app"; $pf = "$env:ProgramFiles\PodPC"
$startup = [Environment]::GetFolderPath('Startup'); $programs = [Environment]::GetFolderPath('Programs')
$arp = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\PodPC'
$script:bad = 0
function Check($what, $ok) { if ($ok) { "  ok    $what" } else { "  FAIL  $what"; $script:bad++ } }
# the real download, unattended; its exit code is the setup program's own
function Invoke-Setup($a) { $p = Start-Process $Setup -ArgumentList "/VERYSILENT /SUPPRESSMSGBOXES /ARGS=`"$a`"" -PassThru; if (-not $p.WaitForExit(120000)) { $p.Kill(); throw "setup hung: $a" }; $p.ExitCode }
function Test-Task($t) { $ErrorActionPreference = 'Continue'; schtasks.exe /query /tn $t 2>$null | Out-Null; $LASTEXITCODE -eq 0 }

'== install, with settings already there'
New-Item -ItemType Directory -Force $app | Out-Null
Set-Content "$app\settings.txt" "auto=1`r`near_pause=0"
$rc = Invoke-Setup '--install --mac 001122334455 --model 202D --colour red --mic'
Check "setup exit code 0 (got $rc)" ($rc -eq 0)
Check 'PodPC.exe installed' (Test-Path "$app\PodPC.exe")
Check 'the app says what it is' ((Get-Item "$app\PodPC.exe").VersionInfo.CompanyName -eq 'jallkay' -and (Get-Item "$app\PodPC.exe").VersionInfo.FileVersion -eq (Get-ItemProperty $arp).DisplayVersion + '.0')
Check 'startup entry' (Test-Path "$startup\PodPC.lnk")
Check 'start menu entry' (Test-Path "$programs\PodPC.lnk")
Check 'listed in Installed apps' (Test-Path $arp)
Check 'settings kept' ((Get-Content "$app\settings.txt") -contains 'ear_pause=0')
# setup writes it for that pair (colour_for); once the app has taken it over and saved, it's plain colour=
function Test-Colour { $s = Get-Content "$app\settings.txt"; $s -contains 'colour_for=001122334455,red' -or $s -contains 'colour=red' }
Check 'colour saved' (Test-Colour)
Check 'microphone tasks added' ((Test-Task '\PodPC\HandsFree On') -and (Test-Task '\PodPC\HandsFree Off'))
Start-Sleep 12
$p = Get-Process PodPC -ErrorAction SilentlyContinue
Check 'app is running 12 s after setup, with no Bluetooth on this PC' ($null -ne $p)
if (Test-Path "$app\podpc.log") { Get-Content "$app\podpc.log" -Tail 15 | ForEach-Object { "        $_" } }

'== install again over the top'
$rc = Invoke-Setup '--install --mac 001122334455 --no-launch'
Check "second install exit code 0 (got $rc)" ($rc -eq 0)
Check 'colour still there, after the app has run' (Test-Colour)

'== uninstall'
$p = Start-Process "$app\PodPCSetup.exe" -ArgumentList '--uninstall --quiet' -PassThru; [void]$p.WaitForExit(120000)
Check "uninstall exit code 0 (got $($p.ExitCode))" ($p.ExitCode -eq 0)
for ($i = 0; $i -lt 20 -and (Test-Path $app); $i++) { Start-Sleep 1 }
Check 'app folder gone' (-not (Test-Path $app))
Check 'not running' ($null -eq (Get-Process PodPC -ErrorAction SilentlyContinue))
Check 'shortcuts gone' (-not (Test-Path "$startup\PodPC.lnk") -and -not (Test-Path "$programs\PodPC.lnk"))
Check 'not listed in Installed apps' (-not (Test-Path $arp))
Check 'microphone tasks gone' (-not (Test-Task '\PodPC\HandsFree On') -and -not (Test-Task '\PodPC\HandsFree Off'))
if (Test-Path $pf) { "        left in Program Files: $((Get-ChildItem $pf).Name -join ', ')" }

if ($script:bad) { throw "$($script:bad) check(s) failed" }
'All installer checks passed.'
exit 0      # not schtasks' last exit code
