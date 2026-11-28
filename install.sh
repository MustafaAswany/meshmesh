#!/bin/bash
# Meshmesh installer for macOS 11+ (Apple silicon and Intel).
# Paste this into Terminal:
#   curl -fsSL https://raw.githubusercontent.com/MustafaAswany/meshmesh/main/install.sh | bash
set -e

URL="https://github.com/MustafaAswany/meshmesh/releases/latest/download/Meshmesh-mac.zip"
DEST="/Applications"
if [ ! -w "$DEST" ]; then DEST="$HOME/Applications"; mkdir -p "$DEST"; fi
TMP="$(mktemp -d)"

echo "Downloading Meshmesh..."
curl -fsSL "$URL" -o "$TMP/Meshmesh-mac.zip"
ditto -x -k "$TMP/Meshmesh-mac.zip" "$TMP"

pkill -x Meshmesh 2>/dev/null || true
sleep 0.5
rm -rf "$DEST/Meshmesh.app"
mv "$TMP/Meshmesh.app" "$DEST/"
xattr -dr com.apple.quarantine "$DEST/Meshmesh.app" 2>/dev/null || true
rm -rf "$TMP"

open "$DEST/Meshmesh.app"
echo ""
echo "Done! Meshmesh is in $DEST and in your menu bar."
echo "macOS will ask once to allow Accessibility, so the pet can see your typing:"
echo "System Settings > Privacy & Security > Accessibility > turn on Meshmesh."
