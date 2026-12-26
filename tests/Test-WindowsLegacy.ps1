# Requires a 64-bit Windows desktop, .NET Framework 3.5, a supported graphics device and an audio output.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = (Resolve-Path "$PSScriptRoot/..").Path
& "$root/scripts/ci/bootstrap-windengine.ps1" | Out-Null
$project = 'Flipside.Windows.Legacy'
foreach ($arch in 'x86','x64') {
    $stage = "$root/artifacts/windows-legacy/$arch"
    $package = "$stage/package"
    dotnet publish "$root/platforms/$project" -c Release "-p:PlatformTarget=$arch" --artifacts-path $stage -o $package
    if ($LASTEXITCODE) { throw "Publish failed for $arch" }
    $bin = "$stage/bin/$project/release"
    if (!(Test-Path "$package/Game.content") -or (Test-Path "$package/wind-assets")) {
        throw 'Expected the desktop Game.content archive without loose assets.'
    }
    foreach ($file in Get-ChildItem "$bin/*" -File -Include *.dll,*.exe,*.exe.config) {
        if ((Get-FileHash $file.FullName).Hash -ne (Get-FileHash "$package/$($file.Name)").Hash) {
            throw "Published binary mismatch for $($file.Name)"
        }
    }
    # The compiler embeds the individual images as Win32 RT_ICON entries.
    # Latin1 is a reversible byte-to-char mapping for the ordinal search.
    $ico = @(Get-ChildItem "$stage/obj/$project/app-icon" -Recurse -Filter app_icon.ico)
    if ($ico.Count -ne 1) { throw 'Expected a single WindPack icon output.' }
    $bytes = [IO.File]::ReadAllBytes($ico[0].FullName)
    $images = [BitConverter]::ToUInt16($bytes, 4)
    $pe = [Text.Encoding]::Latin1.GetString([IO.File]::ReadAllBytes("$bin/Flipside.exe"))
    if ($images -lt 2) { throw 'Expected multiple icon sizes.' }
    for ($i = 0; $i -lt $images; $i++) {
        $size = [BitConverter]::ToInt32($bytes, 14 + 16 * $i)
        $start = [BitConverter]::ToInt32($bytes, 18 + 16 * $i)
        $image = [Text.Encoding]::Latin1.GetString($bytes, $start, $size)
        if (!$size -or !$pe.Contains($image, [StringComparison]::Ordinal)) { throw "Missing icon image $i" }
    }
    Write-Output "PASS $arch embedded $images WindPack icon images"

    $modern = "$stage/obj/$project/release/client/bin"
    foreach ($name in 'Flipside.Game','Flipside.Network','Flipside.Client') {
        $converted = "$modern/$name/ilbackport/release/net35/$name"
        $report = Get-Content "$converted/$name.dll.report.json" -Raw | ConvertFrom-Json -AsHashtable
        if (!$report.AllowUnsafe -or $report.Compatible.Count -ne $report.Total -or $report.Blocked.Count -or
            $report.OmittedMembers.Count -or $report.RejectBodies.Count) { throw "Incomplete conversion of $name" }
        $stamp = Get-Content "$converted/build.json" -Raw | ConvertFrom-Json -AsHashtable
        if ($stamp.Source -ne (Get-FileHash "$modern/$name/release/$name.dll").Hash) { throw "Stale input for $name" }
        foreach ($file in ($stamp.Outputs.Keys -like '*.dll')) {
            if ((Get-FileHash "$bin/$file").Hash -ne $stamp.Outputs[$file]) { throw "Stale deployed $file" }
        }
    }

    # Compare both catalogs and all installed bundles with the modern game's output.
    $assets = "$modern/Flipside.Game/release/wind-assets"
    foreach ($file in @('engine.catalog','Flipside.catalog') + @(Get-ChildItem "$assets/*.bundle" | ForEach-Object Name)) {
        if ((Get-FileHash "$bin/wind-assets/$file").Hash -ne (Get-FileHash "$assets/$file").Hash) {
            throw "Asset mismatch for $file"
        }
    }

    $save = (New-Item -ItemType Directory "$stage/data-$(New-Guid)").FullName
    $app = Start-Process -FilePath "$package/Flipside.exe" -ArgumentList "--frames 65 --data-root `"$save`"" `
        -WorkingDirectory $save -WindowStyle Hidden -PassThru
    try {
        $runtime = $null
        $timeout = [Diagnostics.Stopwatch]::StartNew()
        while (!$app.WaitForExit(100)) {
            if ($timeout.Elapsed.TotalSeconds -gt 60) { throw "Startup timeout for $arch" }
            if (!$runtime) {
                $app.Refresh()
                $runtime = $app.Modules | Where-Object ModuleName -eq 'mscorwks.dll' | Select-Object -First 1
            }
        }
        $framework = if ($arch -eq 'x86') { 'Framework' } else { 'Framework64' }
        if ($app.ExitCode -ne 0 -or !$runtime -or $runtime.FileName -notlike "*\$framework\v2.0.50727\mscorwks.dll") {
            throw "Expected a clean exit on $arch CLR 2, got exit code $($app.ExitCode)"
        }
        Write-Output "PASS $arch $($runtime.FileName), original client, DLLs and Game.content"
    } finally {
        if (!$app.HasExited) { $app.Kill() }
        $app.Dispose()
    }
}
