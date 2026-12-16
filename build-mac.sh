#!/usr/bin/env bash
# Builds SampleAudition.app for Apple Silicon Macs. Run on a Mac from the repository folder:
#
#     ./build-mac.sh             builds publish-mac/SampleAudition.app
#     ./build-mac.sh --install   ...and copies it to /Applications
#
# Needs the .NET 10 SDK. The app is self-contained (it doesn't need .NET to run) and
# ad-hoc signed, which Apple Silicon requires; it isn't notarized. See docs/BUILDING.md.
set -euo pipefail

cd "$(dirname "$0")"

PROJECT=src/SampleAudition.Desktop/SampleAudition.Desktop.csproj
OUT=publish-mac
APP="$OUT/SampleAudition.app"

fail() { echo "error: $*" >&2; exit 1; }

[[ "$(uname -s)" == "Darwin" ]] || fail "run this on a Mac (it uses macOS's codesign)."
command -v dotnet >/dev/null || fail "the .NET SDK isn't installed. Get .NET 10 from https://dotnet.microsoft.com/download"
dotnet --list-sdks | grep -q '^10\.' || fail "the .NET 10 SDK is needed (found: $(dotnet --list-sdks | cut -d' ' -f1 | tr '\n' ' '))"

VERSION=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$PROJECT")
[[ -n "$VERSION" ]] || fail "couldn't read <Version> from $PROJECT"

echo "==> Publishing SampleAudition $VERSION for osx-arm64"
rm -rf "$OUT"
dotnet publish "$PROJECT" -c Release -r osx-arm64 --self-contained \
    -p:DebugType=None -o "$OUT/bin"

echo "==> Assembling $APP"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp -R "$OUT/bin/." "$APP/Contents/MacOS/"
cp src/SampleAudition.Desktop/Assets/SampleAudition.icns "$APP/Contents/Resources/"
sed "s/__VERSION__/$VERSION/g" src/SampleAudition.Desktop/macOS/Info.plist > "$APP/Contents/Info.plist"
rm -rf "$OUT/bin"

echo "==> Ad-hoc signing"
codesign --force --deep --sign - "$APP"
codesign --verify --deep --strict "$APP"

if [[ "${1:-}" == "--install" ]]; then
    echo "==> Installing to /Applications"
    rm -rf /Applications/SampleAudition.app
    cp -R "$APP" /Applications/
    echo "Done: /Applications/SampleAudition.app"
else
    echo "Done: $APP"
    echo "Drag it into /Applications, or run: ./build-mac.sh --install"
fi
