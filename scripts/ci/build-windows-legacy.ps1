#requires -Version 7.2
[CmdletBinding()]
param(
    [string]$WindEngine,
    [Parameter(Mandatory)][string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot/../..").Path
if (!$WindEngine) { $WindEngine = & "$PSScriptRoot/bootstrap-windengine.ps1" }
$work = "$root/artifacts/windows-legacy/anycpu"
$package = "$work/package"
$dist = (New-Item -ItemType Directory -Force -Path $OutputDirectory).FullName
New-Item -ItemType Directory -Force -Path $work | Out-Null

# ILBackport also needs the 2.0 and 3.5 assemblies in its nested builds.
# Use the reference pack so the runner doesn't need to enable NetFx3.
$id = 'microsoft.netframework.referenceassemblies.net35'
Invoke-WebRequest "https://api.nuget.org/v3-flatcontainer/$id/1.0.3/$id.1.0.3.nupkg" `
    -OutFile "$work/net35.nupkg" -MaximumRetryCount 3
if ((Get-FileHash "$work/net35.nupkg").Hash -ne 'b16156111a88670d91a757fbd465fcb4856e034b1a4d523ae2c41a470f3578f9') {
    throw 'Unexpected .NET Framework 3.5 reference pack digest.'
}
[IO.Compression.ZipFile]::ExtractToDirectory("$work/net35.nupkg", "$work/net35", $true)
$env:ILBackportClrDir = "$work/net35/build/.NETFramework/v3.5"
$env:ILBackportRefDir = $env:ILBackportClrDir
# The engine's legacy conversion targets append package IDs directly to this path.
if ($env:NUGET_PACKAGES) { $env:NuGetPackageRoot = [IO.Path]::GetFullPath($env:NUGET_PACKAGES) + '\' }

dotnet publish "$root/platforms/Flipside.Windows.Legacy" -c Release `
    "-p:WindEngineRoot=$WindEngine" --artifacts-path $work -o $package
if ($LASTEXITCODE) { throw 'Windows Legacy publish failed.' }
foreach ($file in 'Flipside.exe', 'Flipside.exe.config', 'Flipside.Game.dll', 'Flipside.Network.dll',
                  'Flipside.Client.dll', 'WindEngine.Platforms.Windows.Legacy.dll', 'Game.content') {
    if (!(Get-Item -LiteralPath "$package/$file").Length) { throw "Empty legacy package file $file." }
}
if (Test-Path "$package/wind-assets") { throw 'Unexpected loose assets in legacy package.' }

# AnyCPU uses an IL-only PE32 image without a required or preferred bitness.
foreach ($file in Get-ChildItem "$package/*.exe", "$package/*.dll" -File) {
    $pe = [Reflection.PortableExecutable.PEReader]::new($file.OpenRead())
    try {
        $headers = $pe.PEHeaders
        $flags = $headers.CorHeader.Flags
        if (!$pe.HasMetadata -or $headers.CoffHeader.Machine -ne 'I386' -or
            !$flags.HasFlag([Reflection.PortableExecutable.CorFlags]::ILOnly) -or
            $flags.HasFlag([Reflection.PortableExecutable.CorFlags]::Requires32Bit) -or
            $flags.HasFlag([Reflection.PortableExecutable.CorFlags]::Prefers32Bit)) {
            throw "Expected an AnyCPU assembly: $($file.Name)"
        }
    } finally { $pe.Dispose() }
}
Compress-Archive -Path "$package/*" -DestinationPath "$dist/Flipside-win-legacy.zip" -Force
