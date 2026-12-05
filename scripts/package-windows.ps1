#requires -Version 7.2
[CmdletBinding()]
param(
    [ValidateSet('Client', 'Relay', 'All')]
    [string]$Component = 'All',
    [string]$ClientProject,
    [string]$ClientPublishDirectory,
    [string]$OutputDirectory,
    [string]$ArtifactsPath = $env:FLIPSIDE_ARTIFACTS_PATH,
    [string[]]$ClientProperty = @()
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$root = Split-Path $PSScriptRoot -Parent
if (!$OutputDirectory) { $OutputDirectory = Join-Path $root 'artifacts/release' }
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)

$includeClient = $Component -ne 'Relay'
$includeRelay = $Component -ne 'Client'
if ($includeClient -and ([bool]$ClientProject -eq [bool]$ClientPublishDirectory)) {
    throw 'Specify either -ClientProject or -ClientPublishDirectory when packaging the client.'
}
if ($includeClient -and $ClientProject -and !$IsWindows) {
    throw 'Publishing Windows NativeAOT requires a Windows build host.'
}

function Assert-OutputFile([string]$Directory, [string]$Name) {
    $file = Get-Item -LiteralPath (Join-Path $Directory $Name) -ErrorAction SilentlyContinue
    if (!$file -or $file.PSIsContainer -or $file.Length -eq 0) {
        throw "Missing or empty publish output '$Name' in '$Directory'."
    }
}

