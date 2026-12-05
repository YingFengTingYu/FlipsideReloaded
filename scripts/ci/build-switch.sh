#!/usr/bin/env bash
set -euo pipefail

engine=${1:?Pass the WindEngine source directory.}
output=${2:?Pass the output directory.}
repo=$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)
mkdir -p "$output"
output=$(cd "$output" && pwd)
: "${WindEngineVersion:?Run the WindEngine bootstrap first.}" "${RestoreConfigFile:?}" "${NUGET_PACKAGES:?}"
feed_root=$(dirname "$RestoreConfigFile")
work=$(mktemp -d "${RUNNER_TEMP:-${TMPDIR:-/tmp}}/flipside-libnx.XXXXXXXX")
trap 'rm -rf -- "$work"' EXIT
lock="$engine/tools/WindEngine.Publish/toolchains.json"
repository=$(jq -er .libnxRuntime.repository "$lock")
revision=$(jq -er .libnxRuntime.commit "$lock")
[[ $revision =~ ^[0-9a-f]{40}$ ]]
runtime="$work/runtime"
git init -q "$runtime"
git -C "$runtime" fetch --depth 1 --no-tags "$repository.git" "$revision"
git -C "$runtime" checkout --detach "$revision"

managed_dockerfile="$runtime/ports/libnx/Dockerfile.managed"
base_image=$(awk '$1 == "FROM" && $2 ~ /^nativeaot-libnx-build:/ { print $2 }' "$managed_dockerfile")
[[ $base_image =~ ^nativeaot-libnx-build:([0-9]+\.[0-9]+\.[0-9]+)$ ]]
runtime_version=${BASH_REMATCH[1]}
docker build --tag "$base_image" "$runtime/ports/libnx"
# WindEngine.Pack runs on .NET 10 even when the game is built with the .NET 11 SDK.
{
    cat "$managed_dockerfile"
    printf '\nCOPY --from=mcr.microsoft.com/dotnet/runtime:10.0.15 /usr/share/dotnet/shared/Microsoft.NETCore.App/ /opt/dotnet/shared/Microsoft.NETCore.App/\n'
} | docker build --tag flipside-libnx --file - \
    --build-arg "DOTNET_SDK_IMAGE=mcr.microsoft.com/dotnet/sdk:$(dotnet --version)" "$runtime/ports/libnx"
docker run --rm --user "$(id -u):$(id -g)" --env HOME=/tmp \
    --env WindEngineVersion --env RestoreConfigFile --env NUGET_PACKAGES \
    --volume "$runtime:/runtime" --volume "$repo:$repo" --volume "$feed_root:$feed_root" \
    flipside-libnx bash -ec '
    bash ports/libnx/build-runtime.sh
    bash ports/libnx/build-host-jit.sh
    bash ports/libnx/generate-interop-list.sh
    cd "$1"
    dotnet msbuild platforms/Flipside.Switch/Flipside.Switch.csproj -restore -t:WindSwitchPackage \
        -p:Configuration=Release -p:WindSwitchPublish=true -p:WindSwitchPackageFormat=Nro \
        -p:RuntimeIdentifier=linux-arm64 -p:PublishAot=true "-p:RuntimeFrameworkVersion=$2" \
        -p:InvariantGlobalization=true -p:LibnxRuntimeRoot=/runtime -p:WindSwitchOutput=/runtime/player \
        -p:ArtifactsPath=/runtime/game-build
' _ "$repo" "$runtime_version"

nro="$runtime/player/application.nro"
python3 - "$nro" <<'PY'
import struct
import sys
from pathlib import Path

path = Path(sys.argv[1])
with path.open('rb') as nro:
    nro.seek(16)
    if nro.read(4) != b'NRO0':
        raise SystemExit('Invalid Switch NRO header.')
    nro.seek(24)
    asset_offset, = struct.unpack('<I', nro.read(4))
    nro.seek(asset_offset)
    if nro.read(4) != b'ASET':
        raise SystemExit('The Switch NRO has no asset section.')
    nro.seek(asset_offset + 40)
    romfs_offset, romfs_size = struct.unpack('<QQ', nro.read(16))
    if not romfs_offset or not romfs_size or asset_offset + romfs_offset + romfs_size > path.stat().st_size:
        raise SystemExit('The Switch NRO has no valid embedded RomFS.')
PY
cp -- "$nro" "$output/Flipside-switch-arm64.nro"
