#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT"

APP_PROJECT="SerienStream.App/SerienStream.App.csproj"
RID="osx-arm64"
PUBLISH_DIR="$ROOT/publish/$RID"
DIST_DIR="$ROOT/dist"
APP_BUNDLE="$DIST_DIR/SerienStream.app"
STAGING_DIR="$DIST_DIR/dmg-staging"
ICON_SRC="$ROOT/SerienStream.App/Assets/AppIcon.icns"

VERSION="$(
  sed -n 's/.*<Version>\([^<]*\)<\/Version>.*/\1/p' "$APP_PROJECT" | head -n 1
)"
if [[ -z "$VERSION" ]]; then
  echo "Could not read <Version> from $APP_PROJECT" >&2
  exit 1
fi

DMG_PATH="$DIST_DIR/SerienStream-${VERSION}-macos-arm64.dmg"

echo "==> Publishing SerienStream.App $VERSION ($RID)"
dotnet publish "$APP_PROJECT" \
  -c Release \
  -r "$RID" \
  --self-contained true \
  -o "$PUBLISH_DIR"

echo "==> Building app bundle"
rm -rf "$APP_BUNDLE"
mkdir -p "$APP_BUNDLE/Contents/MacOS" "$APP_BUNDLE/Contents/Resources"

# Fresh publish output into MacOS
rsync -a --delete "$PUBLISH_DIR/" "$APP_BUNDLE/Contents/MacOS/"

if [[ ! -f "$ICON_SRC" ]]; then
  echo "Missing app icon: $ICON_SRC" >&2
  exit 1
fi
cp "$ICON_SRC" "$APP_BUNDLE/Contents/Resources/AppIcon.icns"

printf 'APPL????' > "$APP_BUNDLE/Contents/PkgInfo"

cat > "$APP_BUNDLE/Contents/Info.plist" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
	<key>CFBundleExecutable</key>
	<string>SerienStream.App</string>
	<key>CFBundleIdentifier</key>
	<string>com.serienstream.app</string>
	<key>CFBundleName</key>
	<string>SerienStream</string>
	<key>CFBundleDisplayName</key>
	<string>SerienStream</string>
	<key>CFBundlePackageType</key>
	<string>APPL</string>
	<key>CFBundleShortVersionString</key>
	<string>${VERSION}</string>
	<key>CFBundleVersion</key>
	<string>${VERSION}</string>
	<key>CFBundleIconFile</key>
	<string>AppIcon.icns</string>
	<key>LSMinimumSystemVersion</key>
	<string>13.0</string>
	<key>NSHighResolutionCapable</key>
	<true/>
</dict>
</plist>
EOF

chmod +x "$APP_BUNDLE/Contents/MacOS/SerienStream.App"

echo "==> Ad-hoc codesign"
codesign --force --deep -s - "$APP_BUNDLE"

echo "==> Creating DMG"
rm -rf "$STAGING_DIR"
mkdir -p "$STAGING_DIR"
cp -R "$APP_BUNDLE" "$STAGING_DIR/SerienStream.app"
ln -s /Applications "$STAGING_DIR/Applications"

rm -f "$DMG_PATH"
hdiutil create \
  -volname "SerienStream" \
  -srcfolder "$STAGING_DIR" \
  -ov \
  -format UDZO \
  "$DMG_PATH"

rm -rf "$STAGING_DIR"

echo "==> Done: $DMG_PATH"
ls -lh "$DMG_PATH"
