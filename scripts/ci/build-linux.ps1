#requires -Version 7.2
[CmdletBinding()]
param([Parameter(Mandatory)][string]$OutputDirectory)

$ErrorActionPreference = 'Stop'
$dist = [IO.Path]::GetFullPath($OutputDirectory)
$work = Join-Path ([IO.Path]::GetTempPath()) ('flipside-linux-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $dist -Force | Out-Null

& "$PSScriptRoot/../publish.ps1" Linux -ArtifactsPath $work -RuntimeIdentifier linux-x64
$player = Join-Path $work 'player/Linux/linux-x64'
$reader = [IO.BinaryReader]::new([IO.File]::OpenRead((Join-Path $player 'Flipside')))
try {
    if ($reader.ReadUInt32() -ne 0x464c457f -or $reader.ReadByte() -ne 2 -or $reader.ReadByte() -ne 1) {
        throw 'Expected a 64-bit little-endian Linux ELF executable.'
    }
    $reader.BaseStream.Position = 18
    if ($reader.ReadUInt16() -ne 62) { throw 'Expected an x86-64 ELF executable.' }
} finally { $reader.Dispose() }
if ((Test-Path -LiteralPath (Join-Path $player 'Flipside.dll')) -or
    !(Test-Path -LiteralPath (Join-Path $player 'Game.content') -PathType Leaf)) {
    throw 'Expected a NativeAOT Linux player with Game.content.'
}

# Preserve the executable bit when the release archive is written on Windows.
@'
from pathlib import Path
import sys
import tarfile

def set_mode(entry):
    entry.mode = 0o755 if entry.isdir() or entry.name == 'Flipside/Flipside' else 0o644
    return entry

with tarfile.open(sys.argv[2], 'w:gz') as archive:
    archive.add(Path(sys.argv[1]), arcname='Flipside', filter=set_mode)
'@ | python - $player (Join-Path $dist 'Flipside-linux-x64.tar.gz')
if ($LASTEXITCODE) { throw 'Could not create the Linux release archive.' }
