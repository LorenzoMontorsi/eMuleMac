#!/bin/bash
# Builds amuled (aMule core daemon only) for one architecture.
# Usage: scripts/build-amule.sh x86_64|arm64   (run scripts/build-deps.sh <arch> first)
set -euo pipefail
ARCH="$1"
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
DEPS="$ROOT/deps/$ARCH"
BUILD="$ROOT/build/amule-$ARCH"
CMAKE="$ROOT/tools/CMake.app/Contents/bin/cmake"
export MACOSX_DEPLOYMENT_TARGET=11.0

EXTRA=()
if [ "$ARCH" != "$(uname -m)" ]; then
    # cross build: tell CMake so it doesn't try to run test programs for the other CPU
    EXTRA+=(-DCMAKE_SYSTEM_NAME=Darwin -DCMAKE_SYSTEM_PROCESSOR="$ARCH" -DCRYPTOPP_VERSION=8.9.0)
fi

# find only our static libupnp (never a copy from MacPorts or Homebrew)
export PKG_CONFIG_LIBDIR="$DEPS/lib/pkgconfig"
unset PKG_CONFIG_PATH

"$CMAKE" -S "$ROOT/amule-src" -B "$BUILD" -G Ninja \
    -DCMAKE_MAKE_PROGRAM="$ROOT/tools/ninja" \
    -DCMAKE_BUILD_TYPE=Release \
    -DCMAKE_OSX_ARCHITECTURES="$ARCH" \
    -DCMAKE_OSX_DEPLOYMENT_TARGET=11.0 \
    -DCMAKE_PREFIX_PATH="$DEPS;$ROOT/deps/common" \
    -DCMAKE_CXX_FLAGS="-I$DEPS/include -I$ROOT/deps/common/include" \
    -DCMAKE_EXE_LINKER_FLAGS="-L$DEPS/lib" \
    -DwxWidgets_CONFIG_EXECUTABLE="$DEPS/bin/wx-config" \
    -DBUILD_MONOLITHIC=OFF -DBUILD_DAEMON=ON -DBUILD_ED2K=OFF -DBUILD_TESTING=OFF \
    -DENABLE_UPNP=ON -DENABLE_NLS=OFF -DENABLE_IP2COUNTRY=OFF \
    ${EXTRA[@]+"${EXTRA[@]}"}
"$CMAKE" --build "$BUILD" --target amuled
ls -la "$BUILD/src/amuled"
