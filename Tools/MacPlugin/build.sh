#!/bin/sh
# Builds Native/macOS/XiaosuDesktop.m into the Unity plugin bundle
# Assets/Plugins/macOS/XiaosuDesktop.bundle (universal arm64 + x86_64).
# Requires Xcode Command Line Tools. Usage: sh Tools/MacPlugin/build.sh
set -eu

SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
REPO_ROOT=$(CDPATH= cd -- "$SCRIPT_DIR/../.." && pwd)
SOURCE="$REPO_ROOT/Native/macOS/XiaosuDesktop.m"
BUNDLE="$REPO_ROOT/Assets/Plugins/macOS/XiaosuDesktop.bundle"
CONTENTS="$BUNDLE/Contents"

mkdir -p "$CONTENTS/MacOS"
cat > "$CONTENTS/Info.plist" <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleDevelopmentRegion</key>
    <string>en</string>
    <key>CFBundleExecutable</key>
    <string>XiaosuDesktop</string>
    <key>CFBundleIdentifier</key>
    <string>com.xiaosu.companion.desktopplugin</string>
    <key>CFBundleInfoDictionaryVersion</key>
    <string>6.0</string>
    <key>CFBundleName</key>
    <string>XiaosuDesktop</string>
    <key>CFBundlePackageType</key>
    <string>BNDL</string>
    <key>CFBundleShortVersionString</key>
    <string>0.1.0</string>
    <key>CFBundleVersion</key>
    <string>1</string>
    <key>LSMinimumSystemVersion</key>
    <string>11.0</string>
</dict>
</plist>
PLIST

clang -bundle -fobjc-arc -O2 -Wall -Werror \
    -arch arm64 -arch x86_64 \
    -mmacosx-version-min=11.0 \
    -framework Cocoa -framework QuartzCore -framework CoreGraphics \
    -o "$CONTENTS/MacOS/XiaosuDesktop" \
    "$SOURCE"

codesign --force --sign - "$BUNDLE" >/dev/null 2>&1 || true
echo "Built $BUNDLE"
lipo -info "$CONTENTS/MacOS/XiaosuDesktop"
