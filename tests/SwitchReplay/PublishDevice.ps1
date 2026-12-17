#requires -Version 7
param(
    [string]$WindEngineVersion = '0.1.0-dev.99',
    [string]$Output = "$PSScriptRoot/../../artifacts/libnx/device"
)
$ErrorActionPreference = 'Stop'
$project = "$PSScriptRoot/../../platforms/Flipside.Switch.Homebrew/Flipside.Switch.Homebrew.csproj"
$Output = [IO.Path]::GetFullPath($Output)
# Build sequentially. Both backends use the same NativeAOT intermediate folder.
foreach ($backend in 'OpenGL','Deko3d') {
    $name = if ($backend -eq 'OpenGL') { 'Flipside-GL-FX' } else { 'Flipside-DK-FX' }
    $publish = "$Output/build/$backend"
    New-Item -ItemType Directory -Force "$Output/$name" | Out-Null
    $options = @(
        '-c', 'Release', '-o', $publish,
        "-p:WindEngineVersion=$WindEngineVersion", "-p:FlipsideSwitchBackend=$backend",
        '-p:FlipsideSwitchReplay=true', '-p:FlipsideSwitchDeviceTest=true',
        '-p:FlipsideSwitchGpuEffects=true', "-p:LibnxTitle=Flipside-$backend-FX"
    )
    dotnet publish $project @options
    if ($LASTEXITCODE) { throw "Publish failed for $backend" }
    Copy-Item -LiteralPath "$publish/Flipside.Switch.Homebrew.nro" -Destination "$Output/$name/$name.nro" -Force
    Get-FileHash -LiteralPath "$Output/$name/$name.nro"
}
