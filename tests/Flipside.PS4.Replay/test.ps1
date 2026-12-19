#requires -Version 7.3
[CmdletBinding()]
param(
    [string]$Sdk = $env:OPENORBIS_SDK,
    [string]$WindEngineVersion,
    [string]$CompilerCache,
    [string]$Out = "$PSScriptRoot/../../artifacts/ps4-test/$(Get-Date -Format yyyyMMdd-HHmmssfff)",
    [ValidateSet('Both','Simulation','Game')][string]$Test = 'Both',
    [switch]$DisableEffects,
    [ValidateRange(60,3600)][int]$TimeoutSeconds = 1200
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
if (!$Sdk) { throw 'Pass -Sdk or activate the installed OpenOrbis workload.' }
$Sdk = (Resolve-Path -LiteralPath $Sdk).Path
. "$Sdk/activate.ps1"
$root = (Resolve-Path "$PSScriptRoot/../..").Path
if (Test-Path -LiteralPath $Out) { throw "Choose a new output directory: $Out" }
$Out = (New-Item -ItemType Directory $Out).FullName
$common = @('-c','Release','-m:2','-p:NuGetAudit=false')
if ($WindEngineVersion) { $common += "-p:WindEngineVersion=$WindEngineVersion" }
if ($CompilerCache) { $common += "-p:WindGnmCompilerCache=$([IO.Path]::GetFullPath($CompilerCache, $PWD.ProviderPath))" }
$runner = "$Sdk/run-shadps4.ps1"

function Publish-Replay([string]$Project, [string]$Dir, [string[]]$Options) {
    [void][IO.Directory]::CreateDirectory($Dir)
    dotnet publish $Project @common @Options "-p:ArtifactsPath=$Dir/build" -o "$Dir/app" |
        Tee-Object -FilePath "$Dir/publish.log"
    $objects = "$Dir/build/obj/$([IO.Path]::GetFileNameWithoutExtension($Project))/release/openorbis"
    if (!(Select-String -Path "$objects/audit.log" -SimpleMatch 'PASS OpenOrbis ELF, SELF and static Jaguar ISA checks')) {
        throw "Missing audit in $objects"
    }
    $image = "$Dir/app/eboot.bin"
    if (!(Test-Path $image) -or !(Test-Path "$Dir/app/wind-assets") -or (Get-ChildItem "$Dir/app/*.dll")) {
        throw "Unexpected OpenOrbis publication: $Dir"
    }
    Copy-Item -LiteralPath "$objects/audit.log","$objects/bindings.json" $Dir
}

if ($Test -ne 'Game') {
    $sim = "$Out/simulation"
    Publish-Replay "$PSScriptRoot/Flipside.PS4.Replay.csproj" $sim @()
    & $runner "$sim/app/eboot.bin" -Output "$sim/run" -TimeoutSeconds 180 -Expect @(
        'REPLAY.CS Flipside catalog and tracks loaded', 'All 2660 ticks match',
        'Final state 239D3D68', 'REPLAY.CS PASS exit=0')
}
if ($Test -ne 'Simulation') {
    $game = "$Out/game"
    $options = @('-p:FlipsideSwitchReplay=true','-p:FlipsidePS4Readback=true')
    if ($DisableEffects) { $options += '-p:FlipsideGnmEffects=false' }
    Publish-Replay "$root/platforms/Flipside.PS4/Flipside.PS4.csproj" $game $options
    $map = Get-Content "$game/bindings.json" -Raw | ConvertFrom-Json -AsHashtable
    foreach ($module in 'ScePad','SceUserService','SceAudioOut','SceSystemService','SceVideoOut') {
        if (!$map[$module].Count) { throw "The game did not use the SDK's $module imports." }
    }
    $gpu = !$DisableEffects
    & $runner "$game/app/eboot.bin" -Readback -Output "$game/run" -TimeoutSeconds $TimeoutSeconds -Expect @(
        '[PS4] ready 1280x720', "[REPLAY] driver=GnmGraphicsDriver requestedEffects=$gpu",
        '[PS4] captured title pixels=921600', "[REPLAY] tick=250 gpu=$gpu", '[PS4] captured race pixels=921600',
        '[REPLAY] finish=2660 winner=0 score=1331 checksum=239D3D68', "[REPLAY] effects gpu=$gpu",
        '[REPLAY] PASS returned to title', '[PS4] host disposed')
    $log = Get-Content "$game/run/guest.log" -Raw
    if (!$DisableEffects -and $log -cnotmatch '\[REPLAY\] effects gpu=True panes=[1-9]\d* glow=[1-9]\d* lighten=[1-9]\d* fallback=0\b') {
        throw 'Missing GNM effect coverage or unexpected fallback.'
    }
    if ($log -notmatch '\[PS4\] audio submitted=([1-9]\d*) mixed=([1-9]\d*)' -or [long]$Matches[2] -gt [long]$Matches[1]) {
        throw 'Expected non-silent mixed audio in the muted playback stream.'
    }
    $frames = [ordered]@{}
    foreach ($name in 'title','race') {
        $file = "$game/run/user/temp/flipside-$name.rgba"
        $bytes = [IO.File]::ReadAllBytes($file)
        if ($bytes.Length -ne 1280 * 720 * 4) { throw "Incomplete $name frame" }
        $colors = [Collections.Generic.HashSet[uint]]::new()
        for ($i = 0; $i -lt $bytes.Length; $i += 388) { [void]$colors.Add([BitConverter]::ToUInt32($bytes, $i)) }
        if ($colors.Count -lt 32) { throw "Too few distinct colors in $name frame." }
        $frames[$name] = [ordered]@{ width=1280; height=720; format='RGBA8'; sampledColors=$colors.Count; sha256=(Get-FileHash $file).Hash }
    }
    if ($frames.title.sha256 -eq $frames.race.sha256) { throw 'The two checkpoints are identical.' }
    $frames | ConvertTo-Json | Set-Content "$game/frames.json" -Encoding utf8NoBOM
}
Write-Host "PS4 verification passed. See $Out"
