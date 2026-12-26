#!/usr/bin/env bash
set -euo pipefail

fail() {
    printf '%s\n' "$*" >&2
    exit 1
}

check_mach_o_signatures() {
    local tree=$1 action=$2 entry kind count=0
    local load_commands="$work/load-commands"
    local signature='^[[:space:]]*cmd[[:space:]]+LC_CODE_SIGNATURE[[:space:]]*$'
    find "$tree" -type f -print0 > "$work/regular-files"
    while IFS= read -r -d '' entry; do
        kind=$(LC_ALL=C /usr/bin/file -b "$entry")
        [[ $kind == Mach-O* ]] || continue
        count=$((count + 1))
        xcrun otool -arch all -l "$entry" > "$load_commands"
        if grep -Eq "$signature" "$load_commands"; then
            [[ $action == strip ]] || fail "Unexpected Mach-O signature in $entry"
            /usr/bin/codesign --remove-signature "$entry"
            xcrun otool -arch all -l "$entry" > "$load_commands"
            ! grep -Eq "$signature" "$load_commands" || fail "Could not remove the Mach-O signature from $entry"
        fi
    done < "$work/regular-files"
    [[ $count -gt 0 ]] || fail "No Mach-O files found in $tree"
}

if [[ $# != 2 ]]; then
    fail "Usage: bash scripts/ci/package-apple.sh <ios-arm64|osx-arm64|osx-x64|visionos-arm64|visionossimulator-arm64> <output-directory>"
fi

rid=$1
case "$rid" in
    ios-arm64) platform=iOS; arch=arm64; extension=ipa ;;
    visionos-arm64) platform=visionOS; arch=arm64; extension=ipa; mach_platform=VISIONOS ;;
    visionossimulator-arm64) platform=visionOS; arch=arm64; extension=zip; mach_platform=VISIONOSSIMULATOR ;;
    osx-arm64) platform=macOS; arch=arm64; extension=zip ;;
    osx-x64) platform=macOS; arch=x86_64; extension=zip ;;
    *) fail "Unsupported Apple runtime: $rid" ;;
esac
[[ $(uname -s) == Darwin ]] || fail "Apple publishing requires macOS and the matching version of Xcode."

repo=$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)
mkdir -p "$2"
output=$(cd "$2" && pwd)
work=$(mktemp -d "$output/.flipside-apple.XXXXXXXX")
trap 'rm -rf "$work"' EXIT

cd "$repo"
project="platforms/Flipside.$platform/Flipside.$platform.csproj"
dotnet msbuild "$project" -nologo -p:Configuration=Release "-p:RuntimeIdentifier=$rid" \
    "-p:ArtifactsPath=$work/build" -getProperty:ApplicationId,ApplicationTitle > "$work/app.json"
