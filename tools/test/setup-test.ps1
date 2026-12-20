# Setup test on a copy of testgame\ (never the real game): A) old release install + uninstall, B) new install +
# uninstall, C) update old -> new keeps settings, D) update refused while the launcher runs (no ~RF leftovers),
# E) update from the launcher (/restart) keeps deleted shortcuts away and reopens the launcher. Every step ends with an
# MD5 comparison against out\before.txt (made from the untouched game: "\<relative path>|<MD5>").
# Usage: powershell -File tools\test\setup-test.ps1 -Old <BallanceHD_Setup.exe of the last release> [-Work <folder>]
param([Parameter(Mandatory = $true)][string]$Old,
      [string]$Project = '',
      [string]$Work = (Join-Path $env:TEMP 'BallanceHD_setuptest'))
$ErrorActionPreference = 'Stop'
if (-not $Project) { $Project = Split-Path (Split-Path (Split-Path $MyInvocation.MyCommand.Path)) }
$work = $Work
$copy = Join-Path $work 'tg'
$regDir = Join-Path $work 'reg'
if (Test-Path $work) { Remove-Item -Recurse -Force $work }
New-Item -ItemType Directory -Force $work, $regDir | Out-Null
function Log($m) { Write-Output ("[{0:HH:mm:ss}] {1}" -f (Get-Date), $m) }

$uKey = 'HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\BallanceHDPatch'
$hadKey = Test-Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\BallanceHDPatch'
cmd /c "reg export ""$uKey"" ""$regDir\uninst.reg"" /y >nul 2>&1"
Log "Uninstall-Key vorher vorhanden: $hadKey"
$desk = Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) 'Ballance - HD Launcher.lnk'
$deskBefore = Test-Path $desk

$before = @{}
foreach ($l in Get-Content (Join-Path $Project 'out\before.txt')) { $p = $l.Split('|'); $before[$p[0]] = $p[1] }

function Compare-Original([string]$label) {
    $md5 = [Security.Cryptography.MD5]::Create()
    $now = @{}
    Get-ChildItem $copy -Recurse -File -Force | ForEach-Object {
        $rel = $_.FullName.Substring($copy.Length)
        $fs = [IO.File]::OpenRead($_.FullName)
        try { $now[$rel] = ([BitConverter]::ToString($md5.ComputeHash($fs)) -replace '-', '') } finally { $fs.Close() }
    }
    $diff = @()
    foreach ($k in $before.Keys) {
        if (-not $now.ContainsKey($k)) { $diff += "fehlt: $k" }
        elseif ($now[$k] -ne $before[$k]) { $diff += "geaendert: $k" }
    }
    foreach ($k in $now.Keys) { if (-not $before.ContainsKey($k)) { $diff += "zusaetzlich: $k" } }
    $origDirs = (Get-ChildItem (Join-Path $Project 'testgame') -Recurse -Directory).Count
    $nowDirs = (Get-ChildItem $copy -Recurse -Directory -Force).Count
    if ($origDirs -ne $nowDirs) { $diff += "Ordner: $nowDirs statt $origDirs" }
    Log ("{0}: {1} Unterschiede" -f $label, $diff.Count)
    $diff | Select-Object -First 15 | ForEach-Object { Log "   $_" }
    return $diff.Count
}

