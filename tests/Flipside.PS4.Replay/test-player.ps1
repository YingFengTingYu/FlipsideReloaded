#requires -Version 7.3
[CmdletBinding()]
param(
    [string]$Sdk = $env:OPENORBIS_SDK,
    [string]$Player = "$PSScriptRoot/../../artifacts/player/PS4",
    [string]$Out = "$PSScriptRoot/../../artifacts/ps4-player-test/$(Get-Date -Format yyyyMMdd-HHmmssfff)"
)
$ErrorActionPreference = 'Stop'
if (!$Sdk) { throw 'Activate the OpenOrbis SDK or pass -Sdk.' }
$Sdk = (Resolve-Path -LiteralPath $Sdk).Path
. "$Sdk/activate.ps1"
$Player = (Resolve-Path -LiteralPath $Player).Path
if ((Test-Path -LiteralPath $Player -PathType Leaf) -and [IO.Path]::GetExtension($Player) -eq '.pkg') {
    $image = $Player
} elseif (Test-Path -LiteralPath "$Player/Flipside.PS4.pkg") {
    $image = "$Player/Flipside.PS4.pkg"
} elseif ((Test-Path -LiteralPath "$Player/eboot.bin") -and (Test-Path -LiteralPath "$Player/wind-assets")) {
    $image = "$Player/eboot.bin"
} else {
    throw "Expected the normal OpenOrbis publication in $Player."
}
if (Test-Path -LiteralPath $Out) { throw "Choose a new output directory: $Out" }
$Out = (New-Item -ItemType Directory $Out).FullName
$runner = "$Sdk/run-shadps4.ps1"
& $runner $image -GameArguments @('--frames','180') -TimeoutSeconds 120 `
    -Expect @('[PS4] ready 1280x720','[PS4] host disposed','[PS4] frames=180') -Output "$Out/player"
if (Select-String -LiteralPath "$Out/player/guest.log" -SimpleMatch '[REPLAY]') {
    throw 'Pass a regular player build without FlipsideSwitchReplay.'
}
& $runner $image -GameArguments @('--frames','0') -TimeoutSeconds 60 `
    -ExpectedExitCode 2 -Expect 'Usage: Flipside.PS4' -Output "$Out/invalid"
Write-Host "PS4 player verification passed. See $Out"
