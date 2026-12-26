#requires -Version 7.2
[CmdletBinding()]
param(
    [string]$OutputDirectory,
    [string]$ArtifactsPath,
    [ValidateSet('android-arm64', 'android-x64')]
    [string]$RuntimeIdentifier = 'android-arm64',
    [string]$AndroidSdkDirectory = $env:ANDROID_HOME,
    [string]$AndroidNdkDirectory = $env:ANDROID_NDK_HOME,
    [string]$JavaSdkDirectory = $env:JAVA_HOME
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$root = Join-Path $PSScriptRoot '../..' -Resolve

if (!$OutputDirectory) { $OutputDirectory = Join-Path $root 'outputs/ci/android' }
if (!$ArtifactsPath) { $ArtifactsPath = Join-Path $root 'artifacts/ci/android' }
if (!$AndroidSdkDirectory) { $AndroidSdkDirectory = $env:ANDROID_SDK_ROOT }
if (!$AndroidSdkDirectory) { throw 'Set ANDROID_HOME or pass -AndroidSdkDirectory.' }
if (!$JavaSdkDirectory) { throw 'Set JAVA_HOME to JDK 21 or pass -JavaSdkDirectory.' }
if (!$AndroidNdkDirectory) { $AndroidNdkDirectory = Join-Path $AndroidSdkDirectory 'ndk/27.3.13750724' }

$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
$ArtifactsPath = [IO.Path]::GetFullPath($ArtifactsPath)
$AndroidSdkDirectory = (Resolve-Path -LiteralPath $AndroidSdkDirectory).Path
$AndroidNdkDirectory = (Resolve-Path -LiteralPath $AndroidNdkDirectory).Path
$JavaSdkDirectory = (Resolve-Path -LiteralPath $JavaSdkDirectory).Path
$scratch = Join-Path $ArtifactsPath "verify-$RuntimeIdentifier"
New-Item -ItemType Directory -Force $scratch | Out-Null
$buildTools = Join-Path $AndroidSdkDirectory 'build-tools/37.0.0'
$extension = if ($IsWindows) { '.exe' } else { '' }
$aapt2 = Join-Path $buildTools "aapt2$extension"
$zipalign = Join-Path $buildTools "zipalign$extension"
$apksigner = Join-Path $buildTools 'lib/apksigner.jar'
$java = Join-Path $JavaSdkDirectory "bin/java$extension"
$hostTag = if ($IsWindows) { 'windows-x86_64' } elseif ($IsMacOS) { 'darwin-x86_64' } else { 'linux-x86_64' }
$readelf = Join-Path $AndroidNdkDirectory "toolchains/llvm/prebuilt/$hostTag/bin/llvm-readelf$extension"
foreach ($tool in @($aapt2, $zipalign, $apksigner, $java, $readelf)) {
    if (!(Test-Path -LiteralPath $tool -PathType Leaf)) { throw "Missing Android build tool: $tool" }
}

$project = Join-Path $root 'platforms/Flipside.Android/Flipside.Android.csproj'
$applicationId = dotnet msbuild $project -nologo -p:Configuration=Release "-p:RuntimeIdentifier=$RuntimeIdentifier" `
    "-p:ArtifactsPath=$ArtifactsPath" -getProperty:ApplicationId
if ($LASTEXITCODE -ne 0 -or !$applicationId) { throw 'Could not resolve the Android application ID.' }
# The SDK can also emit a debug-signed convenience APK. Use its unsigned package output.
dotnet build $project -c Release -r $RuntimeIdentifier --artifacts-path $ArtifactsPath -t:Package `
    '-p:PublishAot=true' '-p:AndroidKeyStore=false' "-p:_ApkDebugKeyStore=$(Join-Path $scratch 'debug.keystore')" `
    "-p:AndroidSdkDirectory=$AndroidSdkDirectory" "-p:AndroidNdkDirectory=$AndroidNdkDirectory" `
    "-p:JavaSdkDirectory=$JavaSdkDirectory" '-p:AndroidSdkBuildToolsVersion=37.0.0' --nologo
if ($LASTEXITCODE -ne 0) { throw 'Android NativeAOT packaging failed.' }

$rawApk = Join-Path $ArtifactsPath "bin/Flipside.Android/release_$RuntimeIdentifier/$applicationId.apk"
$apkName = "Flipside-$RuntimeIdentifier-unsigned.apk"
$alignedApk = Join-Path $scratch $apkName
& $zipalign -f -P 16 4 $rawApk $alignedApk
if ($LASTEXITCODE -ne 0) { throw 'APK alignment failed.' }
& $zipalign -c -P 16 4 $alignedApk
if ($LASTEXITCODE -ne 0) { throw 'APK alignment verification failed.' }

$signatures = & $java -jar $apksigner verify --verbose $alignedApk 2>&1
if ($LASTEXITCODE -ne 1 -or ($signatures -join "`n") -notmatch 'Missing META-INF/MANIFEST\.MF') {
    throw "Expected an unsigned APK, apksigner output: $($signatures -join ' ')"
}

$metadata = & $aapt2 dump badging $alignedApk
if ($LASTEXITCODE -ne 0 -or !($metadata -join "`n").Contains("package: name='$applicationId'") -or
    ($metadata -join "`n") -notmatch "launchable-activity: name='[^']+\.MainActivity'") {
    throw 'The APK must declare the Flipside application ID and launch activity.'
}
$manifest = & $aapt2 dump xmltree --file AndroidManifest.xml $alignedApk
if ($LASTEXITCODE -ne 0 -or ($manifest -join "`n") -notmatch 'net\.dot\.jni\.nativeaot\.NativeAotRuntimeProvider') {
    throw 'The APK is missing the Android NativeAOT runtime provider.'
}

$abi = if ($RuntimeIdentifier -eq 'android-arm64') { 'arm64-v8a' } else { 'x86_64' }
$apk = [IO.Compression.ZipFile]::OpenRead($alignedApk)
try {
    $nativeName = "lib/$abi/libFlipside.Android.so"
    $native = $apk.GetEntry($nativeName)
    if (!$native -or @($apk.Entries | Where-Object FullName -like 'lib/*/*.so').Count -ne 1 -or
        ($apk.Entries.FullName -match '(^assemblies/|\.dll$|^META-INF/.*\.(SF|RSA|DSA|EC)$)')) {
        throw "Expected one NativeAOT library at $nativeName and no managed assemblies or JAR signatures."
    }
    $nativePath = Join-Path $scratch $native.Name
    [IO.Compression.ZipFileExtensions]::ExtractToFile($native, $nativePath, $true)
    foreach ($catalog in @('assets/Flipside.catalog', 'assets/engine.catalog')) {
        $entry = $apk.GetEntry($catalog)
        if (!$entry -or $entry.Length -eq 0 -or $entry.CompressedLength -ne $entry.Length) {
            throw "Expected a stored WindEngine catalog: $catalog"
        }
    }
    $bundles = @($apk.Entries | Where-Object FullName -match '^assets/[0-9a-f]{64}\.bundle$')
    if ($bundles.Count -lt 2) { throw 'Expected the game and engine resource bundles in the APK.' }
    foreach ($bundle in $bundles) {
        $stream = $bundle.Open()
        try { $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) }
        finally { $stream.Dispose() }
        if ($bundle.CompressedLength -ne $bundle.Length -or $bundle.Name -ine "$hash.bundle") {
            throw "Expected a stored, content-addressed WindEngine bundle: $($bundle.FullName)"
        }
    }
}
finally { $apk.Dispose() }

$elf = & $readelf --file-header --program-headers --dyn-syms --wide $nativePath
$machine = if ($RuntimeIdentifier -eq 'android-arm64') { 'AArch64' } else { 'X86-64' }
$segments = @($elf -match '^\s*LOAD\s')
if ($LASTEXITCODE -ne 0 -or ($elf -join "`n") -notmatch "Machine:.*$machine" -or
    ($elf -join "`n") -notmatch 'Java_net_dot_jni_nativeaot_JavaInteropRuntime_init' -or
    !$segments.Count -or @($segments | Where-Object { [Convert]::ToInt64(($_ -split '\s+')[-1], 16) -lt 16384 }).Count) {
    throw 'Expected the NativeAOT JNI entry point and 16 KiB ELF load-segment alignment.'
}

New-Item -ItemType Directory -Force $OutputDirectory | Out-Null
$output = Join-Path $OutputDirectory $apkName
Copy-Item -LiteralPath $alignedApk -Destination $output -Force
Write-Host "Verified unsigned $abi NativeAOT APK with $($bundles.Count) resource bundles."
Write-Output $output
