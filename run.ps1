param([switch]$Legacy)

$ErrorActionPreference = 'Stop'
if ($Legacy) { & "$PSScriptRoot/scripts/ci/bootstrap-windengine.ps1" | Out-Null }
$platform = if ($Legacy) { 'Flipside.Windows.Legacy' } else { 'Flipside.Windows' }
$project = Join-Path $PSScriptRoot "platforms/$platform/$platform.csproj"
$options = @('--project', $project, '-c', 'Release')
if ($env:FLIPSIDE_ARTIFACTS_PATH) {
    $options += @('--artifacts-path', $env:FLIPSIDE_ARTIFACTS_PATH)
}
dotnet run @options -- @args
exit $LASTEXITCODE