application_id=$(plutil -extract Properties.ApplicationId raw "$work/app.json")
application_title=$(plutil -extract Properties.ApplicationTitle raw "$work/app.json")
[[ -n $application_id && -n $application_title && $application_title != */* ]] || fail "Invalid application metadata."

name="Flipside-$rid-unsigned.$extension"
archive="$work/$name"
dotnet_command=publish
package_args=(-o "$work/publish")
if [[ $extension == ipa ]]; then
    package_args+=(-p:BuildIpa=true "-p:IpaPackagePath=$archive")
elif [[ $rid == visionossimulator-arm64 ]]; then
    dotnet_command=build
    app="$work/Flipside.visionOS.app"
    package_args=("-p:AppBundleDir=$app")
else
    app="$work/$application_title.app"
    package_args+=(-p:CreatePackage=false "-p:AppBundleDir=$app")
fi

# The Release app projects enable NativeAOT. A command-line PublishAot would also
# enable it on the net10.0 library references, which cannot be published for iOS.
dotnet "$dotnet_command" "$project" \
    -c Release -r "$rid" --artifacts-path "$work/build" \
    -p:EnableCodeSigning=false -p:CodesignRequireProvisioningProfile=false \
    "${package_args[@]}"

if [[ $extension == ipa ]]; then
    [[ -s $archive ]] || fail "The .NET Apple SDK did not create $name."
    /usr/bin/ditto -x -k "$archive" "$work/ipa"
    shopt -s nullglob
    apps=("$work/ipa/Payload/"*.app)
    [[ ${#apps[@]} == 1 ]] || fail "Expected exactly one application in the IPA payload."
    app=${apps[0]}
fi
if [[ $platform == macOS ]]; then
    bundle="$app/Contents"
    executable_dir="$bundle/MacOS"
    assets="$bundle/Resources/wind-assets"
else
    bundle=$app
    executable_dir=$bundle
    assets="$bundle/wind-assets"
fi
if [[ $platform == visionOS ]]; then
    for resource in Assets.car en.lproj/InfoPlist.strings zh.lproj/InfoPlist.strings licenses/dotnet/LICENSE.TXT; do
        [[ -s $app/$resource ]] || fail "Missing visionOS resource: $resource"
    done
fi

plist="$bundle/Info.plist"
[[ -f $plist ]] || fail "Missing application manifest: $plist"
if [[ $platform == iOS ]]; then
    [[ $(plutil -extract CADisableMinimumFrameDurationOnPhone raw -expect bool "$plist") == true ]] ||
        fail "Missing iPhone high refresh rate opt-in in $plist"
fi
[[ $(/usr/libexec/PlistBuddy -c 'Print :CFBundleIdentifier' "$plist") == "$application_id" &&
   $(/usr/libexec/PlistBuddy -c 'Print :CFBundlePackageType' "$plist") == APPL ]] ||
    fail "Unexpected application identity in $plist"
executable=$(/usr/libexec/PlistBuddy -c 'Print :CFBundleExecutable' "$plist")
case "$executable" in ''|.|..|*/*) fail "Invalid bundle executable name: $executable" ;; esac
binary="$executable_dir/$executable"
[[ -f $binary && -x $binary ]] || fail "Missing executable: $binary"

[[ -s $assets/Flipside.catalog && -s $assets/engine.catalog ]] || fail "Missing Wind catalogs in $assets"
shopt -s nullglob
bundles=("$assets/"*.bundle)
[[ ${#bundles[@]} -gt 0 ]] || fail "Missing Wind resource bundles in $assets"

[[ ! -e $bundle/_CodeSignature && ! -e $bundle/embedded.mobileprovision &&
   ! -e $bundle/embedded.provisionprofile ]] || fail "Unexpected bundle signature or provisioning profile."
managed=$(find "$app" -type f \( -name '*.dll' -o -name 'libcoreclr.dylib' -o \
    -name 'libhostfxr.dylib' -o -name 'libhostpolicy.dylib' -o -name 'libmono*.dylib' \) -print)
[[ -z $managed ]] || fail "Unexpected managed runtime files in the NativeAOT bundle: $managed"

[[ $(xcrun lipo -archs "$binary") == "$arch" ]] || fail "Unexpected Mach-O architecture in $binary"
xcrun otool -arch "$arch" -hv "$binary" > "$work/header"
grep -Eq '[[:space:]]EXECUTE([[:space:]]|$)' "$work/header" || fail "Expected a Mach-O executable: $binary"
xcrun otool -arch "$arch" -l "$binary" > "$work/sections"
awk '
    $1 == "sectname" { managed = ($2 == "__managedcode"); text = 0 }
    managed && $1 == "segname" { text = ($2 == "__TEXT") }
    managed && text && $1 == "size" && $2 ~ /^0x0*[1-9a-fA-F]/ { aot = 1 }
    END { exit !aot }
' "$work/sections" || fail "Missing NativeAOT machine code in $binary"

if [[ $extension == ipa ]]; then
    # The visionOS workload produces a fully unsigned IPA. Keep it intact, including Symbols.
    if [[ $platform == iOS ]]; then
        check_mach_o_signatures "$work/ipa" strip
        /usr/bin/ditto -c -k --norsrc "$work/ipa" "$work/repacked.ipa"
        mv -f "$work/repacked.ipa" "$archive"
    fi
    archived_app="Payload/${app##*/}"
else
    if [[ $platform == macOS ]]; then check_mach_o_signatures "$app" strip; fi
    /usr/bin/ditto -c -k --keepParent --sequesterRsrc "$app" "$archive"
    archived_app=${app##*/}
fi

[[ -s $archive ]] || fail "Missing release archive: $archive"
/usr/bin/ditto -x -k "$archive" "$work/verified"
verified_binary="$work/verified/$archived_app/${binary#"$app"/}"
[[ -f $verified_binary && -x $verified_binary ]] || fail "Missing executable or executable permission in $name"
if [[ $platform == visionOS ]]; then
    actual=$(xcrun vtool -show-build "$verified_binary" | awk '$1 == "platform" {print $2}')
    [[ $actual == "$mach_platform" ]] || fail "Expected $mach_platform in $name, got $actual"
fi
check_mach_o_signatures "$work/verified" verify
signing_files=$(find "$work/verified" \( -name _CodeSignature -o -name embedded.mobileprovision -o \
    -name embedded.provisionprofile \) -print)
[[ -z $signing_files ]] || fail "Unexpected bundle signature or provisioning profile in $name: $signing_files"

mv -f "$archive" "$output/$name"
printf '%s\n' "$output/$name"
