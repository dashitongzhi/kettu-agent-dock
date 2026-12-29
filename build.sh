#!/bin/sh
set -eu
cd "$(dirname "$0")"
app=build/KettuDock.app
mkdir -p "$app/Contents/MacOS"
cp native/Info.plist "$app/Contents/"
mkdir -p "$app/Contents/Resources/marks"
cp assets/*.png assets/DockIcon.icns assets/colors.json "$app/Contents/Resources/"
cp assets/marks/*.png "$app/Contents/Resources/marks/"
swiftc -O -swift-version 5 -target arm64-apple-macos13.0 native/*.swift -o "$app/Contents/MacOS/KettuDock"
codesign --force --sign - --options runtime "$app"
codesign --verify --strict "$app"
