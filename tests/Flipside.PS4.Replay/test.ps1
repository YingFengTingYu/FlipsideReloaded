#requires -Version 7.3
[CmdletBinding()]
param(
    [string]$Sdk = $env:OPENORBIS_SDK,
    [string]$WindEngineVersion,
    [string]$CompilerCache,
    [string]$PackedAssets,
    [string]$Out = "$PSScriptRoot/../../artifacts/ps4-test/$(Get-Date -Format yyyyMMdd-HHmmssfff)",
    [ValidateSet('Both','Simulation','Game','Online','OnlineHost','DesktopOnline','Formats')][string]$Test = 'Both',
    [ValidateRange(1,12)][int]$Rounds = 1,
    [switch]$DisableEffects,
    [switch]$FullHd,
    [ValidateRange(60,3600)][int]$TimeoutSeconds = 1200,
    [string]$Runner
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$desktopDotnet = (Get-Command dotnet -CommandType Application | Select-Object -First 1).Source
if ($Test -ne 'DesktopOnline' -and !$Runner -and $Sdk) {
    $Sdk = (Resolve-Path -LiteralPath $Sdk).Path
    . "$Sdk/activate.ps1"
    $Runner = "$Sdk/run-shadps4.ps1"
}
if ($Test -notin 'DesktopOnline','Formats') {
    if (!$Runner) { throw 'Pass -Runner for the system workload or -Sdk for a standalone installation.' }
    $Runner = (Resolve-Path -LiteralPath $Runner).Path
}
$root = (Resolve-Path "$PSScriptRoot/../..").Path
if (Test-Path -LiteralPath $Out) { throw "Choose a new output directory: $Out" }
$Out = (New-Item -ItemType Directory $Out).FullName
$common = @('-c','Release','-m:2','-p:NuGetAudit=false')
if ($WindEngineVersion) { $common += "-p:WindEngineVersion=$WindEngineVersion" }
if ($CompilerCache) { $common += "-p:WindGnmCompilerCache=$([IO.Path]::GetFullPath($CompilerCache, $PWD.ProviderPath))" }
if ($PackedAssets) { $common += "-p:FlipsidePS4PackedAssets=$((Resolve-Path -LiteralPath $PackedAssets).Path)" }

if ($Test -eq 'Formats') {
    if ($PackedAssets) { throw 'Format checks require a fresh profile selection.' }
    $source = "$root/assets/flipside.pack.json"
    $sourceHash = (Get-FileHash -LiteralPath $source).Hash
    $project = "$root/platforms/Flipside.PS4.Homebrew/Flipside.PS4.Homebrew.csproj"
    $properties = @($common | Where-Object { $_ -like '-p:*' })
    $properties += @('-p:Configuration=Release',"-p:ArtifactsPath=$Out/build")
    dotnet restore $project @properties
    # Verify the actual properties passed to Client, without encoding any BC7 pages.
    $profiles = Get-Content "$root/assets/wind.profiles.json" -Raw | ConvertFrom-Json -AsHashtable
    foreach ($format in 'rgba8888','bc3','bc7') {
        $items = dotnet msbuild $project -nologo -v:q -t:PrepareFlipsidePS4Textures -getItem:ProjectReference @properties "-p:FlipsidePS4TextureFormat=$format" |
            Out-String | ConvertFrom-Json
        $client = $items.Items.ProjectReference | Where-Object Filename -eq 'Flipside.Client'
        $profile = "ps4-$format"
        if (($client.AdditionalProperties -split ';') -cnotcontains "WindEngineResourceProfile=$profile" -or
            $profiles.profiles[$profile].textureFormat -cne $format -or
            (Get-FileHash -LiteralPath $source).Hash -cne $sourceHash) { throw "Unexpected PS4 profile or changed manifest: $format" }
        "PASS selected $profile, shared source unchanged" | Tee-Object -FilePath "$Out/formats.log" -Append
    }
    $PSNativeCommandUseErrorActionPreference = $false
    foreach ($case in 'unsupported','conflict') {
        [string[]]$bad = if ($case -eq 'unsupported') { '-p:FlipsidePS4TextureFormat=unknown' }
            else { @('-p:FlipsidePS4TextureFormat=bc7',"-p:FlipsidePS4PackedAssets=$Out") }
        $expected = if ($case -eq 'unsupported') { 'Choose rgba8888, bc3 or bc7' } else { 'already has encoded textures' }
        dotnet msbuild $project -m:2 -nologo -t:PrepareFlipsidePS4Textures @properties @bad *> "$Out/$case.log"
        if (!$LASTEXITCODE -or !(Select-String -LiteralPath "$Out/$case.log" -SimpleMatch $expected)) {
            throw "Missing rejection for $case."
        }
        "PASS rejected $case" | Tee-Object -FilePath "$Out/formats.log" -Append
    }
    return
}

function Publish-Replay([string]$Project, [string]$Dir, [string[]]$Options) {
    [void][IO.Directory]::CreateDirectory($Dir)
    dotnet publish $Project @common @Options "-p:ArtifactsPath=$Dir/build" -o "$Dir/app" |
        Tee-Object -FilePath "$Dir/publish.log"
    $objects = "$Dir/build/obj/$([IO.Path]::GetFileNameWithoutExtension($Project))/release/openorbis"
    if (!(Select-String -Path "$objects/audit.log" -SimpleMatch 'PASS OpenOrbis ELF, SELF and static Jaguar ISA checks')) {
        throw "Missing audit in $objects"
    }
    $outputs = @(Get-ChildItem -LiteralPath "$Dir/app" -File -Recurse)
    if ($outputs.Count -ne 1 -or $outputs[0].Extension -cne '.pkg') {
        throw "Unexpected OpenOrbis publication: $Dir"
    }
    $pkg = Get-Content -LiteralPath "$objects/package.json" -Raw | ConvertFrom-Json
    if ($pkg.pkgSha256 -ne (Get-FileHash -LiteralPath $outputs[0].FullName).Hash -or
        $pkg.files -cnotcontains 'wind-assets/Flipside.catalog') { throw "Incomplete Flipside package: $Dir" }
    Copy-Item -LiteralPath "$objects/audit.log","$objects/bindings.json","$objects/package.json" $Dir
}

function Confirm-ReplayPackage([string]$Dir) {
    $pkg = Get-Content -LiteralPath "$Dir/package.json" -Raw | ConvertFrom-Json
    $result = Get-Content -LiteralPath "$Dir/run/result.json" -Raw | ConvertFrom-Json
    $app = "$Dir/run/package/uroot"
    if ($pkg.pkgSha256 -cne $result.packageSha256 -or $pkg.ebootSha256 -cne $result.imageSha256 -or
        (Get-FileHash -LiteralPath "$app/sce_sys/icon0.png").Hash -ne $pkg.iconSha256) {
        throw 'The executed application differs from the published PKG.'
    }
    foreach ($path in $pkg.files) {
        if (!(Test-Path -LiteralPath "$app/$path" -PathType Leaf)) { throw "Missing packaged file: $path" }
    }
    foreach ($bundle in Get-ChildItem -LiteralPath "$app/wind-assets" -Filter '*.bundle') {
        if ((Get-FileHash -LiteralPath $bundle.FullName).Hash -ne $bundle.BaseName) { throw "Corrupt bundle: $bundle" }
    }
    if ($PackedAssets -and (Get-FileHash -LiteralPath "$PackedAssets/assets/Flipside.catalog").Hash -ne
        (Get-FileHash -LiteralPath "$app/wind-assets/Flipside.catalog").Hash) { throw 'The cached catalog changed.' }
}

if ($Test -in 'Both','Simulation') {
    $sim = "$Out/simulation"
    Publish-Replay "$PSScriptRoot/Flipside.PS4.Replay.csproj" $sim @()
    & $runner "$sim/app/Flipside.Checks.pkg" -Output "$sim/run" -TimeoutSeconds 180 -Expect @(
        'REPLAY.CS Flipside catalog and tracks loaded', 'All 2660 ticks match',
        'Final state 239D3D68', 'REPLAY.CS PASS exit=0')
    Confirm-ReplayPackage $sim
}
if ($Test -in 'Both','Game') {
    $game = "$Out/game"
    $options = @('-p:FlipsideSwitchReplay=true','-p:FlipsidePS4Readback=true')
    if ($DisableEffects) { $options += '-p:FlipsideGnmEffects=false' }
    Publish-Replay "$root/platforms/Flipside.PS4.Homebrew/Flipside.PS4.Homebrew.csproj" $game $options
    $map = Get-Content "$game/bindings.json" -Raw | ConvertFrom-Json -AsHashtable
    foreach ($module in 'ScePad','SceUserService','SceAudioOut','SceSystemService','SceVideoOut') {
        if (!$map[$module].Count) { throw "The game did not use the SDK's $module imports." }
    }
    $gpu = !$DisableEffects
    $width, $height = if ($FullHd) { 1920, 1080 } else { 1280, 720 }
    $pixelCount = $width * $height
    $extra = @{}
    if ($FullHd) { $extra.GameArguments = @('--1080p') }
    & $runner "$game/app/Flipside.PS4.Homebrew.pkg" -Readback -Output "$game/run" -TimeoutSeconds $TimeoutSeconds @extra -Expect @(
        "[PS4] ready $($width)x$height", "[REPLAY] driver=GnmGraphicsDriver requestedEffects=$gpu",
        "[PS4] captured title pixels=$pixelCount", "[REPLAY] tick=250 gpu=$gpu", "[PS4] captured race pixels=$pixelCount",
        '[REPLAY] finish=2660 winner=0 score=1331 checksum=239D3D68', "[REPLAY] effects gpu=$gpu",
        '[REPLAY] PASS returned to title', '[PS4] host disposed')
    Confirm-ReplayPackage $game
    $log = Get-Content "$game/run/guest.log" -Raw
    if (!$DisableEffects -and $log -cnotmatch '\[REPLAY\] effects gpu=True panes=[1-9]\d* glow=[1-9]\d* lighten=[1-9]\d* fallback=0\b') {
        throw 'Missing GNM effect coverage or unexpected fallback.'
    }
    if ($log -notmatch '\[PS4\] audio submitted=([1-9]\d*) mixed=([1-9]\d*)' -or [long]$Matches[2] -gt [long]$Matches[1]) {
        throw 'Expected non-silent mixed audio in the muted playback stream.'
    }
    $frames = [ordered]@{}
    $titleId = (Get-Content -LiteralPath "$game/package.json" -Raw | ConvertFrom-Json).titleId
    if ($titleId -cne 'FLIP00001') { throw "Unexpected Flipside title ID: $titleId" }
    # With param.sfo present shadPS4 gives each title its own /temp mount.
    foreach ($name in 'title','race') {
        $file = "$game/run/user/temp/$titleId/flipside-$name.rgba"
        $bytes = [IO.File]::ReadAllBytes($file)
        if ($bytes.Length -ne $pixelCount * 4) { throw "Incomplete $name frame" }
        $colors = [Collections.Generic.HashSet[uint]]::new()
        for ($i = 0; $i -lt $bytes.Length; $i += 388) { [void]$colors.Add([BitConverter]::ToUInt32($bytes, $i)) }
        if ($colors.Count -lt 32) { throw "Too few distinct colors in $name frame." }
        $frames[$name] = [ordered]@{ width=$width; height=$height; format='RGBA8'; sampledColors=$colors.Count; sha256=(Get-FileHash $file).Hash }
    }
    if ($frames.title.sha256 -eq $frames.race.sha256) { throw 'The two checkpoints are identical.' }
    $frames | ConvertTo-Json | Set-Content "$game/frames.json" -Encoding utf8NoBOM
}
if ($Test -in 'Online','OnlineHost','DesktopOnline') {
    $online = @{
        Dotnet=$desktopDotnet
        Out=$Out
        Rounds=$Rounds
        Assets=$PackedAssets
        TimeoutSeconds=$TimeoutSeconds
        FullHd=$FullHd
        WindEngineVersion=$WindEngineVersion
    }
    if ($Test -ne 'DesktopOnline') {
        $options = @()
        if ($Test -eq 'Online') { $options += '-p:FlipsidePS4OnlineTest=true' }
        else { $online.Rounds = 0 }
        if ($DisableEffects) { $options += '-p:FlipsideGnmEffects=false' }
        Publish-Replay "$root/platforms/Flipside.PS4.Homebrew/Flipside.PS4.Homebrew.csproj" $Out $options
        $online.Runner = $runner
        if (!$PackedAssets) { $online.Assets = "$Out/build/obj/Flipside.Game/release/wind/platform-ps4" }
    }
    & "$PSScriptRoot/Online/verify.ps1" @online
    if ($Test -ne 'DesktopOnline') { Confirm-ReplayPackage $Out }
}
Write-Host "$Test verification passed. See $Out"
