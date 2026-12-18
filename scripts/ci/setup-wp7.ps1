#requires -Version 7.2
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Directory)

$ErrorActionPreference = 'Stop'
$sdk = 'https://archive.org/download/WindowsPhoneSDK71_iso/WPSDKv71_en1.iso'
$work = (New-Item -ItemType Directory -Force -Path $Directory).FullName
$refs = (New-Item -ItemType Directory -Force -Path "$work/refs").FullName
$sevenZip = "$env:ProgramFiles/7-Zip/7z.exe"

# Read only the two files needed from the English 7.1 SDK ISO. Check each
# against the original file digest before extracting it. No installer runs.
function Get-SdkFile([string]$Name, [int]$Start, [int]$End, [string]$Sha256) {
    $path = Join-Path $work $Name
    if ((Test-Path -LiteralPath $path) -and (Get-FileHash $path).Hash -eq $Sha256) { return }
    $output = [IO.File]::Create($path)
    try {
        # A dropped connection should only require retrying one small range.
        for ($first = $Start; $first -le $End; $first += 8MB) {
            $last = [Math]::Min($first + 8MB - 1, $End)
            curl.exe --fail --location --silent --show-error --retry 4 --retry-all-errors --max-time 120 `
                --range "$first-$last" --output "$path.part" $sdk
            if ($LASTEXITCODE -or (Get-Item "$path.part").Length -ne $last - $first + 1) {
                throw "Invalid SDK download at bytes $first-$last."
            }
            $output.Write([IO.File]::ReadAllBytes("$path.part"))
        }
    } finally { $output.Dispose() }
    if ((Get-FileHash $path).Hash -ne $Sha256) { throw "Unexpected digest for $Name." }
}

Get-SdkFile WPSDK_en.cab 317861888 628821466 'da825204c4c7ef2c190795f98e58d7effc1ceb3c2e2cee311d94b36d6d9a335d'
Get-SdkFile WindowsPhoneExtensions.msi 629551104 631078911 '6c24ba44b65bc166f391f5151383a0feaad99ee66ed5e80247c40909b25767be'
& $sevenZip e "$work/WPSDK_en.cab" -y "-o$work" 'FL_NetCF.mscorlib.dll.*' 'FL_NetCF.System.dll.*' `
    'FL_NetCF.System.Core.dll.*' 'FL_NetCF.System.Net.dll.*' 'FL_NetCF.System.Xml.dll.*' `
    'FL_NetCF.System.Xml.Linq.dll.*' 'FL_SL.RefAsm.System.Windows.dll.*' 'FL_WP.Phone.dll.*' 'FL_WP.DevicesSensors.dll.*'
if ($LASTEXITCODE) { throw 'Phone framework extraction failed.' }
& $sevenZip e "$work/WindowsPhoneExtensions.msi" -y "-o$work" 'Wm7*Refresh1_dll_File'
if ($LASTEXITCODE) { throw 'XNA extraction failed.' }
foreach ($file in Get-ChildItem -File -Path "$work/FL_*", "$work/Wm7*") {
    $name = [Reflection.AssemblyName]::GetAssemblyName($file.FullName).Name
    Copy-Item -LiteralPath $file.FullName -Destination "$refs/$name.dll" -Force
}
