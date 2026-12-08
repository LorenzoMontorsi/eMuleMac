#!/bin/bash
# Builds eMule.app (Universal: Intel + Apple Silicon) into dist/.
#   1. aMule core (amuled) for x86_64 and arm64, merged with lipo
#   2. Avalonia UI with NativeAOT for osx-x64 and osx-arm64, merged with lipo
#   3. app bundle, ad-hoc signature, zip
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
DIST="$ROOT/dist"
APP="$DIST/eMule.app"
VERSION="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$ROOT/app/src/EMule.App/EMule.App.csproj")"

if [ -z "${SKIP_BUILD:-}" ]; then
for arch in x86_64 arm64; do
    "$ROOT/scripts/build-deps.sh" "$arch"
    "$ROOT/scripts/build-amule.sh" "$arch"
done

for rid in osx-x64 osx-arm64; do
    echo "==> UI $rid (NativeAOT)"
    dotnet publish "$ROOT/app/src/EMule.App/EMule.App.csproj" -c Release -r "$rid" \
        -p:PublishAot=true -p:StripSymbols=true -o "$ROOT/build/ui-$rid" >/dev/null
done
fi

echo "==> eMule.app $VERSION"
rm -rf "$APP"; mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
lipo -create "$ROOT/build/amule-x86_64/src/amuled" "$ROOT/build/amule-arm64/src/amuled" \
     -output "$APP/Contents/MacOS/amuled"
lipo -create "$ROOT/build/ui-osx-x64/eMule" "$ROOT/build/ui-osx-arm64/eMule" -output "$APP/Contents/MacOS/eMule"
for lib in "$ROOT"/build/ui-osx-x64/*.dylib; do
    name="$(basename "$lib")"
    if [ "$(lipo -archs "$lib")" = "x86_64 arm64" ] || [ "$(lipo -archs "$lib")" = "arm64 x86_64" ]; then
        cp "$lib" "$APP/Contents/MacOS/$name"   # already universal (Avalonia/Skia ship fat dylibs)
    else
        lipo -create "$lib" "$ROOT/build/ui-osx-arm64/$name" -output "$APP/Contents/MacOS/$name"
    fi
done
cp "$ROOT/packaging/eMule.icns" "$APP/Contents/Resources/"
cat > "$APP/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>CFBundleName</key><string>eMule</string>
  <key>CFBundleDisplayName</key><string>eMule</string>
  <key>CFBundleIdentifier</key><string>local.emulemac.app</string>
  <key>CFBundleExecutable</key><string>eMule</string>
  <key>CFBundleIconFile</key><string>eMule</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>$VERSION</string>
  <key>CFBundleVersion</key><string>$VERSION</string>
  <key>LSMinimumSystemVersion</key><string>11.0</string>
  <key>LSApplicationCategoryType</key><string>public.app-category.utilities</string>
  <key>NSHighResolutionCapable</key><true/>
</dict></plist>
PLIST
codesign --force --deep -s - "$APP"
for f in eMule amuled; do lipo -info "$APP/Contents/MacOS/$f"; done
( cd "$DIST" && rm -f "eMule-$VERSION-universal.zip" && ditto -c -k --sequesterRsrc --keepParent eMule.app "eMule-$VERSION-universal.zip" )
du -sh "$APP" "$DIST/eMule-$VERSION-universal.zip"
