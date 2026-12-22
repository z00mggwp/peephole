# Lets the real program run, writes what Windows would write, and looks at what it does.
# This adds an entry to the notes of Windows, so it is meant for a test machine.
$ErrorActionPreference = 'Stop'
if (-not $env:CI) { throw 'Only for a test machine (set CI=1 to run it anyway)' }
$exe = "$(Resolve-Path "$PSScriptRoot\..\build\Peephole.exe")"
$history = "$env:APPDATA\Peephole\history.csv"
$store = 'Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore'
function Test-That($what, $ok) { if ($ok) { "ok    $what" } else { "FAIL  $what"; $script:bad = $true } }
function Wait-For($what, [scriptblock]$ready) { foreach ($i in 1..60) { if (& $ready) { Test-That "$what (after $($i * 0.25) s)" $true; return }; Start-Sleep -Milliseconds 250 }; Test-That $what $false }
function Write-Use($kind, $program, $start, $stop) {
    $k = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey("$store\$kind\NonPackaged\" + $program.Replace('\', '#'))
    if ($start) { $k.SetValue('LastUsedTimeStart', $start.ToFileTimeUtc(), 'QWord') }
    $k.SetValue('LastUsedTimeStop', $(if ($stop) { $stop.ToFileTimeUtc() } else { [long]0 }), 'QWord')
    $k.Close()
}
function Invoke-List { $f = New-TemporaryFile; $p = Start-Process $exe '--list' -RedirectStandardOutput $f -PassThru -Wait; [pscustomobject]@{ Code = $p.ExitCode; Text = (Get-Content $f -Raw) } }

$r = Invoke-List
"What Windows has written down on this machine:`n$($r.Text)"
Test-That 'nobody is listening at first' ($r.Code -eq 0)

# A real program that runs, so that "in use" can be true
$program = "$env:windir\System32\timeout.exe"
$other = Start-Process powershell '-Command', 'Start-Sleep 60' -PassThru -WindowStyle Hidden
$program = $other.Path
$peephole = Start-Process $exe '--tray' -PassThru
Wait-For 'it starts' { (Get-Process -Id $peephole.Id -ErrorAction SilentlyContinue) -and (Get-Process -Id $peephole.Id).Threads.Count -gt 3 }
Start-Sleep 2
Write-Use 'microphone' $program ([DateTime]::UtcNow) $null
Wait-For 'a program begins to listen, and it is in the history' { (Test-Path $history) -and ((Get-Content $history -Raw) -match 'Microphone,[^,]+,,') }
$r = Invoke-List
Test-That 'the command line says so too' ($r.Code -eq 1 -and $r.Text -match 'IN USE NOW')
Write-Use 'microphone' $program $null ([DateTime]::UtcNow)
Wait-For 'it stops, and the end is in the history' { (Get-Content $history -Raw) -match 'Microphone,[^,]+,20[^,]+,' }
Write-Use 'webcam' $program ([DateTime]::UtcNow) $null
Wait-For 'the camera too' { (Get-Content $history -Raw) -match 'Camera,[^,]+,,' }
Start-Process $exe
Start-Sleep 3
Test-That 'a second start does not make a second program' (@(Get-Process Peephole).Count -eq 1)
$p = Get-Process -Id $peephole.Id
$before = $p.TotalProcessorTime.TotalSeconds
Start-Sleep 5
$p.Refresh()
"      memory: $([int]($p.PrivateMemorySize64 / 1MB)) MB, processor time in 5 seconds with the window open: $([math]::Round($p.TotalProcessorTime.TotalSeconds - $before, 2)) s"
Test-That 'it is still running' (-not $p.HasExited)
Stop-Process -Id $peephole.Id, $other.Id -Force
foreach ($kind in 'microphone', 'webcam') { [Microsoft.Win32.Registry]::CurrentUser.DeleteSubKeyTree("$store\$kind\NonPackaged\" + $program.Replace('\', '#'), $false) }
if ($bad) { exit 1 }
