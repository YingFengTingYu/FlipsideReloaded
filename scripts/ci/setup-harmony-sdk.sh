#!/usr/bin/env bash
set -euo pipefail

die() { printf '%s\n' "$*" >&2; exit 1; }

if [[ $# != 1 ]]; then
    die "Usage: $0 INSTALLATION_DIRECTORY (optional FLIPSIDE_DEVECO_ARCHIVE and FLIPSIDE_DEVECO_SHA256 override)"
fi
[[ $(uname -s) == Linux && $(uname -m) == x86_64 ]] || die "This setup requires Linux x86_64."

source_archive=${FLIPSIDE_DEVECO_ARCHIVE:-}
expected_sha=${FLIPSIDE_DEVECO_SHA256:-}
expected_sha=${expected_sha,,}
if [[ -n $source_archive || -n $expected_sha ]]; then
    [[ -n $source_archive && $expected_sha =~ ^[0-9a-f]{64}$ ]] ||
        die "Set FLIPSIDE_DEVECO_ARCHIVE and its trusted SHA-256 together."
else
    # ErBWs repackages the vendor CLI. These checksums pin the mirror bytes, independent of the publisher's signing.
    expected_sha=0cbdf7ac5c1be1e42694d448ffaee0c0be0ba9a948197e2bc5b61ca5bdc481f2
fi

java=${JAVA_HOME:+$JAVA_HOME/bin/}java
java_version=$("$java" -version 2>&1) || die "Install JDK 21 and make java available through JAVA_HOME or PATH."
if [[ ! $java_version =~ version[[:space:]]+\"([0-9]+) || ${BASH_REMATCH[1]} -lt 21 ]]; then
    die "The HarmonyOS API 26 command-line tools require JDK 21 or later."
fi

installation=$(mkdir -p -- "$1" && realpath -- "$1")
deveco_root=$installation/command-line-tools

validate_tools() {
    local root=$1 sdk=$1/sdk/default
    local native=$1/sdk/default/openharmony/native
    [[ -x $root/tool/node/bin/node && -x $root/bin/hvigorw && -x $root/bin/ohpm &&
        -f $root/hvigor/bin/hvigorw.js && -x $native/llvm/bin/clang && -d $native/sysroot &&
        -d $sdk/openharmony/ets && -d $sdk/openharmony/toolchains && -d $sdk/hms/ets ]] ||
        die "The archive must contain the complete Linux HarmonyOS CLI, including Hvigor, ohpm, Node, and both OpenHarmony and HMS SDK components."
    python3 - "$sdk/sdk-pkg.json" <<'PY'
import json
import pathlib
import re
import sys

metadata = json.loads(pathlib.Path(sys.argv[1]).read_text(encoding="utf-8-sig"))
api = str(metadata["data"]["apiVersion"])
if not re.fullmatch(r"26(?:\.\d+){0,2}", api):
    sys.exit(f"Expected HarmonyOS API 26, found {api}.")
print(f"Verified HarmonyOS API {api} SDK ({metadata['data'].get('version', 'unknown version')}).")
PY
}

download() {
    curl --fail --silent --show-error --location --proto '=https' --proto-redir '=https' \
        --retry 3 --retry-all-errors --retry-delay 2 --connect-timeout 30 --speed-time 90 --speed-limit 16384 \
        --output "$2" -- "$1"
}

verify_sha() {
    local expected=$1 actual
    actual=$(sha256sum -- "$2")
    [[ ${actual:0:64} == "$expected" ]] || die "CLI archive failed SHA-256 verification."
}

if [[ -e $deveco_root ]]; then
    [[ -f $deveco_root/.flipside-deveco-sha256 &&
        $(cat "$deveco_root/.flipside-deveco-sha256") == "$expected_sha" ]] ||
        die "The installation directory already contains a different CLI. Use a new directory."
    validate_tools "$deveco_root"
else
    stage=$(mktemp -d "$installation/.deveco.XXXXXXXX")
    trap 'rm -rf -- "$stage"' EXIT
    mkdir -- "$stage/extracted"
    if [[ -z $source_archive ]]; then
        mirror=https://github.com/ErBWs/ohos-sdk/releases/download/26.0.0.821/ohos-sdk-linux-amd64.tar.gz
        printf '%s\n' 'Downloading HarmonyOS 26.0.0.821 CLI from the pinned ErBWs mirror (1/2).'
        download "$mirror.aa" "$stage/cli.aa"
        verify_sha 4321eb328558169e9531594139910a42b1c88057fb09f852be85ff2487e6adbc "$stage/cli.aa"
        printf '%s\n' 'Downloading HarmonyOS 26.0.0.821 CLI from the pinned ErBWs mirror (2/2).'
        download "$mirror.ab" "$stage/cli.ab"
        verify_sha 26e9ae251e761fbc9ec4e7ad780b5b291130e7824af2324167530941e11ad592 "$stage/cli.ab"
        combined=$(cat -- "$stage/cli.aa" "$stage/cli.ab" | sha256sum)
        [[ ${combined:0:64} == "$expected_sha" ]] || die "Combined CLI archive failed SHA-256 verification."
        cat -- "$stage/cli.aa" "$stage/cli.ab" |
            tar --extract --gzip --no-same-owner --file - --directory "$stage/extracted"
    else
        if [[ $source_archive == https://* ]]; then
            archive=$stage/command-line-tools.archive
            download "$source_archive" "$archive"
        else
            archive=$(realpath -- "$source_archive")
            [[ -f $archive ]] || die "The CLI archive does not exist: $archive"
        fi
        verify_sha "$expected_sha" "$archive"
        if python3 -c 'import sys, zipfile; sys.exit(not zipfile.is_zipfile(sys.argv[1]))' "$archive"; then
            unzip -q "$archive" -d "$stage/extracted"
        else
            tar --extract --no-same-owner --file "$archive" --directory "$stage/extracted"
        fi
    fi
    unpacked=$stage/extracted/command-line-tools
    if [[ ! -d $unpacked ]]; then unpacked=$stage/extracted; fi
    validate_tools "$unpacked"
    printf '%s\n' "$expected_sha" > "$unpacked/.flipside-deveco-sha256"
    mv -- "$unpacked" "$deveco_root"
fi

printf 'Bundled Node.js %s\n' "$("$deveco_root/tool/node/bin/node" --version)"
if [[ -n ${GITHUB_ENV:-} ]]; then
    {
        printf 'DEVECO_TOOLCHAIN_ROOT=%s\n' "$deveco_root"
        printf 'DEVECO_SDK_HOME=%s/sdk\n' "$deveco_root"
        printf 'OHOS_NDK_HOME=%s/sdk/default/openharmony/native\n' "$deveco_root"
        printf 'HVIGOR_JS=%s/hvigor/bin/hvigorw.js\n' "$deveco_root"
    } >> "$GITHUB_ENV"
fi
if [[ -n ${GITHUB_PATH:-} ]]; then
    printf '%s/bin\n%s/tool/node/bin\n' "$deveco_root" "$deveco_root" >> "$GITHUB_PATH"
fi
printf 'DEVECO_TOOLCHAIN_ROOT=%s\n' "$deveco_root"
