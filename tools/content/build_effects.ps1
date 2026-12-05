param(
    [string]$WindPack = 'windpack',
    [string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
$effectDirectory = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../assets/effects')).Path
if (-not $OutputDirectory) {
    $OutputDirectory = $effectDirectory
}
New-Item -Path $OutputDirectory -ItemType Directory -Force | Out-Null
$outputDirectoryPath = (Resolve-Path -LiteralPath $OutputDirectory).Path
$descriptor = Join-Path $effectDirectory 'RaceSpriteEffects.windfx.json'
$output = Join-Path $outputDirectoryPath 'RaceSpriteEffects.windfx'
$staged = Join-Path $outputDirectoryPath ("RaceSpriteEffects.{0}.tmp" -f [guid]::NewGuid().ToString('N'))

try {
    if ([IO.Path]::GetExtension($WindPack) -eq '.dll') {
        & dotnet $WindPack effect $descriptor $staged
    }
    else {
        & $WindPack effect $descriptor $staged
    }
    if ($LASTEXITCODE -ne 0) {
        throw "WindPack exited with $LASTEXITCODE."
    }
    Move-Item -LiteralPath $staged -Destination $output -Force
    Get-FileHash -LiteralPath $output -Algorithm SHA256
}
finally {
    if (Test-Path -LiteralPath $staged) {
        Remove-Item -LiteralPath $staged
    }
}
