#!/bin/bash
# Build a standalone universal application with Apple's SDK and system frameworks.
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
test_build=false
if [[ "${1:-}" == --self-test-build ]]; then
  test_build=true
  shift
  [[ $# -eq 1 ]] || { echo "A separate test output directory is required." >&2; exit 1; }
fi
out="${1:-"$root/release/mac"}"
mkdir -p "$out"
out="$(cd "$out" && pwd)"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
app="$work/CKYTODO.app"
contents="$app/Contents"
mkdir -p "$contents/MacOS" "$contents/Resources/web/fonts" "$work/CKYTODO.iconset"
cp "$root/mac/Info.plist" "$contents/Info.plist"
cp "$root/mac/web/"*.{css,html,js,svg} "$contents/Resources/web/"
cp "$root/third_party/fonts/SpaceGrotesk-"{Regular,Medium,SemiBold,Bold}.ttf \
   "$root/third_party/fonts/SpaceMono-"{Regular,Bold}.ttf "$contents/Resources/web/fonts/"
cp "$root/third_party/fonts/"{SpaceGrotesk,SpaceMono}-OFL.txt "$contents/Resources/"
cp "$root/third_party/Unicode-LICENSE.txt" "$contents/Resources/"
cp "$root/assets/CKYTODO.png" "$contents/Resources/web/icon.png"
cp "$root/assets/voice-prompt.txt" "$contents/Resources/"
cp "$root/assets/accounts.json" "$contents/Resources/"
for size in 16 32 128 256 512; do
  for scale in 1 2; do
    name="icon_${size}x${size}"
    if [[ "$scale" == 2 ]]; then name+="@2x"; fi
    sips -z "$((size * scale))" "$((size * scale))" "$root/assets/CKYTODO.png" \
      --out "$work/CKYTODO.iconset/$name.png" >/dev/null
  done
done
iconutil -c icns "$work/CKYTODO.iconset" -o "$contents/Resources/CKYTODO.icns"
sdk="$(xcrun --sdk macosx --show-sdk-path)"
arches=(arm64 x86_64)
flags=(-swift-version 5 -O)
if [[ "$test_build" == true ]]; then
  [[ "$out" != "$root/release/mac" ]] || { echo "Use a separate test output directory." >&2; exit 1; }
  flags+=(-D CKY_SELF_TEST)
  arches=("$(uname -m)")
  cp "$root/mac/tests/smoke.js" "$contents/Resources/NativeSelfTest.js"
fi
slices=()
for arch in "${arches[@]}"; do
  xcrun swiftc "${flags[@]}" -sdk "$sdk" -target "$arch-apple-macosx13.0" \
    -import-objc-header "$root/mac/native/ArchiveRead.h" -larchive \
    "$root"/mac/native/*.swift -o "$work/CKYTODO-$arch"
  slices+=("$work/CKYTODO-$arch")
done
if [[ "$test_build" == true ]]; then
  cp "${slices[0]}" "$contents/MacOS/CKYTODO"
else
  xcrun lipo -create "${slices[@]}" -output "$contents/MacOS/CKYTODO"
fi
xcrun lipo "$contents/MacOS/CKYTODO" -verify_arch "${arches[@]}"
codesign --force --options runtime --entitlements "$root/mac/CKYTODO.entitlements" --sign "${CKY_SIGN_IDENTITY:--}" "$app"
codesign --verify --strict --deep "$app"
# ditto replaces individual files in an existing bundle. Always publish a fresh bundle.
if [[ -e "$out/CKYTODO.app" ]]; then mv "$out/CKYTODO.app" "$work/previous.app"; fi
ditto "$app" "$out/CKYTODO.app"
printf 'Built %s\n' "$out/CKYTODO.app"
