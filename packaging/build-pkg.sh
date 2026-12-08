#!/bin/bash
# Wraps dist/eMule.app into dist/eMule-<version>-universal.pkg, which installs it in /Applications.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
APP="$ROOT/dist/eMule.app"
VERSION="$(/usr/libexec/PlistBuddy -c 'Print CFBundleShortVersionString' "$APP/Contents/Info.plist")"
WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
mkdir -p "$WORK/root/Applications"
ditto "$APP" "$WORK/root/Applications/eMule.app"
pkgbuild --analyze --root "$WORK/root" "$WORK/component.plist" >/dev/null
# always install into /Applications, never "relocate" onto another copy of the app
plutil -replace 0.BundleIsRelocatable -bool NO "$WORK/component.plist"
pkgbuild --root "$WORK/root" --component-plist "$WORK/component.plist" \
    --identifier local.emulemac.app --version "$VERSION" --install-location / \
    "$ROOT/dist/eMule-$VERSION-universal.pkg"