function Install-ReleaseDirectory([string]$Directory, [string]$Name, [hashtable]$ExtraFiles) {
    $source = (Resolve-Path -LiteralPath $Directory).ProviderPath
    $parent = (Resolve-Path -LiteralPath $OutputDirectory).ProviderPath
    $separator = [IO.Path]::DirectorySeparatorChar
    $sourceTree = $source.TrimEnd('\', '/') + $separator
    $parentTree = $parent.TrimEnd('\', '/') + $separator
    if ($parentTree.StartsWith($sourceTree, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Choose an output directory outside the source publish tree.'
    }

    $destination = Join-Path $parent $Name
    if ($sourceTree.StartsWith($destination.TrimEnd('\', '/') + $separator, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'The source publish tree cannot be inside the destination release.'
    }

    $suffix = [Guid]::NewGuid().ToString('N')
    $incoming = Join-Path $parent ('.flipside-incoming-' + $suffix)
    $previous = Join-Path $parent ('.flipside-previous-' + $suffix)
    $committed = $false
    $null = New-Item -ItemType Directory -Path $incoming
    try {
        foreach ($file in Get-ChildItem -LiteralPath $source -Recurse -File -Force) {
            $entry = [IO.Path]::GetRelativePath($source, $file.FullName)
            if ($file.Extension -eq '.pdb' -or $ExtraFiles.ContainsKey($entry)) { continue }
            $target = Join-Path $incoming $entry
            $null = New-Item -ItemType Directory -Path (Split-Path $target -Parent) -Force
            Copy-Item -LiteralPath $file.FullName -Destination $target
        }
        foreach ($entry in $ExtraFiles.Keys) {
            Copy-Item -LiteralPath $ExtraFiles[$entry] -Destination (Join-Path $incoming $entry)
        }

        if (Test-Path -LiteralPath $destination) {
            $existing = Get-Item -LiteralPath $destination -Force
            if (!$existing.PSIsContainer -or ($existing.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                (Resolve-Path -LiteralPath $destination).ProviderPath -ne $destination) {
                throw "The release destination is not an ordinary directory: $destination"
            }
            [IO.Directory]::Move($destination, $previous)
        }
        try {
            if ((Resolve-Path -LiteralPath $incoming).ProviderPath -ne $incoming) {
                throw 'The staged release directory resolved outside its intended path.'
            }
            [IO.Directory]::Move($incoming, $destination)
            $committed = $true
        } catch {
            if (Test-Path -LiteralPath $previous -PathType Container) {
                [IO.Directory]::Move($previous, $destination)
            }
            throw
        }
        Write-Output $destination
    } finally {
        $stagedDirectories = @($incoming)
        if ($committed) { $stagedDirectories += $previous }
        foreach ($directory in $stagedDirectories) {
            if ((Test-Path -LiteralPath $directory -PathType Container) -and
                (Resolve-Path -LiteralPath $directory).ProviderPath -eq $directory -and
                (Split-Path $directory -Parent) -eq $parent -and
                (Split-Path $directory -Leaf) -match '^\.flipside-(incoming|previous)-[0-9a-f]{32}$') {
                Remove-Item -LiteralPath $directory -Recurse -Force
            }
        }
    }
}

$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$stage = Join-Path $tempRoot ('flipside-windows-release-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $OutputDirectory -Force
$null = New-Item -ItemType Directory -Path $stage
try {
    if (!$ArtifactsPath) { $ArtifactsPath = Join-Path $stage 'build' }
    $ArtifactsPath = [IO.Path]::GetFullPath($ArtifactsPath)
    $launcherFiles = Join-Path $PSScriptRoot 'windows'
    $quickstart = Join-Path $launcherFiles 'Quickstart.zh-CN.txt'

    if ($includeClient) {
        if ($ClientProject) {
            $ClientProject = (Resolve-Path -LiteralPath $ClientProject).ProviderPath
            $ClientPublishDirectory = Join-Path $stage 'client'
            $clientOptions = @($ClientProperty | ForEach-Object { "-p:$_" })
            dotnet publish $ClientProject -c Release -r win-x64 --self-contained `
                -o $ClientPublishDirectory "-p:ArtifactsPath=$ArtifactsPath" @clientOptions `
                -p:PublishAot=true -p:WindEnginePublishContentArchive=true | Out-Host
            if ($LASTEXITCODE -ne 0) { throw 'Windows NativeAOT client publish failed.' }
        } else {
            $ClientPublishDirectory = (Resolve-Path -LiteralPath $ClientPublishDirectory).ProviderPath
        }

        Assert-OutputFile $ClientPublishDirectory 'Flipside.exe'
        Assert-OutputFile $ClientPublishDirectory 'Game.content'
        Install-ReleaseDirectory $ClientPublishDirectory 'Windows-x64' @{
            'Quickstart.zh-CN.txt' = $quickstart
        }
    }

    if ($includeRelay) {
        $relayProject = Join-Path $root 'tools/Flipside.Server/Flipside.Server.csproj'
        $relayDirectory = Join-Path $stage 'relay'
        dotnet publish $relayProject -c Release -r win-x64 --self-contained `
            -o $relayDirectory "-p:ArtifactsPath=$ArtifactsPath" | Out-Host
        if ($LASTEXITCODE -ne 0) { throw 'Windows self-contained relay publish failed.' }

        Assert-OutputFile $relayDirectory 'Flipside.Server.exe'
        Assert-OutputFile $relayDirectory 'coreclr.dll'
        Install-ReleaseDirectory $relayDirectory 'Relay-Windows-x64' @{
            'Start-Relay.cmd' = Join-Path $launcherFiles 'Start-Relay.cmd'
            'Quickstart.zh-CN.txt' = $quickstart
        }
    }
} finally {
    $resolvedStage = (Resolve-Path -LiteralPath $stage).ProviderPath
    $resolvedParent = (Resolve-Path -LiteralPath $tempRoot).ProviderPath
    $stageParent = Split-Path $resolvedStage -Parent
    if ($stageParent.TrimEnd('\', '/') -eq $resolvedParent.TrimEnd('\', '/') -and
        (Split-Path $resolvedStage -Leaf) -match '^flipside-windows-release-[0-9a-f]{32}$') {
        Remove-Item -LiteralPath $resolvedStage -Recurse -Force
    }
}
