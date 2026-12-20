#!/bin/bash
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
out="${1:-"$root/release/mac"}"
out="$(cd "$out" && pwd)"
app="$out/CKYTODO.app"
[[ ! -e "$app/Contents/Resources/NativeSelfTest.js" ]] || { echo "This bundle is for testing only." >&2; exit 1; }
check_bundle() {
  codesign --verify --deep --strict "$1" || return 1
  [[ "$(xcrun lipo -archs "$1/Contents/MacOS/CKYTODO")" == arm64 ]] || {
    echo "Expected an arm64-only CKYTODO executable in $1." >&2
    return 1
  }
}
check_bundle "$app"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
mkdir "$work/distribution"
ditto "$app" "$work/distribution/CKYTODO.app"
ln -s /Applications "$work/distribution/Applications"
dmg=CKYTODO-macOS-arm64.dmg
hdiutil create -quiet -volname CKYTODO -srcfolder "$work/distribution" -format UDZO "$work/$dmg"
hdiutil verify "$work/$dmg"
mkdir "$work/mount"
hdiutil attach -quiet -readonly -nobrowse -mountpoint "$work/mount" "$work/$dmg"
check_mount() {
  check_bundle "$work/mount/CKYTODO.app" &&
  [[ "$(readlink "$work/mount/Applications")" == /Applications ]]
}
status=0
check_mount || status=$?
hdiutil detach -quiet "$work/mount"
[[ "$status" == 0 ]]
mv "$work/$dmg" "$out/$dmg"
(cd "$out" && shasum -a 256 "$dmg" > "$dmg.sha256")
