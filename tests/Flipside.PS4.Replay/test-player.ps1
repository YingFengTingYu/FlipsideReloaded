#requires -Version 7.3
[CmdletBinding()]
param(
    [string]$Sdk = $env:OPENORBIS_SDK,
    [string]$Player = "$PSScriptRoot/../../artifacts/player/PS4",
    [switch]$FullHd,
    [switch]$Hid,
    [switch]$Ime,
    [switch]$Touchpad,
    [switch]$SaveData,
    [string]$Out = "$PSScriptRoot/../../artifacts/ps4-player-test/$(Get-Date -Format yyyyMMdd-HHmmssfff)",
    [string]$Runner
)
$ErrorActionPreference = 'Stop'
if ($Ime -and $Hid) { throw 'Use one keyboard mode per run.' }
if (!$Runner) {
    if (!$Sdk) { throw 'Pass -Runner for the system workload or -Sdk for a standalone installation.' }
    $Sdk = (Resolve-Path -LiteralPath $Sdk).Path
    . "$Sdk/activate.ps1"
    $Runner = "$Sdk/run-shadps4.ps1"
}
$Runner = (Resolve-Path -LiteralPath $Runner).Path
$Player = (Resolve-Path -LiteralPath $Player).Path
if ((Test-Path -LiteralPath $Player -PathType Leaf) -and [IO.Path]::GetExtension($Player) -eq '.pkg') {
    $image = $Player
} elseif (Test-Path -LiteralPath "$Player/Flipside.PS4.Homebrew.pkg") {
    $image = "$Player/Flipside.PS4.Homebrew.pkg"
} elseif ((Test-Path -LiteralPath "$Player/eboot.bin") -and (Test-Path -LiteralPath "$Player/wind-assets")) {
    $image = "$Player/eboot.bin"
} else {
    throw "Expected the normal OpenOrbis publication in $Player."
}
if (Test-Path -LiteralPath $Out) { throw "Choose a new output directory: $Out" }
$Out = (New-Item -ItemType Directory $Out).FullName
$arguments = @('--frames','180')
$resolution = '1280x720'
$extra = @{}
if ($FullHd) { $arguments += '--1080p'; $resolution = '1920x1080' }
if ($SaveData) { $arguments += '--savedata' }
if ($Touchpad) { $arguments += '--touchpad' }
if ($Hid) { $arguments += '--hid'; $extra.Keyboard = $extra.Mouse = $true }
if ($Ime) { $arguments += '--ime' }
$markers = @("[PS4] ready $resolution",'[PS4] host disposed','[PS4] frames=180')
& $runner $image -GameArguments $arguments -TimeoutSeconds 120 -Expect $markers -Output "$Out/player" @extra
if (Select-String -LiteralPath "$Out/player/guest.log" -SimpleMatch '[REPLAY]') {
    throw 'Pass a regular player build without FlipsideSwitchReplay.'
}
$rejections = [ordered]@{
    invalid = @('--frames','0')
    track = @('--host','ws://127.0.0.1:5088/race','ROOM','16')
    tls = @('--join','wss://127.0.0.1:5088/race','ROOM')
    keyboards = @('--hid','--ime')
}
foreach ($item in $rejections.GetEnumerator()) {
    & $runner $image -GameArguments $item.Value -TimeoutSeconds 60 -ExpectedExitCode 2 -Expect 'Usage: Flipside.PS4.Homebrew' -Output "$Out/$($item.Key)"
}
$join = @('--join','ws://127.0.0.1:5088/race','ROOM')
& $runner $image -GameArguments $join -TimeoutSeconds 60 -ExpectedExitCode 4 -Expect 'run-shadps4.ps1 -HostEntropy' -Output "$Out/no-entropy"
Write-Host "PS4 player verification passed. See $Out"
