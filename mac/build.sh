#!/bin/bash
# Build a standalone universal application with Apple's SDK and system frameworks.
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
out="${1:-"$root/release/mac"}"
mkdir -p "$out"
out="$(cd "$out" && pwd)"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
app="$work/CKYTODO.app"
contents="$app/Contents"
mkdir -p "$contents/MacOS" "$contents/Resources/web" "$work/CKYTODO.iconset"
cp "$root/mac/Info.plist" "$contents/Info.plist"
cp "$root/mac/web/"* "$contents/Resources/web/"
cp "$root/third_party/Unicode-LICENSE.txt" "$contents/Resources/"
cp "$root/assets/CKYTODO.png" "$contents/Resources/web/icon.png"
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
for arch in arm64 x86_64; do
  xcrun swiftc -swift-version 5 -O -sdk "$sdk" -target "$arch-apple-macosx13.0" \
    -import-objc-header "$root/mac/native/ArchiveRead.h" -larchive \
    "$root"/mac/native/*.swift -o "$work/CKYTODO-$arch"
done
xcrun lipo -create "$work/CKYTODO-arm64" "$work/CKYTODO-x86_64" -output "$contents/MacOS/CKYTODO"
xcrun lipo "$contents/MacOS/CKYTODO" -verify_arch arm64 x86_64
codesign --force --options runtime --sign "${CKY_SIGN_IDENTITY:--}" "$app"
codesign --verify --strict --deep "$app"
# ditto replaces individual files in an existing bundle. Always publish a fresh bundle.
if [[ -e "$out/CKYTODO.app" ]]; then mv "$out/CKYTODO.app" "$work/previous.app"; fi
ditto "$app" "$out/CKYTODO.app"
printf 'Built %s\n' "$out/CKYTODO.app"
