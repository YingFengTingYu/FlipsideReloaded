#requires -Version 7.2
[CmdletBinding(DefaultParameterSetName = 'Pack')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Resolve')]
    [switch]$ResolveRevision,
    [Parameter(Mandatory, ParameterSetName = 'Pack')]
    [ValidateSet('Windows', 'WindowsLegacy', 'WP7', 'Linux', 'Switch', 'Vita', 'Android', 'iOS', 'iOS.Legacy', 'macOS', 'visionOS', 'OpenHarmony', 'Web')]
    [string]$Platform,
    [Parameter(ParameterSetName = 'Pack')]
    [ValidatePattern('^[0-9a-fA-F]{40}$')]
    [string]$Revision,
    [Parameter(ParameterSetName = 'Pack')]
    [string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$engineRepository = 'https://github.com/YingFengTingYu/WindEngine'

function Invoke-Checked([string]$Executable, [string[]]$Arguments) {
    & $Executable @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "$Executable exited with $LASTEXITCODE ($($Arguments -join ' '))."
    }
}

if (!$Revision) {
    $previousGitPrompt = $env:GIT_TERMINAL_PROMPT
    try {
        $env:GIT_TERMINAL_PROMPT = '0'
        $props = [xml](Get-Content "$PSScriptRoot/../../Directory.Build.props" -Raw)
        $version = $props.Project.PropertyGroup.WindEngineVersion.InnerText
        $tag = "refs/tags/v$version"
        $refs = Invoke-Checked git @('-c', 'credential.helper=', 'ls-remote', '--exit-code', "$engineRepository.git", $tag, "$tag^{}")
        # Prefer the peeled commit when the release tag is annotated.
        $ref = @($refs | Where-Object { $_.EndsWith("$tag^{}") }) + @($refs | Where-Object { $_.EndsWith($tag) })
        if (!$version -or !$ref.Count -or $ref[0] -notmatch '^([0-9a-f]{40})\s+') {
            throw "Could not resolve the WindEngine release $tag."
        }
        $Revision = $Matches[1]
    } finally {
        $env:GIT_TERMINAL_PROMPT = $previousGitPrompt
    }
}
if ($ResolveRevision) { return $Revision }

$platformProjects = @{
    Windows = @('Direct3D8', 'Direct3D9', 'Direct3D10', 'Direct3D11', 'Direct3D12', 'OpenGL', 'Vulkan')
    WindowsLegacy = @()
    WP7 = @()
    Vita = @('Gxm')
    Linux = @('OpenGL', 'Vulkan')
    Switch = @('OpenGL', 'Deko3d')
    Android = @('OpenGL', 'Vulkan')
    iOS = @('OpenGL', 'Metal')
    'iOS.Legacy' = @('OpenGL')
    macOS = @('OpenGL', 'Metal')
    visionOS = @('Metal')
    OpenHarmony = @('OpenGL', 'Vulkan')
    Web = @('OpenGL', 'WebGPU')
}
$Platform = $platformProjects.Keys | Where-Object { $_ -eq $Platform }
$backends = $platformProjects[$Platform]
$appleTarget = if ($Platform -in 'iOS', 'macOS') { "net10.0-$($Platform.ToLowerInvariant())" }

if (!$OutputDirectory) {
    $temporary = if ($env:RUNNER_TEMP) { $env:RUNNER_TEMP } else { [IO.Path]::GetTempPath() }
    $OutputDirectory = Join-Path $temporary ("flipside-windengine-$Platform-" + [guid]::NewGuid().ToString('N'))
}
$work = [IO.Path]::GetFullPath($OutputDirectory)
if ((Test-Path -LiteralPath $work) -and (Get-ChildItem -LiteralPath $work -Force | Select-Object -First 1)) {
    throw "Use an empty bootstrap directory: $work"
}
$engine = Join-Path $work 'source'
$feed = Join-Path $work 'feed'
$packages = Join-Path $work 'packages'
New-Item -ItemType Directory -Path $engine, $feed, $packages -Force | Out-Null

function Pack-EngineProject([string]$Project) {
    $arguments = @(
        'pack', (Join-Path $engine $Project), '-c', 'Release', '--artifacts-path', (Join-Path $work 'build'),
        '--output', $feed, "-p:RestoreConfigFile=$publicConfig", "-p:RestorePackagesPath=$packages",
        "-p:RepositoryUrl=$engineRepository", "-p:RepositoryCommit=$Revision", '--nologo'
    )
    if ($Platform -eq 'visionOS') { $arguments += '-p:WindEngineVisionOSPublish=true' }
    if ($appleTarget) { $arguments += "-p:WindEngineAppleTarget=$appleTarget" }
    Invoke-Checked dotnet $arguments
}

$previousGitPrompt = $env:GIT_TERMINAL_PROMPT
try {
    $env:GIT_TERMINAL_PROMPT = '0'
    Invoke-Checked git @('-C', $engine, 'init', '--quiet')
    Invoke-Checked git @('-C', $engine, 'config', 'core.autocrlf', 'false')
    Invoke-Checked git @('-C', $engine, '-c', 'credential.helper=', 'fetch', '--no-tags', '--depth', '1',
        "$engineRepository.git", $Revision)
    Invoke-Checked git @('-C', $engine, 'checkout', '--detach', '--quiet', 'FETCH_HEAD')
}
finally {
    $env:GIT_TERMINAL_PROMPT = $previousGitPrompt
}
if ((Invoke-Checked git @('-C', $engine, 'rev-parse', 'HEAD')) -ne $Revision) {
    throw "The WindEngine fetch did not resolve to $Revision."
}
$coreProject = 'src/WindEngine/WindEngine.csproj'
$engineVersion = Invoke-Checked dotnet @(
    'msbuild', (Join-Path $engine $coreProject), '-getProperty:PackageVersion', '-p:Configuration=Release', '-nologo'
)
if ($engineVersion -isnot [string] -or [string]::IsNullOrWhiteSpace($engineVersion)) {
    throw "Could not read the WindEngine package version at $Revision."
}

$publicConfig = Join-Path $work 'public.NuGet.Config'
@'
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
</configuration>
'@ | Set-Content -LiteralPath $publicConfig -Encoding utf8

Pack-EngineProject $coreProject
Pack-EngineProject 'tools/WindEngine.Build/WindEngine.Build.csproj'
if ($Platform -notin 'Vita', 'WP7', 'WindowsLegacy', 'visionOS', 'iOS.Legacy') {
    Pack-EngineProject 'tests/WindEngine.Testing/WindEngine.Testing.csproj'
    $backends = @($backends) + @('Direct3D11', 'OpenGL') | Select-Object -Unique
}
foreach ($backend in $backends) {
    Pack-EngineProject "src/graphics/WindEngine.Graphics.$backend/WindEngine.Graphics.$backend.csproj"
}
# The CLR 2 and phone hosts are built from source against their target frameworks.
if ($Platform -notin 'WP7', 'WindowsLegacy') {
    $platformProject = "WindEngine.Platforms.$Platform"
    if ($Platform -in 'Switch', 'Vita') { $platformProject += '.Homebrew' }
    Pack-EngineProject "src/platforms/$platformProject/$platformProject.csproj"
}

$nugetConfig = Join-Path $work 'NuGet.Config'
$feedXml = [Security.SecurityElement]::Escape($feed)
@"
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="WindEngine CI" value="$feedXml" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <clear />
    <packageSource key="WindEngine CI">
      <package pattern="WindEngine" />
      <package pattern="WindEngine.*" />
    </packageSource>
    <packageSource key="nuget.org">
      <package pattern="*" />
    </packageSource>
  </packageSourceMapping>
</configuration>
"@ | Set-Content -LiteralPath $nugetConfig -Encoding utf8

if ($env:GITHUB_ENV) {
    @("WindEngineVersion=$engineVersion", "RestoreConfigFile=$nugetConfig", "NUGET_PACKAGES=$packages") |
        Add-Content -LiteralPath $env:GITHUB_ENV -Encoding utf8
}
if ($env:GITHUB_OUTPUT) {
    @("source=$engine", "feed=$feed", "nuget-config=$nugetConfig") | Add-Content -LiteralPath $env:GITHUB_OUTPUT -Encoding utf8
}
Write-Output "WindEngine $engineVersion ($Revision) for ${Platform}: $feed"
Write-Output "WindEngineVersion=$engineVersion"
Write-Output "RestoreConfigFile=$nugetConfig"
Write-Output "NUGET_PACKAGES=$packages"
