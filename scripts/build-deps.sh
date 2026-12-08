#!/bin/bash
# Builds aMule's dependencies (static) for one architecture.
# Usage: scripts/build-deps.sh x86_64|arm64
set -euo pipefail
ARCH="$1"
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
SRC="$ROOT/src"
PREFIX="$ROOT/deps/$ARCH"
COMMON="$ROOT/deps/common"
BUILD="$ROOT/build/deps-$ARCH"
JOBS="$(sysctl -n hw.ncpu)"
export MACOSX_DEPLOYMENT_TARGET=11.0
case "$ARCH" in
    x86_64) HOST=x86_64-apple-darwin ;;
    arm64)  HOST=aarch64-apple-darwin ;;
    *) echo "unknown arch $ARCH"; exit 1 ;;
esac
CC="clang -arch $ARCH"
CXX="clang++ -arch $ARCH"
mkdir -p "$PREFIX" "$BUILD"

# Boost: aMule only needs headers (asio, system). Copy them and write a
# minimal BoostConfig.cmake (b2 install is very slow at copying headers).
BOOST_VER=1.92.0
if [ ! -f "$COMMON/lib/cmake/Boost-$BOOST_VER/BoostConfig.cmake" ]; then
    echo "==> Boost $BOOST_VER (headers)"
    rm -rf "$COMMON/include/boost"; mkdir -p "$COMMON/include" "$COMMON/lib/cmake/Boost-$BOOST_VER"
    cp -R "$SRC/boost-$BOOST_VER/boost" "$COMMON/include/"
    cat > "$COMMON/lib/cmake/Boost-$BOOST_VER/BoostConfig.cmake" <<CFG
# Minimal header-only Boost package for aMule
get_filename_component(_boost_prefix "\${CMAKE_CURRENT_LIST_DIR}/../../.." ABSOLUTE)
set(Boost_FOUND TRUE)
set(Boost_VERSION $BOOST_VER)
set(Boost_INCLUDE_DIRS "\${_boost_prefix}/include")
set(Boost_INCLUDE_DIR "\${_boost_prefix}/include")
set(Boost_LIBRARIES "")
if(NOT TARGET Boost::headers)
  add_library(Boost::headers INTERFACE IMPORTED)
  set_target_properties(Boost::headers PROPERTIES INTERFACE_INCLUDE_DIRECTORIES "\${_boost_prefix}/include")
endif()
if(NOT TARGET Boost::boost)
  add_library(Boost::boost INTERFACE IMPORTED)
  set_target_properties(Boost::boost PROPERTIES INTERFACE_LINK_LIBRARIES Boost::headers)
endif()
CFG
    cat > "$COMMON/lib/cmake/Boost-$BOOST_VER/BoostConfigVersion.cmake" <<CFG
set(PACKAGE_VERSION $BOOST_VER)
set(PACKAGE_VERSION_COMPATIBLE TRUE)
if(PACKAGE_FIND_VERSION STREQUAL PACKAGE_VERSION)
  set(PACKAGE_VERSION_EXACT TRUE)
endif()
CFG
fi

# Crypto++
if [ ! -f "$PREFIX/lib/libcryptopp.a" ]; then
    echo "==> Crypto++ ($ARCH)"
    rm -rf "$BUILD/cryptopp"; cp -R "$SRC/cryptopp-8.9.0" "$BUILD/cryptopp"
    cd "$BUILD/cryptopp"
    make -j"$JOBS" static CXX="$CXX" CXXFLAGS="-DNDEBUG -O2 -fPIC -mmacosx-version-min=11.0" >/dev/null
    make install-lib PREFIX="$PREFIX" >/dev/null 2>&1 || make install PREFIX="$PREFIX" >/dev/null
fi

# wxWidgets: base + net only, no GUI
if [ ! -x "$PREFIX/bin/wx-config" ]; then
    echo "==> wxWidgets base ($ARCH)"
    # base-only macOS build: utils_base.mm uses NSWorkspace but never imports AppKit
    UB="$SRC/wxWidgets-3.2.12/src/osx/cocoa/utils_base.mm"
    grep -q "AppKit/AppKit.h" "$UB" || sed -i '' 's|#include "wx/osx/private.h"|#include "wx/osx/private.h"\
#import <AppKit/AppKit.h>|' "$UB"
    rm -rf "$BUILD/wx"; mkdir -p "$BUILD/wx"; cd "$BUILD/wx"
    "$SRC/wxWidgets-3.2.12/configure" --prefix="$PREFIX" --host="$HOST" --build=x86_64-apple-darwin \
        CC="$CC" CXX="$CXX" CPPFLAGS="-D__WXMAC__ -D__WXOSX__" LIBS="-framework AppKit" \
        --disable-gui --disable-shared --enable-unicode --with-macosx-version-min=11.0 \
        --with-zlib=sys --with-expat=builtin --with-regex=builtin \
        --without-libpng --without-libjpeg --without-libtiff --without-liblzma \
        --disable-tests >/dev/null
    make -j"$JOBS" >/dev/null
    make install >/dev/null
fi
# base-only install skips the macOS-specific headers that public wx headers still include
if [ ! -d "$PREFIX/include/wx-3.2/wx/osx/cocoa" ]; then
    cp -R "$SRC/wxWidgets-3.2.12/include/wx/osx/." "$PREFIX/include/wx-3.2/wx/osx/"
fi
# libupnp (pupnp): lets the core open its ports on the router by itself, like eMule
if [ ! -f "$PREFIX/lib/libupnp.a" ]; then
    echo "==> libupnp ($ARCH)"
    rm -rf "$BUILD/upnp"; mkdir -p "$BUILD/upnp"; cd "$BUILD/upnp"
    "$SRC/libupnp-1.14.31/configure" --prefix="$PREFIX" --host="$HOST" --build=x86_64-apple-darwin \
        CC="$CC" CFLAGS="-O2 -mmacosx-version-min=11.0" \
        --enable-static --disable-shared --disable-samples --disable-blocking-tcp-connections \
        --disable-debug >/dev/null
    make -j"$JOBS" >/dev/null
    make install >/dev/null
fi
echo "==> deps $ARCH OK"