function Run-Setup([string]$exe, [string]$args2, [switch]$Uninstall) {
    $p = Start-Process -FilePath $exe -ArgumentList $args2 -PassThru -Wait
    if ($Uninstall) {
        $t = 0
        while ((Test-Path (Join-Path $copy '_HDPatch')) -and $t -lt 120) { Start-Sleep -Milliseconds 500; $t++ }
        Start-Sleep -Seconds 2
    }
    return $p.ExitCode
}
function Ver { ((Get-Content (Join-Path $copy '_HDPatch\install.ini')) -match '^Version=') -join '' }
function Uninstall-Copy([string]$label) {
    Log ("$label Deinstallation, Exit " + (Run-Setup (Join-Path $copy '_HDPatch\BallanceHD_Setup.exe') "/uninstall /silent /dir=`"$copy`"" -Uninstall))
}

$new = Join-Path $Project 'out\BallanceHD_Setup.exe'
$opts = "/install /silent /nodesktop /nostartmenu /nobonus /dir=`"$copy`""
$result = [ordered]@{}
try {
    robocopy (Join-Path $Project 'testgame') $copy /MIR /NFL /NDL /NJH /NJS /NP /R:1 /W:1 | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "robocopy $LASTEXITCODE" }
    $result.Start = Compare-Original 'Kopie vor dem Test'

    # A) old release installs and uninstalls cleanly (base line)
    Log ('A) Installation 2.2.0, Exit ' + (Run-Setup $Old $opts) + ', ' + (Ver))
    Uninstall-Copy 'A)'
    $result.A = Compare-Original 'A) 2.2.0 nach Deinstallation'

    # B) new version: fresh install, settings written, uninstall
    Log ('B) Installation 2.4.0, Exit ' + (Run-Setup $new $opts) + ', ' + (Ver))
    $ini = Get-Content (Join-Path $copy '_HDPatch\BallanceHD.ini')
    Log ('   [Launcher]: ' + (($ini | Where-Object { $_ -match '^(Language|UpdateCheck|Sounds)=' }) -join ', '))
    $lp = Start-Process (Join-Path $copy 'BallanceHDLauncher.exe') -ArgumentList '/apply' -PassThru -Wait
    Log "   Launcher /apply Exit $($lp.ExitCode)"
    $reg = Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\BallanceHDPatch'
    Log "   Apps & Features: $($reg.DisplayName) $($reg.DisplayVersion), Publisher $($reg.Publisher)"
    $result.Bpublisher = $reg.Publisher -eq 'BockwurstWilly'
    $ico = Join-Path $copy '_HDPatch\ballance-hd.ico'
    Log "   HD-Icon: $(Test-Path $ico), DisplayIcon: $($reg.DisplayIcon)"
    $result.Bicon = (Test-Path $ico) -and ($reg.DisplayIcon -eq $ico)
    if (Test-Path $ico) { Copy-Item $ico (Join-Path $work 'ballance-hd.ico') }
    Uninstall-Copy 'B)'
    $result.B = Compare-Original 'B) 2.4.0 nach Deinstallation'

    # C) update 2.2.0 -> 2.4.0 keeps changed settings (also values written as "false")
    Log ('C) Installation 2.2.0, Exit ' + (Run-Setup $Old $opts))
    $iniPath = Join-Path $copy '_HDPatch\BallanceHD.ini'
    $t = [IO.File]::ReadAllText($iniPath)
    $t = $t -replace '(?m)^DeadZone=.*$', 'DeadZone=45' -replace '(?m)^Widescreen=.*$', 'Widescreen=false' -replace '(?m)^Mode=.*$', 'Mode=window'
    [IO.File]::WriteAllText($iniPath, $t)
    $pIni = Join-Path $copy 'BallanceHD\Settings.ini'
    $pt = [IO.File]::ReadAllText($pIni) -replace '(?m)^CameraSpeed=.*$', 'CameraSpeed=150'
    [IO.File]::WriteAllText($pIni, $pt)
    Log '   geaendert: DeadZone=45, Widescreen=false, Mode=window, CameraSpeed=150'
    Log ('C) Update auf 2.4.0, Exit ' + (Run-Setup $new $opts) + ', ' + (Ver))
    $ini = Get-Content $iniPath; $pini = Get-Content $pIni
    $kept = ($ini -contains 'DeadZone=45') -and ($ini -contains 'Widescreen=0') -and ($ini -contains 'Mode=window') -and ($pini -contains 'CameraSpeed=150')
    Log ('   erhalten: ' + $kept + '; ' + (($ini | Where-Object { $_ -match '^(DeadZone|Widescreen|Mode)=' }) -join ', ') + ', ' + (($pini | Where-Object { $_ -match '^CameraSpeed=' }) -join ''))
    $result.Ckept = $kept
    Uninstall-Copy 'C)'
    $result.C = Compare-Original 'C) nach Update + Deinstallation'

    # D) update while the launcher of this folder runs -> refused, no ~RF leftovers; after closing it -> works
    Log ('D) Installation 2.4.0, Exit ' + (Run-Setup $new $opts))
    $lp = Start-Process (Join-Path $copy 'BallanceHDLauncher.exe') -WindowStyle Minimized -PassThru
    Start-Sleep -Seconds 3
    $t0 = Get-Date
    $exitLocked = Run-Setup $new $opts
    $secs = [int]((Get-Date) - $t0).TotalSeconds
    $logTxt = Get-Content (Join-Path $env:TEMP 'BallanceHD_Setup.log') -Raw
    Log "D) Update bei laufendem Launcher: Exit $exitLocked nach $secs s; $((($logTxt -split "`n") | Where-Object { $_ -like '!!*' } | Select-Object -First 1))"
    $left = @(Get-ChildItem $copy -Recurse -Filter '*~RF*' -Force).Count
    Log "   Reste *~RF*.TMP: $left"
    Stop-Process -Id $lp.Id -Force -ErrorAction SilentlyContinue
    Start-Sleep -Seconds 1
    Log ('D) Update nach Schliessen, Exit ' + (Run-Setup $new $opts))
    $result.Drefused = ($exitLocked -eq 1) -and ($left -eq 0)
    Uninstall-Copy 'D)'
    $result.D = Compare-Original 'D) nach Update-Sperre + Deinstallation'

    # E) update from the launcher (/restart): deleted shortcuts stay away, the launcher opens again
    Log ('E) Installation 2.4.0 ohne Desktop-Verknuepfung, Exit ' + (Run-Setup $new $opts))
    $exe = Join-Path $copy 'BallanceHDLauncher.exe'
    # not Start-Process -Wait: that would also wait for the launcher the setup opens again
    $sp = Start-Process -FilePath $new -ArgumentList "/install /silent /restart /dir=`"$copy`"" -PassThru
    $sp.WaitForExit()
    $e = $sp.ExitCode
    Start-Sleep -Seconds 3
    $relaunched = @(Get-Process BallanceHDLauncher -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe })
    Log "E) Update mit /restart: Exit $e, Launcher wieder offen: $($relaunched.Count -gt 0), Desktop-Verknuepfung neu angelegt: $((Test-Path $desk) -and -not $deskBefore)"
    $relaunched | ForEach-Object { Stop-Process -Id $_.Id -Force }
    $result.Erestart = ($e -eq 0) -and ($relaunched.Count -gt 0) -and -not ((Test-Path $desk) -and -not $deskBefore)
    Start-Sleep -Seconds 1
    Uninstall-Copy 'E)'
    $result.E = Compare-Original 'E) nach Update mit Neustart + Deinstallation'
}
finally {
    if ($hadKey) { foreach ($f in Get-ChildItem $regDir -Filter *.reg) { cmd /c "reg import ""$($f.FullName)"" >nul 2>&1" } }
    else { cmd /c "reg delete ""$uKey"" /f >nul 2>&1" }
    Log ("Uninstall-Key danach vorhanden: " + (Test-Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\BallanceHDPatch'))
    Log ("Desktop-Verknuepfung danach: " + (Test-Path $desk) + " (vorher $deskBefore)")
}
Log ('ERGEBNIS: ' + (($result.GetEnumerator() | ForEach-Object { "$($_.Key)=$($_.Value)" }) -join '  '))
