#requires -Version 7.2
[CmdletBinding()]
param([Parameter(Mandatory)][string]$OutputDirectory)

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$dist = [IO.Path]::GetFullPath($OutputDirectory)
$build = Join-Path ([IO.Path]::GetTempPath()) ('flipside-win-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $dist -Force
try {
    & (Join-Path $repo 'scripts/package-windows.ps1') -Component Client `
        -ClientProject (Join-Path $repo 'platforms/Flipside.Windows/Flipside.Windows.csproj') `
        -ArtifactsPath (Join-Path $build 'build') -OutputDirectory $build

    $app = Join-Path $build 'Windows-x64'
    $exe = Join-Path $app 'Flipside.exe'
    $stream = [IO.File]::OpenRead($exe)
    try {
        $pe = [Reflection.PortableExecutable.PEReader]::new($stream)
        try {
            if ($pe.HasMetadata -or $pe.PEHeaders.CoffHeader.Machine -ne 'Amd64' -or
                $pe.PEHeaders.PEHeader.CertificateTableDirectory.Size -ne 0) {
                throw 'Expected an unsigned native Windows x64 PE.'
            }
        } finally { $pe.Dispose() }
    } finally { $stream.Dispose() }
    if (Test-Path (Join-Path $app 'coreclr.dll')) { throw 'Unexpected CoreCLR runtime in NativeAOT output.' }
    Compress-Archive -Path (Join-Path $app '*') -DestinationPath (Join-Path $dist 'Flipside-win-x64.zip') -Force
} finally {
    if ((Test-Path -LiteralPath $build) -and (Split-Path $build -Leaf) -match '^flipside-win-[0-9a-f]{32}$' -and
        (Split-Path (Resolve-Path -LiteralPath $build).Path -Parent) -eq [IO.Path]::GetTempPath().TrimEnd('\', '/')) {
        Remove-Item -LiteralPath $build -Force -Recurse
    }
}
