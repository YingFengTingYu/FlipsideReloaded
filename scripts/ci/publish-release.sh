#!/usr/bin/env bash
set -euo pipefail

: "${GH_REPO:?}" "${GITHUB_REF_NAME:?}" "${GITHUB_REF_TYPE:?}"
[[ $GITHUB_REF_TYPE == tag && $GITHUB_REF_NAME == v* ]] || { echo "Expected a v* version tag." >&2; exit 1; }
cd "${1:?Pass the directory containing the platform packages.}"
tag=$GITHUB_REF_NAME
packages=(
  Flipside-win-x64.zip
  Flipside-win-legacy.zip
  Flipside-wp7.xap
  Flipside-vita-arm.vpk
  Flipside-ps4-x64.pkg
  Flipside-linux-x64.tar.gz
  Flipside-linux-arm64.tar.gz
  Flipside-linux-riscv64.tar.gz
  Flipside-linux-loongarch64.tar.gz
  Flipside-linux-musl-x64.tar.gz
  Flipside-linux-musl-arm64.tar.gz
  Flipside-linux-musl-riscv64.tar.gz
  Flipside-linux-musl-loongarch64.tar.gz
  Flipside-switch-arm64.nro
  Flipside-android-arm64.apk
  Flipside-ios-arm64-unsigned.ipa
  Flipside-ioslegacy-universal-unsigned.ipa
  Flipside-osx-arm64-unsigned.zip
  Flipside-visionos-arm64-unsigned.ipa
  Flipside-visionossimulator-arm64-unsigned.zip
  Flipside-OpenHarmony-arm64-unsigned.hap
)
for file in "${packages[@]}"; do
  [[ -s $file ]] || { echo "Missing package: $file" >&2; exit 1; }
done
sha256sum "${packages[@]}" > SHA256SUMS
files=("${packages[@]}" SHA256SUMS)

if draft=$(gh release view "$tag" --json isDraft --jq '.isDraft'); then
  if [[ $draft == false ]]; then
    # Published assets may be immutable. Only resume an already-complete release.
    listed=$(gh release view "$tag" --json assets --jq '.assets[].name')
    for file in "${files[@]}"; do
      grep -Fxq "$file" <<< "$listed" || { echo "Published release $tag is missing $file." >&2; exit 1; }
    done
    exit 0
  fi
else
  flags=(--draft --verify-tag --generate-notes --title "$tag")
  if [[ $tag == *-* ]]; then flags+=(--prerelease); fi
  gh release create "$tag" "${flags[@]}"
fi
# Upload to the draft first. A failed upload can be retried before the release goes public.
gh release upload "$tag" "${files[@]}" --clobber
gh release edit "$tag" --draft=false
