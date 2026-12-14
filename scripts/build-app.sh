#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "$0")/.." && pwd)"
PROJECT="$ROOT_DIR/src/GlacierHUD/GlacierHUD.csproj"
DIST_DIR="$ROOT_DIR/dist"
APP_DIR="$DIST_DIR/GlacierHUD.app"
CONTENTS_DIR="$APP_DIR/Contents"
MACOS_DIR="$CONTENTS_DIR/MacOS"
RESOURCES_DIR="$CONTENTS_DIR/Resources"

ARCH="$(uname -m)"
if [[ "$ARCH" == "arm64" ]]; then
    RID="osx-arm64"
else
    RID="osx-x64"
fi

SELF_CONTAINED="${SELF_CONTAINED:-false}"

echo "==> Compilando GlacierHUD ($RID, self-contained=$SELF_CONTAINED)..."
rm -rf "$APP_DIR"
mkdir -p "$MACOS_DIR" "$RESOURCES_DIR"

dotnet publish "$PROJECT" \
    -c Release \
    -r "$RID" \
    --self-contained "$SELF_CONTAINED" \
    -o "$MACOS_DIR"

cat > "$CONTENTS_DIR/Info.plist" << 'EOF'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleDevelopmentRegion</key>
    <string>pt_BR</string>
    <key>CFBundleExecutable</key>
    <string>GlacierHUD</string>
    <key>CFBundleIdentifier</key>
    <string>com.glacierhud.cooler</string>
    <key>CFBundleInfoDictionaryVersion</key>
    <string>6.0</string>
    <key>CFBundleName</key>
    <string>GlacierHUD</string>
    <key>CFBundleDisplayName</key>
    <string>GlacierHUD</string>
    <key>CFBundlePackageType</key>
    <string>APPL</string>
    <key>CFBundleShortVersionString</key>
    <string>1.0.0</string>
    <key>CFBundleVersion</key>
    <string>1</string>
    <key>LSMinimumSystemVersion</key>
    <string>12.0</string>
    <key>LSUIElement</key>
    <true/>
    <key>NSHighResolutionCapable</key>
    <true/>
</dict>
</plist>
EOF

chmod +x "$MACOS_DIR/GlacierHUD"

echo "==> Bundle gerado com sucesso em: $APP_DIR"
echo "    Para abrir: open \"$APP_DIR\""
echo "    Para copiar para Aplicativos: cp -R \"$APP_DIR\" /Applications/"
