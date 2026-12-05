#requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$EngineSource,
    [Parameter(Mandatory)][string]$Feed
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$EngineSource = (Resolve-Path -LiteralPath $EngineSource).Path
$tools = Join-Path $EngineSource 'tools/WindEngine.Publish'
$llvm = (Get-Content -LiteralPath (Join-Path $tools 'toolchains.json') -Raw | ConvertFrom-Json).llvmMingw
$work = Join-Path ([IO.Path]::GetTempPath()) ('flipside-sdk-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
$pack = Join-Path $EngineSource 'build/pack-windows-aot.ps1'

$filename = ([uri]$llvm.url).Segments[-1]
$archive = Join-Path $work $filename
curl.exe --fail --silent --show-error --location --retry 3 --output $archive $llvm.url
if ((Get-FileHash -LiteralPath $archive).Hash -ne $llvm.sha256) {
    throw "SHA-256 mismatch for $filename."
}
tar.exe -xf $archive -C $work
$llvmDirectory = [IO.Path]::GetFileNameWithoutExtension($filename)
python (Join-Path $tools 'prepare-syslib.py') linux-x64 $work
& $pack -Target linux-x64 -SysLib (Join-Path $work 'syslib/linux-x64') `
    -LlvmMingw (Join-Path $work $llvmDirectory) -OutputDirectory $Feed
