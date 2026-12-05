#!/usr/bin/env bash
set -euo pipefail

if [[ $# -ne 1 ]]; then
    echo "Usage: bash scripts/ci/build-harmony.sh <output-directory>" >&2
    exit 2
fi

repo=$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)
mkdir -p "$1"
dist=$(cd "$1" && pwd)
work=$(mktemp -d "${RUNNER_TEMP:-${TMPDIR:-/tmp}}/flipside-harmony.XXXXXXXX")
trap 'rm -rf -- "$work"' EXIT

: "${DEVECO_TOOLCHAIN_ROOT:?Run scripts/ci/setup-harmony-sdk.sh or set DEVECO_TOOLCHAIN_ROOT to the extracted CLI tools}"
export DEVECO_SDK_HOME="${DEVECO_SDK_HOME:-$DEVECO_TOOLCHAIN_ROOT/sdk}"
ndk="${OHOS_NDK_HOME:-$DEVECO_SDK_HOME/default/openharmony/native}"
export PATH="$DEVECO_TOOLCHAIN_ROOT/tool/node/bin:$DEVECO_TOOLCHAIN_ROOT/bin:$ndk/llvm/bin:$PATH"
if [[ ! -x "$ndk/llvm/bin/clang" || ! -d "$ndk/sysroot" ]]; then
    echo "OpenHarmony NDK clang or sysroot missing in $ndk" >&2
    exit 1
fi

# The stock Linux SDK uses the supported .NET API and runs the ILCompiler host tools.
# Use the OpenHarmony fork for target runtime and compiler packs only.
runtime_release=https://github.com/springmin/runtime-ohos/releases/download/v11.0.1-ohos
aot_release=https://github.com/springmin/sdk-ohos/releases/download/aot-packs-11.0.1
feed="$work/feed"
cache="${FLIPSIDE_HARMONY_DOTNET_FEED:-$work/downloads}"
mkdir -p "$feed" "$cache"
cache=$(cd "$cache" && pwd)
get_pack() {
    local base=$1 name=$2 digest=$3
    if [[ ! -f "$cache/$name" ]]; then
        curl --fail --silent --show-error --location --retry 3 --connect-timeout 30 \
             --output "$work/$name" "$base/$name"
        (cd "$work" && printf '%s  %s\n' "$digest" "$name" | sha256sum --check --status)
        mv -- "$work/$name" "$cache/$name"
    fi
    if ! (cd "$cache" && printf '%s  %s\n' "$digest" "$name" | sha256sum --check --status); then
        echo "Checksum mismatch for $cache/$name" >&2
        exit 1
    fi
    ln -s -- "$cache/$name" "$feed/$name"
}
get_pack "$aot_release" Microsoft.DotNet.ILCompiler.11.0.1.nupkg 7fae2f9eb35ec3d0b74cf86fe029d793ad5e18e6b476c7e979fceb09328cf340
get_pack "$aot_release" Microsoft.NET.ILLink.Tasks.11.0.0-rtm.26472.124.nupkg 9df0c53dbda5feb4f8df06fe0a8fe66fa5c3db7d021e6b3fa5c079d601630e0e
get_pack "$aot_release" Microsoft.NETCore.App.Runtime.NativeAOT.openharmony-arm64.11.0.1.nupkg 44a39c9063a1c372195483d0551d7f5ccee7ca19b8cf0df4468ed09e238d5f2f
get_pack "$aot_release" runtime.linux-x64.Microsoft.DotNet.ILCompiler.11.0.1.nupkg f8292e53c30542fff29666edbd09700edd1b5868269ed324878d2aaf3af09000
get_pack "$aot_release" runtime.openharmony-arm64.Microsoft.DotNet.ILCompiler.11.0.1.nupkg b889aa97a8a49e8bdd8e7419b4980f2fa0769ed4d1bd87c5ca08ad601cc62340
get_pack "$runtime_release" Microsoft.NETCore.App.Host.openharmony-arm64.11.0.1.nupkg 1f1759358e4fff79f663762b05a7ff50263fd019afd6e7da704bbaa4621c1fd4
get_pack "$runtime_release" Microsoft.NETCore.App.Runtime.openharmony-arm64.11.0.1.nupkg a17283e0dbead4fe5b722a97fc307d2c48133d771d92870c7d4b204ed304e960

cd "$repo"
sdk_version=$(dotnet --version)
if [[ "$sdk_version" != 11.0.* ]]; then
    echo "The OpenHarmony build requires a .NET 11 SDK (found $sdk_version)." >&2
    exit 1
fi
sdk_path="$(dirname "$(readlink -f "$(command -v dotnet)")")/sdk/$sdk_version"
python3 - "${RestoreConfigFile:-$repo/NuGet.Config}" "$work" "$feed" "$sdk_path" <<'PYTHON'
import json
from pathlib import Path
import re
import sys
import xml.etree.ElementTree as ET

base, work, feed, sdk = map(Path, sys.argv[1:])
graph = json.loads((sdk / "PortableRuntimeIdentifierGraph.json").read_text())
graph["runtimes"].setdefault("openharmony-arm64", {"#import": ["unix-arm64"]})
(work / "runtime-graph.json").write_text(json.dumps(graph))

config = ET.parse(base)
sources = config.find("packageSources")
for source in sources.findall("add"):
    value = source.attrib["value"]
    if not re.match(r"[a-z]+://", value):
        source.set("value", str((base.parent / value).resolve()))
key = "OpenHarmony NativeAOT"
ET.SubElement(sources, "add", key=key, value=str(feed))
mappings = config.find("packageSourceMapping")
if mappings is not None:
    mapping = ET.SubElement(mappings, "packageSource", key=key)
    for package in sorted(feed.glob("*.nupkg")):
        package_id = re.split(r"\.11\.0\.\d+(?:-[a-z0-9.]+)?\.nupkg$", package.name)[0]
        ET.SubElement(mapping, "package", pattern=package_id)
config.write(work / "NuGet.Config", encoding="utf-8", xml_declaration=True)
PYTHON

project="$repo/platforms/Flipside.OpenHarmony"
publish="$work/publish"
stage="$work/Harmony"
dotnet publish "$project/Flipside.OpenHarmony.csproj" -c Release --artifacts-path "$work/artifacts" \
    --output "$publish" -p:FlipsideOpenHarmonyCi=true "-p:RestoreConfigFile=$work/NuGet.Config" \
    "-p:RuntimeIdentifierGraphPath=$work/runtime-graph.json" \
    "-p:SysRoot=$ndk/sysroot" "-p:CppCompilerAndLinker=$ndk/llvm/bin/clang++"

cp -R -- "$project/Harmony" "$stage"
shopt -s nullglob
extra_libraries=()
for library in "$publish"/*.so.[0-9]*; do
    extra_libraries+=(--library "$library")
done
node "$publish/wind/native/stage-hap.mjs" --project "$stage" --publish "$publish" --abi arm64-v8a \
    --without-core-speech "${extra_libraries[@]}"

(
    cd "$stage"
    git apply --no-index --ignore-space-change "$repo/scripts/ci/build-harmony-host.patch"
    ohpm install
    hvigorw --no-daemon --mode module -p product=default -p module=entry@default -p buildMode=release assembleHap
)
hap="$stage/entry/build/default/outputs/default/entry-default-unsigned.hap"
python3 "$repo/scripts/ci/build-harmony-verify.py" "$hap" "$stage"
cp -- "$hap" "$dist/Flipside-OpenHarmony-arm64-unsigned.hap"
