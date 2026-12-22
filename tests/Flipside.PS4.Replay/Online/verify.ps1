#requires -Version 7.3
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Dotnet,
    [Parameter(Mandatory)][string]$Out,
    [Parameter(Mandatory)][int]$Rounds,
    [Parameter(Mandatory)][int]$TimeoutSeconds,
    [switch]$FullHd,
    [string]$WindEngineVersion,
    [string]$Runner,
    [string]$Assets
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$project = "$PSScriptRoot/Flipside.PS4.Opponent.csproj"
$options = @('-c','Release','-m:2','-p:NuGetAudit=false',"-p:ArtifactsPath=$Out/desktop")
if ($WindEngineVersion) { $options += "-p:WindEngineVersion=$WindEngineVersion" }
if (!$Runner) { $options += '-p:FlipsidePS4OnlineTest=true' }
if ($Assets) { $options += "-p:FlipsidePS4PackedAssets=$((Resolve-Path -LiteralPath $Assets).Path)" }
& $Dotnet build $project @options | Tee-Object -FilePath "$Out/desktop.log"
$dll = "$Out/desktop/bin/Flipside.PS4.Opponent/release/Flipside.PS4.Opponent.dll"
$start = [Diagnostics.ProcessStartInfo]::new($Dotnet)
$start.UseShellExecute = $false
$start.CreateNoWindow = $true
$start.WindowStyle = 'Hidden'
$start.WorkingDirectory = $Out
$start.RedirectStandardOutput = $true
$start.RedirectStandardError = $true
foreach ($arg in $dll,"$Rounds") { $start.ArgumentList.Add($arg) }
$ready = "$Out/ready.txt"
if ($Runner) { $start.ArgumentList.Add($ready) }
$peer = [Diagnostics.Process]::Start($start)
try {
    $stdout = $peer.StandardOutput.ReadToEndAsync()
    $stderr = $peer.StandardError.ReadToEndAsync()
    if ($Runner) {
        $until = [DateTime]::UtcNow.AddSeconds(60)
        while (!(Test-Path -LiteralPath $ready)) {
            if ($peer.HasExited -or [DateTime]::UtcNow -gt $until) { throw "Opponent did not open a room. See $Out/opponent.err" }
            Start-Sleep -Milliseconds 100
        }
        $endpoint = [IO.File]::ReadAllText($ready)
        if ($endpoint -cnotmatch '^ws://127\.0\.0\.1:\d{1,5}/race$') { throw 'The test only connects to loopback.' }
        $extra = @{}
        if (!$Rounds) {
            # Only the SDL window owned by this new process receives these inputs.
            $tools = & "$PSScriptRoot/../../../scripts/ci/bootstrap-windengine.ps1"
            . "$tools/tests/PS4Host/input.ps1"
            $gameArgs = @('--frames','1200','--host',$endpoint,'PS4-check','2')
            $markers = @('[PS4] ready','[PS4] host disposed','[PS4] frames=1200')
            $extra.InputBindings = @('pad_left:1 = a','pad_right:1 = d','cross:1 = n')
            $extra.ProcessStarted = {
                param($app,$directory)
                $until = [DateTime]::UtcNow.AddSeconds(45)
                while (!(Test-Path -LiteralPath "$directory/../ready.txt.race")) {
                    if ($app.HasExited -or [DateTime]::UtcNow -gt $until) { throw 'No race handshake.' }
                    Start-Sleep -Milliseconds 50
                }
                foreach ($key in 68,78,65) { # D, N, A
                    [PS4HostTest.Driver]::Key($app,$key,$true)
                    Start-Sleep -Milliseconds 700
                    [PS4HostTest.Driver]::Key($app,$key,$false)
                    Start-Sleep -Milliseconds 250
                }
            }
        } else {
            $gameArgs = @('--join',$endpoint,'PS4-check')
            $markers = @('[PS4] ready','[GUEST] round=1 seat=1 track=1 seed=37 laps=3',
                "[GUEST] PASS rounds=$Rounds rematchFrames=50 disconnect=PeerLeft returned=lobby",'[PS4] host disposed')
            $extra.ProcessStarted = {
                param($app,$directory)
                $timer = [Diagnostics.Stopwatch]::StartNew()
                $log = Join-Path $directory 'emulator.csv'
                'elapsedMs,privateBytes,workingSetBytes' | Set-Content $log -Encoding utf8NoBOM
                while (!$app.WaitForExit(5000)) {
                    $app.Refresh()
                    if ($app.HasExited) { break }
                    "$($timer.ElapsedMilliseconds),$($app.PrivateMemorySize64),$($app.WorkingSet64)" | Add-Content $log -Encoding utf8NoBOM
                }
            }
        }
        if ($FullHd) { $gameArgs = @('--1080p') + $gameArgs }
        $markers[0] = if ($FullHd) { '[PS4] ready 1920x1080' } else { '[PS4] ready 1280x720' }
        & $Runner "$Out/app/Flipside.PS4.Homebrew.pkg" -HostEntropy -Output "$Out/run" -GameArguments $gameArgs -Expect $markers -TimeoutSeconds $TimeoutSeconds @extra
    }
    $timeout = if ($Runner) { 20000 } else { $TimeoutSeconds * 1000 }
    if (!$peer.WaitForExit($timeout)) { throw 'Desktop opponent timed out.' }
    if ($peer.ExitCode -ne 0) { throw "Desktop opponent exited $($peer.ExitCode). See $Out/opponent.err" }
}
finally {
    if (!$peer.HasExited) { $peer.Kill($true); $peer.WaitForExit() }
    $stdout.Result | Set-Content "$Out/opponent.log" -Encoding utf8NoBOM -NoNewline
    $stderr.Result | Set-Content "$Out/opponent.err" -Encoding utf8NoBOM -NoNewline
    $peer.Dispose()
}
$serverLog = $stdout.Result
$guestLog = if ($Runner) { [IO.File]::ReadAllText("$Out/run/guest.log") } else { $serverLog }
if (!$serverLog.Contains("[RELAY] PASS upgrades=2 rounds=$Rounds")) { throw 'Missing WebSocket handshakes.' }
if ($Runner) {
    $result = Get-Content -LiteralPath "$Out/run/result.json" -Raw | ConvertFrom-Json
    if (!$result.passed -or $result.hostRandomBlocks -lt 1 -or
        !(Select-String -LiteralPath "$Out/audit.log" -Pattern 'SCE modules=.*\blibSceNet\b')) {
        throw 'The PS4 game did not consume the emulator entropy source or import SceNet.'
    }
}
if (!$Rounds) {
    if (!$result.processStarted -or $guestLog -match '\[GUEST\]|\[REPLAY\]' -or
        $serverLog -cnotmatch '\[PLAYER\] track=2 frames=250 left=([1-9]\d*) right=([1-9]\d*) jump=([1-9]\d*)') {
        throw 'Expected a regular PS4 player with three controller actions.'
    }
    [ordered]@{
        host='shadPS4'; relay='127.0.0.1'; webSocketUpgrades=2; track=2; confirmedFrames=250
        left=[int]$Matches[1]; right=[int]$Matches[2]; jump=[int]$Matches[3]
        guestExitCode=$result.guestExitCode; hostExitHex=$result.hostExitHex
        hostRandomBlocks=$result.hostRandomBlocks; opponentExitCode=0
    } | ConvertTo-Json | Tee-Object -FilePath "$Out/online.json"
    return
}
if (!$guestLog.Contains("[GUEST] PASS rounds=$Rounds rematchFrames=50 disconnect=PeerLeft returned=lobby")) {
    throw 'Missing a verified return to the lobby after disconnect.'
}
if ($Runner -and $guestLog -cnotmatch '\[PS4\] audio submitted=[1-9]\d* mixed=[1-9]\d*') {
    throw 'No non-silent audio was mixed.'
}
$hostPoints = [regex]::Matches($serverLog, '\[HOST\] checkpoint (\d+ \d+ [A-F0-9]{8})')
$guestPoints = [regex]::Matches($guestLog, '\[GUEST\] checkpoint (\d+ \d+ [A-F0-9]{8})')
if ($hostPoints.Count -ne 106 * $Rounds + 2 -or $hostPoints.Count -ne $guestPoints.Count) {
    throw "Incomplete checkpoint logs. Host $($hostPoints.Count), guest $($guestPoints.Count)."
}
for ($index = 0; $index -lt $hostPoints.Count; $index++) {
    $value = $hostPoints[$index].Groups[1].Value
    $round = [int][Math]::Floor($index / 106) + 1
    $frame = ($index % 106 + 1) * 25
    if (!$value.StartsWith("$round $frame ") -or $value -cne $guestPoints[$index].Groups[1].Value) {
        throw "Mismatched or out-of-order checkpoint at index $index."
    }
}
$heaps = foreach ($round in 1..$Rounds) {
    if (!$serverLog.Contains("[HOST] finish=2660 hash=239D3D68 wins=$round-0 ") -or
        $guestLog -cnotmatch "\[GUEST\] finish=2660 hash=239D3D68 wins=$round-0 heap=(\d+)") {
        throw "Incomplete or divergent result for round $round."
    }
    [long]$Matches[1]
}
$report = [ordered]@{
    guest = if ($Runner) { 'shadPS4' } else { 'Windows headless' }
    relay='127.0.0.1'; webSocketUpgrades=2; rounds=$Rounds; framesPerRound=2660
    matchedCheckpoints=$hostPoints.Count; finalHash='239D3D68'; score="$Rounds-0"
    rematchFrames=50; disconnect='PeerLeft'; returnedToLobby=$true
    postGcManagedBytes=@($heaps); opponentExitCode=0
}
if ($Runner) {
    $report.hostRandomBlocks = $result.hostRandomBlocks
    $report.guestExitCode = $result.guestExitCode
    $report.hostExitHex = $result.hostExitHex
    $samples = @(Import-Csv -LiteralPath "$Out/run/emulator.csv")
    if ($samples.Count -lt 2) { throw 'Incomplete emulator memory sample.' }
    $report.emulator = [ordered]@{
        samples=$samples.Count
        firstPrivateBytes=[long]$samples[0].privateBytes
        lastPrivateBytes=[long]$samples[-1].privateBytes
        peakPrivateBytes=($samples | ForEach-Object { [long]$_.privateBytes } | Measure-Object -Maximum).Maximum
        peakWorkingSetBytes=($samples | ForEach-Object { [long]$_.workingSetBytes } | Measure-Object -Maximum).Maximum
    }
}
$report | ConvertTo-Json | Tee-Object -FilePath "$Out/online.json"
