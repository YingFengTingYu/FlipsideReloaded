$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'platforms/Flipside.Windows/Flipside.Windows.csproj'
$options = @('--project', $project, '-c', 'Release')
if ($env:FLIPSIDE_ARTIFACTS_PATH) {
    $options += @('--artifacts-path', $env:FLIPSIDE_ARTIFACTS_PATH)
}
dotnet run @options -- @args
exit $LASTEXITCODE
