param(
    [string]$PhoneRefs = $env:WP71ReferenceAssemblies,
    [string]$WindEngine = "$PSScriptRoot/../../../WindEngine"
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if (!$PhoneRefs) { throw 'Supply -PhoneRefs or set WP71ReferenceAssemblies.' }
$PhoneRefs = (Resolve-Path -LiteralPath $PhoneRefs).Path
$WindEngine = (Resolve-Path -LiteralPath $WindEngine).Path
$root = (Resolve-Path "$PSScriptRoot/../..").Path
$project = "$PSScriptRoot/Flipside.WP7.csproj"
$properties = @("-p:PhoneRefs=$PhoneRefs", "-p:WindEngineRoot=$WindEngine")
$previousSources = $env:RestoreSources
try {
    if (!$previousSources -and $WindEngine -ne [IO.Path]::GetFullPath("$root/../WindEngine")) {
        $env:RestoreSources = "$WindEngine/artifacts/packages;https://api.nuget.org/v3/index.json"
    }
    dotnet build $project -c Release @properties
    if ($LASTEXITCODE) { throw 'WP7 build failed.' }
} finally { $env:RestoreSources = $previousSources }

$package = dotnet msbuild $project @properties -getProperty:PkgILBackport_Build
if ($LASTEXITCODE -or !$package) { throw 'ILBackport.Build was not restored.' }
$bin = "$PSScriptRoot/bin/Release/wp71"
$build = "$PSScriptRoot/obj/Release/wp71/ilbackport"
$modern = "$build/modern/obj/Flipside.Game"
foreach ($name in 'Game','Network','Client') {
    $report = Get-Content "$build/$name/Flipside.$name.dll.report.json" -Raw | ConvertFrom-Json -AsHashtable
    if ($report.AllowUnsafe -or $report.Blocked.Count -or $report.Compatible.Count -ne $report.Total -or
        $report.OmittedMembers.Count -or $report.RejectBodies.Count) { throw "Incomplete conversion of Flipside.$name" }
    Write-Output "Flipside.$name $($report.Compatible.Count)/$($report.Total)"
}

# Build the deployment manifest from the verified dependency graph, ignoring stale bin files.
$dest = "$root/artifacts/wp7"
$stage = (New-Item -Type Directory "$dest/package-$([Guid]::NewGuid().ToString('N'))").FullName
$dependencies = @(Get-Content "$build/Client/references.txt")
$files = $dependencies + @('WindEngine.Platforms.WP7.dll','Flipside.WP7.dll')
$parts = foreach ($file in $files) {
    if ($dependencies -contains $file -and (Get-FileHash "$bin/$file").Hash -ne (Get-FileHash "$build/Client/$file").Hash) {
        throw "Stale phone assembly $file"
    }
    Copy-Item -LiteralPath "$bin/$file" -Destination $stage
    '    <AssemblyPart x:Name="{0}" Source="{1}" />' -f [IO.Path]::GetFileNameWithoutExtension($file),$file
}
$names = @(Get-ChildItem "$stage/*.dll" | ForEach-Object BaseName)
dotnet "$package/tools/net10.0/ILBackport.dll" verify $stage $PhoneRefs @names
if ($LASTEXITCODE) { throw 'Invalid WP7 SDK reference or unsafe IL.' }
@"
<Deployment xmlns="http://schemas.microsoft.com/client/2007/deployment" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
            RuntimeVersion="3.0" EntryPointAssembly="Flipside.WP7" EntryPointType="Flipside.Phone.PhoneGame">
  <Deployment.Parts>
$($parts -join [Environment]::NewLine)
  </Deployment.Parts>
</Deployment>
"@ | Set-Content "$stage/AppManifest.xaml"
Copy-Item "$PSScriptRoot/WMAppManifest.xml","$build/Client/LICENSE","$build/Client/*.txt" $stage -Exclude references.txt
Copy-Item "$WindEngine/licenses/components/Markdig/license.txt" "$stage/LICENSE.Markdig.txt"
Copy-Item "$WindEngine/licenses/components/NLayer/LICENSE.NLayer.txt" $stage

# Package the modern client's installed catalogs and exactly their current bundles.
$assets = "$build/modern/bin/Flipside.Client/release/wind-assets"
$restore = Get-Content "$modern/project.assets.json" -Raw | ConvertFrom-Json -AsHashtable
$key = $restore.libraries.Keys | Where-Object { $_ -like 'WindEngine/*' }
$library = $restore.libraries[$key]
$source = $restore.packageFolders.Keys | ForEach-Object { Join-Path $_ $library.path } |
    Where-Object { Test-Path "$_/assets/engine.catalog" } | Select-Object -First 1
if (!$source) { throw 'Missing engine package assets.' }
Copy-Item "$source/licenses" $stage -Recurse
$installed = (New-Item -ItemType Directory "$stage/wind-assets").FullName
$bundles = @(Get-Content "$modern/release/wind/assets/Flipside.catalog.files")
$bundles += @($library.files | Where-Object { $_ -like 'assets/*.bundle' } | ForEach-Object { [IO.Path]::GetFileName($_) })
foreach ($file in $bundles) {
    if ($file -cnotmatch '^[a-f0-9]{64}\.bundle$' -or (Get-FileHash "$assets/$file").Hash -ne $file.Substring(0,64)) {
        throw "Invalid bundle $file"
    }
    Copy-Item "$assets/$file" $installed
}
Copy-Item "$assets/Flipside.catalog","$assets/engine.catalog" $installed
# The shell requires two standalone icons.
Add-Type -AssemblyName System.Drawing
foreach ($side in 62,173) {
    $image = [Drawing.Bitmap]::new($side,$side)
    $g = [Drawing.Graphics]::FromImage($image)
    try {
        foreach ($layer in 'background','foreground') {
            $part = [Drawing.Image]::FromFile("$root/platforms/app-icon/$layer.png")
            try { $g.DrawImage($part,0,0,$side,$side) } finally { $part.Dispose() }
        }
        $name = if ($side -eq 62) { 'Icon' } else { 'Background' }
        $image.Save("$stage/$name.png",[Drawing.Imaging.ImageFormat]::Png)
    } finally { $g.Dispose(); $image.Dispose() }
}
# Stable order, paths and timestamps make repeated packaging comparable.
$archive = [IO.Compression.ZipFile]::Open("$stage.xap", [IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($file in Get-ChildItem -LiteralPath $stage -Recurse -File | Sort-Object FullName) {
        $relative = [IO.Path]::GetRelativePath($stage, $file.FullName).Replace('\','/')
        $entry = $archive.CreateEntry($relative)
        $entry.LastWriteTime = [DateTimeOffset]::new(2000,1,1,0,0,0,[TimeSpan]::Zero)
        $stream = $entry.Open()
        try {
            $source = $file.OpenRead()
            try { $source.CopyTo($stream) } finally { $source.Dispose() }
        } finally { $stream.Dispose() }
    }
} finally { $archive.Dispose() }
Move-Item -LiteralPath "$stage.xap" -Destination "$dest/Flipside-Full.xap" -Force
if ((Split-Path $stage) -eq (Resolve-Path $dest).Path -and (Split-Path $stage -Leaf) -match '^package-[a-f0-9]{32}$') {
    Remove-Item -LiteralPath $stage -Recurse -Force
}
Get-FileHash "$dest/Flipside-Full.xap" | Format-List
