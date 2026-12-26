#requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory, Position = 0)]
    [ValidateSet('Windows', 'Linux', 'Android', 'iOS', 'iOS.Legacy', 'macOS', 'visionOS', 'OpenHarmony', 'Web', 'Switch', 'PS4')]
    [string]$Platform,
    [string]$RuntimeIdentifier,
    [string[]]$Property = @(),
    [switch]$DisableBuildServers,
    [string]$ArtifactsPath = $env:FLIPSIDE_ARTIFACTS_PATH,
    [string]$OpenHarmonyRuntime = $env:OpenHarmonyDotNetRuntimePath,
    [string]$OpenHarmonyCross = $env:OpenHarmonyPublishAotCrossPath,
    [string]$Hvigor = $env:HVIGOR_JS,
    [ValidateSet('debug', 'release')]
    [string]$HarmonyBuildMode = 'release'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$defaultRids = @{
    Windows = 'win-x64'
    Linux = 'linux-x64'
    Android = 'android-arm64'
    iOS = 'ios-arm64'
    'iOS.Legacy' = 'ioslegacy-universal'
    macOS = 'osx-arm64'
    visionOS = 'visionossimulator-arm64'
    OpenHarmony = 'linux-musl-arm64'
}
if (!$RuntimeIdentifier) { $RuntimeIdentifier = $defaultRids[$Platform] }
if ($RuntimeIdentifier -and $RuntimeIdentifier -notmatch '^[a-zA-Z0-9]+([.-][a-zA-Z0-9]+)*$') {
    throw "Invalid runtime identifier: $RuntimeIdentifier"
}

$projectName = if ($Platform -in 'Switch', 'PS4') { "Flipside.$Platform.Homebrew" } else { "Flipside.$Platform" }
$projectDir = Join-Path $root "platforms/$projectName"
$project = Join-Path $projectDir "$projectName.csproj"
$outputRoot = [IO.Path]::GetFullPath((Join-Path $root 'artifacts/player'))
if ($ArtifactsPath) {
    $ArtifactsPath = [IO.Path]::GetFullPath($ArtifactsPath)
    $outputRoot = Join-Path $ArtifactsPath 'player'
}
$output = Join-Path $outputRoot $Platform
if ($RuntimeIdentifier) { $output = Join-Path $output $RuntimeIdentifier }

$options = @('-c', 'Release')
if ($DisableBuildServers) { $options += '--disable-build-servers' }
if ($ArtifactsPath) { $options += "-p:ArtifactsPath=$ArtifactsPath" }
if ($RuntimeIdentifier) { $options += @('-r', $RuntimeIdentifier) }
if ($Platform -in 'Windows', 'Linux') { $options += '-p:WindEnginePublishContentArchive=true' }
$options += @($Property | ForEach-Object { "-p:$_" })
if ($Platform -in 'Windows', 'Linux') { $options += '--self-contained' }
if ($Platform -eq 'iOS') { $options += '-p:BuildIpa=true' }

$publishDirectory = $output
if ($Platform -eq 'OpenHarmony') {
    if (!$OpenHarmonyRuntime -or !$OpenHarmonyCross) {
        throw 'Supply -OpenHarmonyRuntime and -OpenHarmonyCross to publish for OpenHarmony.'
    }
    if ($RuntimeIdentifier -notin 'linux-musl-arm64', 'linux-musl-x64') {
        throw "Unsupported OpenHarmony runtime identifier: $RuntimeIdentifier"
    }
    $OpenHarmonyRuntime = (Resolve-Path -LiteralPath $OpenHarmonyRuntime).Path
    $OpenHarmonyCross = (Resolve-Path -LiteralPath $OpenHarmonyCross).Path
    $publishDirectory = Join-Path $output 'publish'
    $options += @(
        '-p:WindOpenHarmonyPublish=true'
        "-p:OpenHarmonyDotNetRuntimePath=$OpenHarmonyRuntime"
        "-p:OpenHarmonyPublishAotCrossPath=$OpenHarmonyCross"
    )
}

