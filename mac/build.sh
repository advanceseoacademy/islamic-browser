#!/bin/bash
# Builds a universal "Islamic Browser.app" + zip. Run on macOS.  Usage: ./build.sh [version]
set -euo pipefail
cd "$(dirname "$0")"
VERSION="${1:-1.0.0}"
swift build -c release --arch arm64 --arch x86_64
BIN="$(swift build -c release --arch arm64 --arch x86_64 --show-bin-path)"
APP="dist/Islamic Browser.app"
rm -rf dist && mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources/pages"
cp "$BIN/IslamicBrowser" "$APP/Contents/MacOS/IslamicBrowser"
for f in home.html settings.html history.html passwords.html logo.png blocklist.txt; do cp "../src/$f" "$APP/Contents/Resources/pages/$f"; done
cp pages/*.html "$APP/Contents/Resources/pages/"

# icon from logo.png
ICONS="dist/AppIcon.iconset"; mkdir -p "$ICONS"
for s in 16 32 128 256 512; do
  sips -z $s $s ../src/logo.png --out "$ICONS/icon_${s}x${s}.png" >/dev/null
  sips -z $((s*2)) $((s*2)) ../src/logo.png --out "$ICONS/icon_${s}x${s}@2x.png" >/dev/null
done
iconutil -c icns "$ICONS" -o "$APP/Contents/Resources/AppIcon.icns"
rm -rf "$ICONS"

cat > "$APP/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>CFBundleName</key><string>Islamic Browser</string>
  <key>CFBundleDisplayName</key><string>Islamic Browser</string>
  <key>CFBundleIdentifier</key><string>com.islamicbrowser.app</string>
  <key>CFBundleExecutable</key><string>IslamicBrowser</string>
  <key>CFBundleIconFile</key><string>AppIcon</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>$VERSION</string>
  <key>CFBundleVersion</key><string>$VERSION</string>
  <key>LSMinimumSystemVersion</key><string>12.0</string>
  <key>NSHighResolutionCapable</key><true/>
  <key>NSAppTransportSecurity</key><dict><key>NSAllowsArbitraryLoadsInWebContent</key><true/></dict>
  <key>CFBundleURLTypes</key><array><dict>
    <key>CFBundleURLName</key><string>Web URL</string>
    <key>CFBundleURLSchemes</key><array><string>http</string><string>https</string></array>
  </dict></array>
</dict></plist>
PLIST

codesign --force --deep -s - "$APP"
ditto -c -k --keepParent "$APP" "dist/IslamicBrowser-$VERSION-mac.zip"
echo "Built: dist/IslamicBrowser-$VERSION-mac.zip"
