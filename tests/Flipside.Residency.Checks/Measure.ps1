param(
    [Parameter(Mandatory)][string]$Probe,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [switch]$VerifyReleased
)

$ErrorActionPreference = 'Stop'
$probePath = (Resolve-Path -LiteralPath $Probe).Path
$output = (New-Item -ItemType Directory -Path $OutputDirectory -Force).FullName
$stagePath = Join-Path $output 'stages.log'
$driverPath = Join-Path $output 'wddm.jsonl'
$arguments = '"' + $probePath + '"'
if ($VerifyReleased) {
    $arguments += ' --verify-released'
}
$memoryClass = 'Win32_PerfFormattedData_GPUPerformanceCounters_GPUProcessMemory'
$counterAvailable = $null -ne (Get-CimClass -ClassName $memoryClass -ErrorAction SilentlyContinue)
# Probe and counters run in separate processes so collecting WMI data cannot stop the renderer.
$process = Start-Process -FilePath (Get-Command dotnet).Source -ArgumentList $arguments -WindowStyle Hidden -PassThru `
    -RedirectStandardOutput $stagePath -RedirectStandardError (Join-Path $output 'stderr.log')
$prefix = "pid_$($process.Id)_"
try {
    $rows = [Collections.Generic.List[object]]::new()
    while (-not $process.HasExited) {
        if ($counterAvailable) {
            $timestamp = [DateTimeOffset]::UtcNow.ToString('O')
            foreach ($sample in (Get-CimInstance -ClassName $memoryClass -Filter "Name LIKE '$prefix%'" -ErrorAction SilentlyContinue)) {
                $rows.Add([pscustomobject]@{
                    Utc = $timestamp
                    Adapter = $sample.Name
                    DedicatedBytes = $sample.DedicatedUsage
                    SharedBytes = $sample.SharedUsage
                    LocalBytes = $sample.LocalUsage
                    NonLocalBytes = $sample.NonLocalUsage
                    TotalCommittedBytes = $sample.TotalCommitted
                })
            }
        }
        Start-Sleep -Milliseconds 400
        $process.Refresh()
    }
    $rows | ForEach-Object { $_ | ConvertTo-Json -Compress } | Set-Content -LiteralPath $driverPath
    Get-Content -LiteralPath $stagePath
    if ($process.ExitCode -ne 0) {
        Get-Content -LiteralPath (Join-Path $output 'stderr.log')
        throw "Residency probe exited with code $($process.ExitCode)."
    }
}
finally {
    $process.Dispose()
}