if ($Platform -eq 'macOS') {
    $appProperties = @($options | Where-Object { $_ -like '-p:*' })
    $appTitle = dotnet msbuild $project @appProperties -nologo -p:Configuration=Release "-p:RuntimeIdentifier=$RuntimeIdentifier" -getProperty:ApplicationTitle
    if ($LASTEXITCODE -or !$appTitle -or $appTitle -match '[/\\]') { throw 'Could not resolve the macOS application name.' }
    $appBundle = Join-Path $output "$appTitle.app"
    $publishDirectory = Join-Path $output 'publish'
    $options += "-p:AppBundleDir=$appBundle"
}

if ($Platform -eq 'PS4' -and (!$IsWindows -or $RuntimeIdentifier)) {
    throw 'Publish PS4 on Windows x64 with the .NET 11 OpenOrbis workload and no explicit RID.'
}

if ($Platform -eq 'Switch' -and (!$IsWindows -or $RuntimeIdentifier)) {
    throw 'Publish Switch on Windows x64 with the .NET 11 libnx workload and no explicit RID.'
}

$originalPath = $env:PATH
$originalEmscriptenConfig = $env:EM_CONFIG
try {
    $command = 'publish'
    if ($Platform -eq 'visionOS' -and $RuntimeIdentifier -eq 'visionossimulator-arm64') {
        $command = 'build'
        $options += "-p:AppBundleDir=$(Join-Path $output 'Flipside.visionOS.app')"
    } elseif ($Platform -eq 'Web') {
        if ($RuntimeIdentifier) { throw 'The Web project selects browser-wasm automatically.' }
        $options += "-p:WindEngineWebSiteDirectory=$output"
        $webProperties = @($options | Where-Object { $_ -like '-p:*' }) + '-p:Configuration=Release'
        dotnet restore $project @webProperties
        if ($LASTEXITCODE) { throw 'Could not restore the Web project.' }

        $emscriptenBin = dotnet msbuild $project @webProperties -getProperty:EmscriptenUpstreamBinPath
        if ($LASTEXITCODE) { throw 'Could not resolve the WebAssembly workload tools.' }
        if ($emscriptenBin -and (Test-Path -LiteralPath $emscriptenBin -PathType Container)) {
            $emscriptenConfig = Join-Path $emscriptenBin '../emscripten/.emscripten'
            $env:EM_CONFIG = (Resolve-Path -LiteralPath $emscriptenConfig).Path
            $env:PATH = $emscriptenBin + [IO.Path]::PathSeparator + $env:PATH
        }
        $options += '--no-restore'
    } else {
        $options += @('-o', $publishDirectory)
    }

    dotnet $command $project @options
    if ($LASTEXITCODE) { throw "dotnet $command failed for $Platform." }
} finally {
    $env:PATH = $originalPath
    $env:EM_CONFIG = $originalEmscriptenConfig
}

if ($Platform -eq 'OpenHarmony') {
    $stage = Join-Path $output ("Harmony-" + [Guid]::NewGuid().ToString('N'))
    Copy-Item -LiteralPath (Join-Path $projectDir 'Harmony') -Destination $stage -Recurse
    $abi = if ($RuntimeIdentifier -eq 'linux-musl-arm64') { 'arm64-v8a' } else { 'x86_64' }
    $stageArgs = @('--project', $stage, '--publish', $publishDirectory, '--abi', $abi, '--without-core-speech')
    $libraries = Get-ChildItem -LiteralPath $publishDirectory -File -Filter '*.so.*'
    foreach ($library in $libraries) { $stageArgs += @('--library', $library.FullName) }
    if ($Hvigor) {
        $stageArgs += @('--hvigor', (Resolve-Path -LiteralPath $Hvigor).Path, '--mode', $HarmonyBuildMode)
    }

    node (Join-Path $publishDirectory 'wind/native/stage-hap.mjs') @stageArgs
    if ($LASTEXITCODE) { throw 'Could not stage the OpenHarmony application.' }
    Write-Output $stage
} elseif ($Platform -eq 'macOS') {
    Write-Output $appBundle
} else {
    Write-Output $output
}
