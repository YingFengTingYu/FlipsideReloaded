#requires -Version 7.2
# Only the legacy hosts and the PS4 test harness need files outside NuGet.
param([string]$Destination = "$PSScriptRoot/../../artifacts/windengine-source")
$ErrorActionPreference = 'Stop'
$Destination = [IO.Path]::GetFullPath($Destination)
if (!(Test-Path -LiteralPath $Destination)) {
    git -c core.autocrlf=false clone --quiet --depth 1 https://github.com/YingFengTingYu/WindEngine.git $Destination
    if ($LASTEXITCODE) { throw 'Could not download the WindEngine host sources.' }
}
if (!(Test-Path -LiteralPath "$Destination/src/platforms/WindEngine.Platforms.WP7/Phone.props")) {
    throw "Expected a WindEngine checkout at $Destination."
}
return $Destination
