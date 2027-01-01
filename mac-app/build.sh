#!/usr/bin/env bash
set -euo pipefail

cd "$(dirname "$0")"
APP_NAME="MihomoPanel"
BUILD_DIR="./build"
APP_BUNDLE="${BUILD_DIR}/${APP_NAME}.app"

rm -rf "${BUILD_DIR}"
mkdir -p "${APP_BUNDLE}/Contents/MacOS" "${APP_BUNDLE}/Contents/Resources"

cp Info.plist "${APP_BUNDLE}/Contents/Info.plist"
if [[ -f "AppIcon.icns" ]]; then
  cp AppIcon.icns "${APP_BUNDLE}/Contents/Resources/AppIcon.icns"
fi

swiftc \
  -O \
  -parse-as-library \
  -module-cache-path /tmp/swift-module-cache \
  -target arm64-apple-macosx13.0 \
  -framework SwiftUI \
  -framework AppKit \
  -o "${APP_BUNDLE}/Contents/MacOS/${APP_NAME}" \
  MihomoPanelApp.swift

codesign --force --deep --sign - "${APP_BUNDLE}" >/dev/null 2>&1 || true

echo "Built: ${APP_BUNDLE}"
