<#
.SYNOPSIS
  Run the Blue Crystal combat simulator headless (Unity batch mode) and print the summary.json path.

.EXAMPLE
  .\sim.ps1 10 42     # 10 encounters, seed 42
  .\sim.ps1           # 10 encounters, random seed (the seed used is recorded in summary.json)
  .\sim.ps1 20 42 1   # 20 fresh fights: the party is rebuilt before every encounter (-resetBetweenEncounters)
  .\sim.ps1 10 42 reset -biome Forest          # a generated 24x16 Forest map per encounter (map seed = seed x 1000 + n)
  .\sim.ps1 10 42 reset -biome Forest+Marsh:20 # Forest with Marsh blended in on one side (20 %; omit :N for 0-30 % by the seed)
  .\sim.ps1 10 42 0 -map Example_Crossing      # one map file every encounter (Core/Maps/<name>.xml, or a path)

  Third argument: 1 / true / on / reset = reset between encounters; 0 / omitted = carry-over run (PD, Rallies,
  cooldowns, injuries carry; the run ends when the party is dead). summary.json "mode" records which ran.
  No -biome / -map: the old open 16x10 field. summary.json records the biome, and each encounter's map seed.

  The Unity Editor must NOT have this project open. See docs/HEADLESS.md.
#>
param(
    [int]$EncounterCount = 10,
    [int]$Seed = 0,
    [string]$ResetBetweenEncounters = '0',
    [string]$Biome = '',
    [string]$Map = '',
    [switch]$HumanBot   # test only: a scripted player drives the PCs through the player-control command path
)

$ErrorActionPreference = 'Stop'
$unity       = 'C:\Program Files\Unity\Hub\Editor\6000.0.73f1\Editor\Unity.exe'
$projectRoot = $PSScriptRoot
$logFile     = Join-Path $projectRoot 'sim.log'

if (-not (Test-Path $unity)) {
    Write-Error "Unity 6000.0.73f1 not found at $unity"
    exit 3
}

# The Editor holds Temp\UnityLockfile open while it has the project loaded.
# A leftover lockfile from a crash is not held, so try to open it exclusively.
$lock = Join-Path $projectRoot 'Temp\UnityLockfile'
if (Test-Path $lock) {
    try {
        $fs = [System.IO.File]::Open($lock, 'Open', 'ReadWrite', 'None')
        $fs.Close()
    } catch {
        Write-Host "The Unity Editor has this project open ($projectRoot)." -ForegroundColor Red
        Write-Host "Close the Editor, then run sim.ps1 again." -ForegroundColor Red
        exit 2
    }
}

$reset = @('1', 'true', 'on', 'reset', 'yes') -contains $ResetBetweenEncounters.ToLowerInvariant()
if (-not $reset -and @('0', 'false', 'off', 'no', '') -notcontains $ResetBetweenEncounters.ToLowerInvariant()) {
    Write-Error "Third argument (reset between encounters) must be 1/0, true/false, on/off; got '$ResetBetweenEncounters'"
    exit 3
}
$modeText = if ($reset) { 'reset between encounters' } else { 'carry-over' }
$mapText = if ($Map) { ", map $Map" } elseif ($Biome) { ", biome $Biome" } else { ', open field' }
Write-Host "Running $EncounterCount encounter(s), seed $Seed (0 = random), $modeText$mapText ... log: $logFile"
$started = Get-Date

$unityArgs = @(
    '-batchmode', '-nographics', '-quit',
    '-projectPath', "`"$projectRoot`"",
    '-executeMethod', 'BlueCrystal.Sim.Headless.Main',
    '-logFile', "`"$logFile`"",
    '-encounterCount', $EncounterCount,
    '-seed', $Seed
)
if ($reset) { $unityArgs += '-resetBetweenEncounters' }
if ($Biome) { $unityArgs += @('-biome', "`"$Biome`"") }
if ($Map)   { $unityArgs += @('-map', "`"$Map`"") }
if ($HumanBot) { $unityArgs += '-humanbot' }
# Unity.exe is a GUI-subsystem app: '&' would return immediately, so wait explicitly.
$proc = Start-Process -FilePath $unity -ArgumentList $unityArgs -Wait -PassThru -NoNewWindow
$elapsed = [int]((Get-Date) - $started).TotalSeconds

$summary = $null
if (Test-Path $logFile) {
    $line = Select-String -Path $logFile -Pattern '^SUMMARY_PATH=(.+)$' | Select-Object -Last 1
    if ($line) { $summary = $line.Matches[0].Groups[1].Value.Trim() }
}

if ($proc.ExitCode -ne 0 -or -not $summary -or -not (Test-Path $summary)) {
    Write-Host "Headless sim FAILED (exit code $($proc.ExitCode), ${elapsed}s). Last lines of ${logFile}:" -ForegroundColor Red
    if (Test-Path $logFile) { Get-Content $logFile -Tail 40 }
    if ($proc.ExitCode -ne 0) { exit $proc.ExitCode } else { exit 1 }
}

Write-Host "Done in ${elapsed}s."
Write-Output $summary
exit 0
