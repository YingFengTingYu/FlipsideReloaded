#!/usr/bin/env bash
set -euo pipefail

root=${1:?Pass an absolute path for a new visionOS CLI}
[[ $(uname -sm) == 'Darwin arm64' && $root == /* && ! -e $root ]] || {
    echo "Use an Apple Silicon Mac and a new absolute CLI path." >&2
    exit 1
}
xcodebuild -version
for sdk in xros xrsimulator; do
    version=$(xcrun --sdk "$sdk" --show-sdk-version)
    echo "$sdk SDK $version"
    [[ $version == 27.3 ]] || { echo "Select Xcode 27.3 with visionOS support." >&2; exit 1; }
done

work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
cd "$work"
version=27.3.295
release="https://github.com/YingFengTingYu/NativeAOT_Apple/releases/download/visionos-$version-preview.1"
archive="NativeAOT.visionOS.Macios.Sdk.net11.0-$version-osx-arm64.zip"
curl -fsSL --retry 3 --retry-all-errors --proto '=https' --proto-redir '=https' "$release/$archive" -o "$archive"
echo "187c90e65058c854c226eeaae48540d6126ac13ad0993d497e1eb693578952b9  $archive" | shasum -a 256 -c -
unzip -q "$archive"
python3 visionos-macios/bootstrap.py --output "$root"
source "$root/activate.sh"
dotnet workload install visionos --source "$VISIONOS_WORKLOAD_FEED" --skip-manifest-update
dotnet workload list
if [[ -n ${GITHUB_ENV:-} ]]; then
    echo "$root" >> "$GITHUB_PATH"
    printf '%s\n' "DOTNET_ROOT=$root" "DOTNET_ROOT_ARM64=$root" "DOTNET_CLI_HOME=$DOTNET_CLI_HOME" >> "$GITHUB_ENV"
fi
