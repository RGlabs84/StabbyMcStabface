# run-autotest.ps1 [-Only <letters>] [-Dry] : StabbyMcStabface's unattended in-game test on WINDOWS, single player (sp).
# The Linux runner (run-autotest.sh) covers the other modes; they need a local dedicated server and are not ported.
#
# IT OPENS A GAME WINDOW: only with the owner's go. One heavy job at a time on this machine.
#
# What it never touches:
#   - the Steam install: the game is mirrored to a private copy (testbed\game) and BepInEx's winhttp.dll goes only there;
#   - the real saves: the driver sends every save to testbed\saves (STABBY_AUTOTEST_SAVEDIR) and refuses to run without it;
#   - the real Player.log: -logFile writes it into the results;
#   - the game's settings in the registry (HKCU\Software\IronGate\Valheim): exported before and put back after.
#
# Exit: 0 PASS, 1 FAIL, 4 NOT ASSESSED, 2 setup error (nothing run), 3 not safe to start.
param([string]$Only = "", [switch]$Dry, [int]$Timeout = 2700)
$ErrorActionPreference = "Stop"

$Here = $PSScriptRoot
$Mod = (Resolve-Path "$Here\..\..").Path
$LT = (Resolve-Path "$Mod\..\libs-Tools").Path
$PackZip = "$LT\denikson-BepInExPack_Valheim-5.4.2360.zip"
$SteamGame = "C:\Program Files (x86)\Steam\steamapps\common\Valheim"
$Base = "$env:USERPROFILE\valheim-testbed\autotest-stabby"
$Game = "$Base\game"
$Saves = "$Base\saves"
$Pack = "$Base\pack"
$Results = "$Base\results-$(Get-Date -Format yyyyMMdd-HHmmss)"
$ModDll = "$Mod\bin\Release\net48\StabbyMcStabface.dll"
$DriverDll = "$Here\bin\StabbyAutoTest.dll"
$PrefsKey = "HKCU\Software\IronGate\Valheim"

function Stale($dll, $root, $skip) {
    $t = (Get-Item $dll).LastWriteTime
    Get-ChildItem $root -Recurse -File -Include *.cs, *.csproj |
        Where-Object { $p = $_.FullName; -not ($skip | Where-Object { $p.StartsWith($_) }) -and $_.LastWriteTime -gt $t }
}

# ---- preflight
foreach ($f in @($PackZip, "$SteamGame\valheim.exe", $ModDll, $DriverDll)) {
    if (-not (Test-Path $f)) { Write-Output "missing $f"; exit 2 }
}
$staleMod = Stale $ModDll $Mod @("$Mod\tools", "$Mod\bin", "$Mod\obj", "$Mod\HexiumDist")
$staleDrv = Stale $DriverDll "$Here\src" @()
if ($staleMod -or $staleDrv) { Write-Output "a DLL is older than its sources (rebuild first):"; ($staleMod + $staleDrv) | ForEach-Object { "  " + $_.FullName }; exit 2 }
$steam = Get-Process steam -ErrorAction SilentlyContinue
$running = Get-Process valheim -ErrorAction SilentlyContinue
Write-Output "mod     $ModDll ($((Get-FileHash $ModDll -Algorithm MD5).Hash.Substring(0,8)))"
Write-Output "driver  $DriverDll"
Write-Output "game    $SteamGame -> $Game (private copy)"
Write-Output "saves   $Saves"
Write-Output "results $Results"
Write-Output ("steam   " + $(if ($steam) { "running" } else { "NOT running" }))
Write-Output ("valheim " + $(if ($running) { "a client is RUNNING" } else { "none running" }))
if ($Dry) { exit 0 }
if (-not $steam) { Write-Output "start Steam first (the game logs in through it)"; exit 3 }
if ($running) { Write-Output "a Valheim client is running (maybe the owner's): not starting another"; exit 3 }

New-Item -ItemType Directory -Force $Results, $Saves | Out-Null

