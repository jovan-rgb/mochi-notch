#!/usr/bin/env bash
set -euo pipefail

APP_NAME="MochiNotch"
APP_VERSION="${APP_VERSION:-1.12.11}"
ROOT_DIR="$(cd "$(dirname "$0")/.." && pwd)"
BUILD_DIR="$ROOT_DIR/build_macos_tmp"
APP_BUNDLE="$ROOT_DIR/${APP_NAME}.app"

rm -rf "$BUILD_DIR" "$APP_BUNDLE" "$ROOT_DIR/MochiNotch-macOS.zip" "$ROOT_DIR/MochiNotch-macOS.dmg"
mkdir -p "$BUILD_DIR"
mkdir -p "$APP_BUNDLE/Contents/MacOS"
mkdir -p "$APP_BUNDLE/Contents/Resources"

echo "==> [1/5] Generating Retina AppIcon.icns..."
swift "$ROOT_DIR/macos/gen_icon.swift" "$BUILD_DIR/icon_1024.png"
ICONSET="$BUILD_DIR/AppIcon.iconset"
mkdir -p "$ICONSET"
sips -z 16 16     "$BUILD_DIR/icon_1024.png" --out "$ICONSET/icon_16x16.png" >/dev/null
sips -z 32 32     "$BUILD_DIR/icon_1024.png" --out "$ICONSET/icon_16x16@2x.png" >/dev/null
sips -z 32 32     "$BUILD_DIR/icon_1024.png" --out "$ICONSET/icon_32x32.png" >/dev/null
sips -z 64 64     "$BUILD_DIR/icon_1024.png" --out "$ICONSET/icon_32x32@2x.png" >/dev/null
sips -z 128 128   "$BUILD_DIR/icon_1024.png" --out "$ICONSET/icon_128x128.png" >/dev/null
sips -z 256 256   "$BUILD_DIR/icon_1024.png" --out "$ICONSET/icon_128x128@2x.png" >/dev/null
sips -z 256 256   "$BUILD_DIR/icon_1024.png" --out "$ICONSET/icon_256x256.png" >/dev/null
sips -z 512 512   "$BUILD_DIR/icon_1024.png" --out "$ICONSET/icon_256x256@2x.png" >/dev/null
sips -z 512 512   "$BUILD_DIR/icon_1024.png" --out "$ICONSET/icon_512x512.png" >/dev/null
cp "$BUILD_DIR/icon_1024.png" "$ICONSET/icon_512x512@2x.png"
iconutil -c icns "$ICONSET" -o "$APP_BUNDLE/Contents/Resources/AppIcon.icns"

echo "==> [2/5] Compiling Universal macOS Binary (arm64 Apple Silicon + x86_64 Intel)..."
swiftc -O -swift-version 5 \
  -target arm64-apple-macos12.0 \
  -framework Cocoa -framework QuartzCore -framework IOKit -framework CoreWLAN -framework IOBluetooth \
  "$ROOT_DIR/macos/MochiNotchMac.swift" \
  -o "$BUILD_DIR/${APP_NAME}-arm64"

swiftc -O -swift-version 5 \
  -target x86_64-apple-macos12.0 \
  -framework Cocoa -framework QuartzCore -framework IOKit -framework CoreWLAN -framework IOBluetooth \
  "$ROOT_DIR/macos/MochiNotchMac.swift" \
  -o "$BUILD_DIR/${APP_NAME}-x86_64"

lipo -create \
  -output "$APP_BUNDLE/Contents/MacOS/${APP_NAME}" \
  "$BUILD_DIR/${APP_NAME}-arm64" \
  "$BUILD_DIR/${APP_NAME}-x86_64"
chmod +x "$APP_BUNDLE/Contents/MacOS/${APP_NAME}"

echo "==> [3/5] Writing Info.plist & Ad-hoc Code Signing..."
cat > "$APP_BUNDLE/Contents/Info.plist" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleDevelopmentRegion</key>
    <string>en</string>
    <key>CFBundleDisplayName</key>
    <string>MochiNotch</string>
    <key>CFBundleExecutable</key>
    <string>MochiNotch</string>
    <key>CFBundleIconFile</key>
    <string>AppIcon</string>
    <key>CFBundleIdentifier</key>
    <string>com.jovan.mochinotch</string>
    <key>CFBundleInfoDictionaryVersion</key>
    <string>6.0</string>
    <key>CFBundleName</key>
    <string>MochiNotch</string>
    <key>CFBundlePackageType</key>
    <string>APPL</string>
    <key>CFBundleShortVersionString</key>
    <string>${APP_VERSION}</string>
    <key>CFBundleVersion</key>
    <string>${APP_VERSION}</string>
    <key>LSMinimumSystemVersion</key>
    <string>12.0</string>
    <key>LSUIElement</key>
    <true/>
    <key>NSHighResolutionCapable</key>
    <true/>
    <key>NSAppleEventsUsageDescription</key>
    <string>MochiNotch membaca lagu &amp; durasi yang sedang diputar di Spotify / Apple Music untuk menampilkan Now Playing dan Lirik Sinkron.</string>
</dict>
</plist>
EOF

codesign --force --deep --sign - "$APP_BUNDLE"

echo "==> [4/5] Creating MochiNotch-macOS.zip (for OTA Auto-Update & Direct Download)..."
ditto -c -k --sequesterRsrc --keepParent "$APP_BUNDLE" "$ROOT_DIR/MochiNotch-macOS.zip"

echo "==> [5/5] Creating MochiNotch-macOS.dmg (Drag-to-Applications Installer)..."
DMG_STAGE="$BUILD_DIR/dmg_stage"
mkdir -p "$DMG_STAGE"
cp -R "$APP_BUNDLE" "$DMG_STAGE/"
ln -s /Applications "$DMG_STAGE/Applications"
hdiutil create -volname "MochiNotch v${APP_VERSION}" \
  -srcfolder "$DMG_STAGE" \
  -ov -format UDZO \
  "$ROOT_DIR/MochiNotch-macOS.dmg"

rm -rf "$BUILD_DIR"
echo "==> Done! Built MochiNotch-macOS.dmg and MochiNotch-macOS.zip (Universal arm64 + x86_64)"
