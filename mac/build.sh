#!/bin/bash
# Builds build/Meshmesh.app (universal: Apple silicon + Intel) and build/Meshmesh-mac.zip.
# Needs Xcode command line tools. Optional: MAC_SIGN_IDENTITY to sign with a certificate.
set -euo pipefail
cd "$(dirname "$0")"
VERSION="$(grep -m1 'let appVersion' Sources/main.swift | sed -E 's/.*"(.*)".*/\1/')"
rm -rf build && mkdir -p build
for arch in arm64 x86_64; do
  swiftc -O -target "$arch-apple-macos11.0" -o "build/Meshmesh-$arch" Sources/*.swift
done
lipo -create -output build/Meshmesh build/Meshmesh-arm64 build/Meshmesh-x86_64
APP=build/Meshmesh.app
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp build/Meshmesh "$APP/Contents/MacOS/Meshmesh"
cp icon.icns "$APP/Contents/Resources/AppIcon.icns"
sed "s/__VERSION__/$VERSION/g" Info.plist > "$APP/Contents/Info.plist"
if [ -n "${MAC_SIGN_IDENTITY:-}" ] && codesign --force --sign "$MAC_SIGN_IDENTITY" ${MAC_KEYCHAIN:+--keychain "$MAC_KEYCHAIN"} "$APP"; then
  echo "Signed with certificate"
else
  codesign --force --sign - "$APP"
  echo "Signed ad-hoc"
fi
codesign --verify --verbose "$APP"
ditto -c -k --keepParent "$APP" build/Meshmesh-mac.zip
echo "Built Meshmesh $VERSION"
