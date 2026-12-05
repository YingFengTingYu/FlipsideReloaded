#requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$UnsignedApk,
    [Parameter(Mandatory)][string]$SignedApk,
    [string]$AndroidSdkDirectory = $env:ANDROID_HOME,
    [string]$JavaSdkDirectory = $env:JAVA_HOME
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false

if (!$AndroidSdkDirectory) { $AndroidSdkDirectory = $env:ANDROID_SDK_ROOT }
if (!$AndroidSdkDirectory -or !$JavaSdkDirectory) {
    throw 'Set ANDROID_HOME and JAVA_HOME, or supply the SDK directories.'
}
if (!$env:ANDROID_SIGNING_KEYSTORE_BASE64 -or !$env:ANDROID_SIGNING_PASSWORD) {
    throw 'Configure ANDROID_SIGNING_KEYSTORE_BASE64 and ANDROID_SIGNING_PASSWORD in the android-signing environment.'
}
$expectedDigest = $env:ANDROID_SIGNING_CERT_SHA256
if ($expectedDigest -notmatch '\A[0-9a-fA-F]{64}\z') {
    throw 'Set ANDROID_SIGNING_CERT_SHA256 to the 64-character SHA-256 digest of the signing certificate.'
}

$inputPath = (Resolve-Path -LiteralPath $UnsignedApk).Path
$outputPath = [IO.Path]::GetFullPath($SignedApk)
if ($inputPath -eq $outputPath) { throw 'The signed APK needs a separate output path.' }

$exe = if ($IsWindows) { '.exe' } else { '' }
$buildTools = Join-Path $AndroidSdkDirectory 'build-tools/37.0.0'
$zipalign = Join-Path $buildTools "zipalign$exe"
$apksigner = Join-Path $buildTools 'lib/apksigner.jar'
$java = Join-Path $JavaSdkDirectory "bin/java$exe"
foreach ($tool in @($zipalign, $apksigner, $java)) {
    if (!(Test-Path -LiteralPath $tool -PathType Leaf)) { throw "Missing Android signing tool: $tool" }
}

& $zipalign -c -P 16 4 $inputPath
if ($LASTEXITCODE -ne 0) { throw 'The APK must be aligned before signing.' }

$scratch = Join-Path ([IO.Path]::GetTempPath()) ("flipside-signing-" + [Guid]::NewGuid())
$keyStore = Join-Path $scratch 'release.p12'
$verifiedApk = Join-Path $scratch 'signed.apk'
if ($IsWindows) {
    [IO.Directory]::CreateDirectory($scratch) | Out-Null
} else {
    [IO.Directory]::CreateDirectory($scratch, [IO.UnixFileMode]'UserRead, UserWrite, UserExecute') | Out-Null
}

try {
    [IO.File]::WriteAllBytes($keyStore, [Convert]::FromBase64String($env:ANDROID_SIGNING_KEYSTORE_BASE64))
    & $java -jar $apksigner sign --ks $keyStore --ks-type PKCS12 --ks-key-alias flipside `
        --ks-pass env:ANDROID_SIGNING_PASSWORD --key-pass env:ANDROID_SIGNING_PASSWORD `
        --v2-signing-enabled true --v3-signing-enabled true --v4-signing-enabled false `
        --out $verifiedApk $inputPath
    if ($LASTEXITCODE -ne 0) { throw 'APK signing failed.' }

    $verification = & $java -jar $apksigner verify --Werr --verbose --print-certs $verifiedApk
    if ($LASTEXITCODE -ne 0) { throw 'The APK failed signature verification.' }
    $digests = @(
        $verification | ForEach-Object {
            if ($_ -match 'certificate SHA-256 digest:\s*([0-9a-fA-F]{64})\s*$') { $Matches[1] }
        } | Sort-Object -Unique
    )
    if ($digests.Count -ne 1 -or $digests[0] -ine $expectedDigest) {
        throw 'The APK was signed with a different certificate.'
    }

    & $zipalign -c -P 16 4 $verifiedApk
    if ($LASTEXITCODE -ne 0) { throw 'The signed APK failed alignment verification.' }

    [IO.Directory]::CreateDirectory((Split-Path -Parent $outputPath)) | Out-Null
    Copy-Item -LiteralPath $verifiedApk -Destination $outputPath -Force
    Write-Host "Verified APK signing certificate SHA-256 $expectedDigest"
    Write-Output $outputPath
}
finally {
    foreach ($path in @($verifiedApk, $keyStore)) {
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
    }
    Remove-Item -LiteralPath $scratch
}