# ---- the private game copy, mirrored from the install each run (BepInEx's files are kept out of the mirror)
robocopy $SteamGame $Game /MIR /XD BepInEx /XF winhttp.dll doorstop_config.ini /R:2 /W:5 /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { Write-Output "copying the game failed (robocopy $LASTEXITCODE)"; exit 2 }
if (-not (Test-Path "$Pack\BepInExPack_Valheim")) { Expand-Archive $PackZip $Pack -Force }
$bp = "$Pack\BepInExPack_Valheim"
Copy-Item "$bp\winhttp.dll", "$bp\doorstop_config.ini" $Game -Force
if (Test-Path "$Game\BepInEx") { Remove-Item "$Game\BepInEx" -Recurse -Force }   # a fresh profile: default settings every run
New-Item -ItemType Directory -Force "$Game\BepInEx\config", "$Game\BepInEx\plugins\Wubarrk-StabbyMcStabface", "$Game\BepInEx\plugins\StabbyAutoTest" | Out-Null
Copy-Item "$bp\BepInEx\core" "$Game\BepInEx\" -Recurse -Force
Copy-Item "$bp\BepInEx\config\BepInEx.cfg" "$Game\BepInEx\config\" -Force
Copy-Item $ModDll "$Game\BepInEx\plugins\Wubarrk-StabbyMcStabface\" -Force
# 9L (phase Z): a player's override (one real key + one unknown) and a broken file the mod must skip with a warning
$tr = "$Game\BepInEx\config\StabbyMcStabface\Translations"
New-Item -ItemType Directory -Force "$tr\Swedish", "$tr\French" | Out-Null
[IO.File]::WriteAllText("$tr\Swedish\test.json", "{`n  `"stabby_grip_two`": `"Tv$([char]0xE5)handsgrepp`",`n  `"stabby_no_such_key`": `"x`"`n}`n", (New-Object Text.UTF8Encoding $false))
[IO.File]::WriteAllText("$tr\French\broken.json", "{ `"stabby_grip_two`": `"cass$([char]0xE9)`"", (New-Object Text.UTF8Encoding $false))
Copy-Item $DriverDll "$Game\BepInEx\plugins\StabbyAutoTest\" -Force
Get-ChildItem "$Game\BepInEx\plugins" -Recurse -Filter *.dll | ForEach-Object { "$((Get-FileHash $_.FullName -Algorithm MD5).Hash)  $($_.Name)" } |
    Set-Content "$Results\dlls.md5" -Encoding utf8

# ---- the game's registry settings: kept, and put back whatever happens
$hadPrefs = $false
reg query $PrefsKey 2>$null | Out-Null
if ($LASTEXITCODE -eq 0) { reg export $PrefsKey "$Results\prefs-before.reg" /y | Out-Null; $hadPrefs = $true }

$out = "$Results\sp"
New-Item -ItemType Directory -Force $out | Out-Null
$env:STABBY_AUTOTEST_OUT = $out
$env:STABBY_AUTOTEST_MODE = "sp"
$env:STABBY_AUTOTEST_TIMEOUT = "$Timeout"
$env:STABBY_AUTOTEST_SAVEDIR = $Saves
$env:STABBY_AUTOTEST_TRANSLATIONS = "$Mod\Translations"
$env:SteamAppId = "892970"
if ($Only) { $env:STABBY_AUTOTEST_ONLY = $Only } else { Remove-Item Env:STABBY_AUTOTEST_ONLY -ErrorAction SilentlyContinue }

$code = 4
try {
    $gameArgs = @("--doorstop-enabled", "true", "--doorstop-target-assembly", "`"$Game\BepInEx\core\BepInEx.Preloader.dll`"",
        "-screen-fullscreen", "0", "-screen-width", "1280", "-screen-height", "720", "-logFile", "`"$out\Player.log`"")
    $proc = Start-Process "$Game\valheim.exe" -ArgumentList $gameArgs -WorkingDirectory $Game -PassThru
    Write-Output "started valheim (pid $($proc.Id)); timeout $Timeout s"
    if (-not $proc.WaitForExit(($Timeout + 300) * 1000)) {
        Write-Output "the game did not quit in time: killing it"
        $proc.Kill()
        "runner: killed after $($Timeout + 300) s" | Add-Content "$out\driver.log"
    }
}
finally {
    Start-Sleep -Seconds 3
    # reg prints its success message on stderr, which PowerShell 5.1 turns into an error under "Stop": run it through cmd
    $ErrorActionPreference = "Continue"
    if ($hadPrefs) {
        cmd /c "reg delete `"$PrefsKey`" /f >nul 2>&1"
        cmd /c "reg import `"$Results\prefs-before.reg`" >nul 2>&1"
        $importCode = $LASTEXITCODE
    }
    cmd /c "reg export `"$PrefsKey`" `"$Results\prefs-after.reg`" /y >nul 2>&1"
    if ($hadPrefs) {
        $same = -not (Compare-Object (Get-Content "$Results\prefs-before.reg") (Get-Content "$Results\prefs-after.reg" -ErrorAction SilentlyContinue))
        Write-Output ("registry settings put back: " + $(if ($importCode -eq 0 -and $same) { "PASS (identical to before)" } else { "FAIL (import $importCode; compare prefs-before.reg and prefs-after.reg)" }))
    }
    Copy-Item "$Game\BepInEx\LogOutput.log" $out -ErrorAction SilentlyContinue
}

# ---- verdict
$tsv = "$out\results.tsv"
if (-not (Test-Path $tsv)) { Write-Output "NOT ASSESSED: no results.tsv (see $out)"; exit 4 }
$rows = Import-Csv $tsv -Delimiter "`t"
$pass = @($rows | Where-Object verdict -eq "PASS").Count
$fail = @($rows | Where-Object verdict -eq "FAIL").Count
$na = @($rows | Where-Object verdict -eq "NOT ASSESSED").Count
$verdict = if ($fail -gt 0) { "FAIL"; $code = 1 } elseif ($na -gt 0) { "NOT ASSESSED"; $code = 4 } else { "PASS"; $code = 0 }
Write-Output "sp: $verdict - $pass pass, $fail fail, $na not assessed of $($pass + $fail + $na) checks"
Write-Output "done.txt: $(Get-Content "$out\done.txt" -ErrorAction SilentlyContinue)"
Write-Output "screenshots: $(@(Get-ChildItem "$out\img" -Filter *.png -ErrorAction SilentlyContinue).Count) in $out\img"
Write-Output "results: $out"
exit $code
