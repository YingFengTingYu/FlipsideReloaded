#requires -Version 7
param(
    [string]$Directory = "$PSScriptRoot/../../artifacts/libnx/device/device-logs",
    [ValidateSet('720p','1080p')][string]$ExpectedOutput
)
$ErrorActionPreference = 'Stop'
function Test-FlipsideSession([string]$Backend, [string]$Name) {
    $logFile = Join-Path $Directory "$Name/replay.log"
    if (!(Test-Path -LiteralPath $logFile)) { throw "No replay log at $logFile" }
    $text = Get-Content -LiteralPath $logFile -Raw -Encoding utf8
    # The device appends checkpoints across launches. Never combine partial sessions.
    $start = [regex]::Matches($text, '(?m)^\d+ms BEGIN ')
    if (!$start.Count) { throw 'Missing launch marker' }
    $session = $text.Substring($start[-1].Index)
    $driver = "driver=${Backend}GraphicsDriver requestedEffects=True"
    if ($ExpectedOutput -eq '720p') { $driver += ' output=1280x720' }
    if ($ExpectedOutput -eq '1080p') { $driver += ' output=1920x1080' }
    $expected = @(
        "BEGIN backend=$Backend gpuEffects=requested seed=37 track=1 players=2",
        'host.ready', $driver,
        'draw=mtv ', 'draw=nitrome ', 'draw=title ', 'draw=mode ', 'draw=double ',
        'tick=0 ', 'draw=race ', 'tick=2500 ', 'draw=p1win ',
        'finish=2660 winner=0 score=1331 checksum=239D3D68', '[REPLAY] effects ',
        'draw=title ', 'PASS returned to title', 'host.disposed'
    )
    if ($session -match '(?m)^\d+ms ERROR (.*)$') { throw $Matches[1] }
    $pos = 0
    foreach ($marker in $expected) {
        $found = $session.IndexOf($marker, $pos, [StringComparison]::OrdinalIgnoreCase)
        if ($found -lt 0) { throw "Missing $marker. Last line: $(($session.Trim() -split '\n')[-1])" }
        $pos = $found + $marker.Length
    }
    if ($session -notmatch 'effects gpu=True panes=(\d+) glow=(\d+) lighten=(\d+) fallback=(\d+)') {
        throw 'The GPU effects were unavailable.'
    }
    $panes, $glow, $lighten, $fallback = 1..4 | ForEach-Object { [int]$Matches[$_] }
    if (!$panes -or !$glow -or !$lighten) { throw 'Missing GPU passes during the race.' }
    [pscustomobject]@{
        Backend=$Backend; Race='Pass'; Checksum='239D3D68'; Panes=$panes
        Glow=$glow; Lighten=$lighten; Fallback=$fallback; Log=$logFile
    }
}
$failed = 0
foreach ($b in 'OpenGL','Deko3d') {
    $name = if ($b -eq 'OpenGL') { 'Flipside-GL-FX' } else { 'Flipside-DK-FX' }
    try { Test-FlipsideSession $b $name }
    catch { $failed++; Write-Warning "$b - $($_.Exception.Message)" }
}
if ($failed) { throw "$failed backend(s) did not complete all checks." }
