#requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('linux-x64', 'linux-arm64', 'linux-riscv64', 'linux-loongarch64',
                 'linux-musl-x64', 'linux-musl-arm64', 'linux-musl-riscv64', 'linux-musl-loongarch64')]
    [string]$RuntimeIdentifier = 'linux-x64'
)

$ErrorActionPreference = 'Stop'
$dist = [IO.Path]::GetFullPath($OutputDirectory)
$work = Join-Path ([IO.Path]::GetTempPath()) ('flipside-linux-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $dist -Force | Out-Null

$player = Join-Path $work "player/Linux/$RuntimeIdentifier"
if ($env:WINDENGINE_SOURCE -and $env:WINDENGINE_FEED) {
    & "$env:WINDENGINE_SOURCE/build/publish-nativeaot.ps1" -Project "$PSScriptRoot/../../platforms/Flipside.Linux/Flipside.Linux.csproj" `
        -Target $RuntimeIdentifier -PackageFeed $env:WINDENGINE_FEED -OutputDirectory $player -ArtifactsPath $work
} else {
    & "$PSScriptRoot/../publish.ps1" Linux -ArtifactsPath $work -RuntimeIdentifier $RuntimeIdentifier -DisableBuildServers
}
if ((Test-Path -LiteralPath (Join-Path $player 'Flipside.dll')) -or
    !(Test-Path -LiteralPath (Join-Path $player 'Game.content') -PathType Leaf)) {
    throw 'Expected a NativeAOT Linux player with Game.content.'
}

@'
from pathlib import Path
import struct
import sys
import tarfile

player, output = map(Path, sys.argv[1:3])
rid = sys.argv[3]
arch = rid.rsplit('-', 1)[-1]
machine, musl_arch, glibc_interpreter = {
    'x64': (62, 'x86_64', '/lib64/ld-linux-x86-64.so.2'),
    'arm64': (183, 'aarch64', '/lib/ld-linux-aarch64.so.1'),
    'riscv64': (243, 'riscv64', '/lib/ld-linux-riscv64-lp64d.so.1'),
    'loongarch64': (258, 'loongarch64', '/lib64/ld-linux-loongarch-lp64d.so.1'),
}[arch]
expected_interpreter = f'/lib/ld-musl-{musl_arch}.so.1' if '-musl-' in rid else glibc_interpreter

with (player / 'Flipside').open('rb') as binary:
    header = binary.read(64)
    if header[:6] != b'\x7fELF\x02\x01' or struct.unpack_from('<H', header, 18)[0] != machine:
        raise SystemExit(f'Expected a 64-bit little-endian ELF executable for {rid}.')
    flags, = struct.unpack_from('<I', header, 48)
    if (arch == 'riscv64' and flags & 0x6 != 0x4) or (arch == 'loongarch64' and flags & 0x7 != 0x3):
        raise SystemExit(f'Expected the LP64D ABI for {rid}.')
    program_offset, = struct.unpack_from('<Q', header, 32)
    entry_size, entry_count = struct.unpack_from('<HH', header, 54)
    interpreter = None
    for i in range(entry_count):
        binary.seek(program_offset + i * entry_size)
        program = binary.read(entry_size)
        if struct.unpack_from('<I', program)[0] == 3:
            offset, = struct.unpack_from('<Q', program, 8)
            size, = struct.unpack_from('<Q', program, 32)
            binary.seek(offset)
            interpreter = binary.read(size).rstrip(b'\0').decode('ascii')
            break
    if interpreter != expected_interpreter:
        raise SystemExit(f'{rid} expected {expected_interpreter}, found {interpreter}.')

# Preserve the executable bit when the release archive is written on Windows.
def set_mode(entry):
    entry.mode = 0o755 if entry.isdir() or entry.name == 'Flipside/Flipside' else 0o644
    return entry

with tarfile.open(output, 'w:gz') as archive:
    archive.add(player, arcname='Flipside', filter=set_mode)
'@ | python - $player (Join-Path $dist "Flipside-$RuntimeIdentifier.tar.gz") $RuntimeIdentifier
if ($LASTEXITCODE) { throw 'Could not create the Linux release archive.' }
