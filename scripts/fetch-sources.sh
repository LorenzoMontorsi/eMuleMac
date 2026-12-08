#!/bin/bash
# Downloads the build tools and dependency sources (checksums verified) into tools/ and src/.
# aMule itself is the amule-src git submodule: run `git submodule update --init` first.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
DL="$ROOT/downloads"
mkdir -p "$DL" "$ROOT/src" "$ROOT/tools"

fetch() { # name url sha256
    local f="$DL/$1"
    [ -f "$f" ] || curl -fL --retry 3 -o "$f" "$2"
    echo "$3  $f" | shasum -a 256 -c -
}

fetch boost-1.92.0-b2-nodocs.tar.xz \
    https://github.com/boostorg/boost/releases/download/boost-1.92.0/boost-1.92.0-b2-nodocs.tar.xz \
    ea7b982002cc9dfbe59b0b217b206f470dc75f3de0bb2973d844118934d82411
fetch cryptopp-8.9.0.tar.gz \
    https://api.github.com/repos/weidai11/cryptopp/tarball/CRYPTOPP_8_9_0 \
    d09951b2cb0db3bd58dc4a660a143040725fe3a3a891b3bcc243f102b297b431
fetch wxWidgets-3.2.12.tar.bz2 \
    https://github.com/wxWidgets/wxWidgets/releases/download/v3.2.12/wxWidgets-3.2.12.tar.bz2 \
    a62719bb5e1dcc41c1a6fc1eecd499c7ee8521f70402c7b1bb3342a1e16344e0
fetch libupnp-1.14.31.tar.bz2 \
    https://github.com/pupnp/pupnp/releases/download/release-1.14.31/libupnp-1.14.31.tar.bz2 \
    e72c7690d5df862c07e9014f99513f5a94b55f80d916120655f73e11863edf3f
fetch cmake-4.5.1-macos-universal.tar.gz \
    https://github.com/Kitware/CMake/releases/download/v4.5.1/cmake-4.5.1-macos-universal.tar.gz \
    e1fb288543e4eb2a410e385ecebc64323bda51f0205782f2b094ccd5d572ca2d
fetch ninja-mac.zip \
    https://github.com/ninja-build/ninja/releases/download/v1.13.2/ninja-mac.zip \
    c99048673aa765960a99cf10c6ddb9f1fad506099ff0a0e137ad8960a88f321b

unpack() { # archive destdir
    [ -d "$2" ] && return
    mkdir -p "$2"
    tar -xf "$1" -C "$2" --strip-components 1
}
unpack "$DL/boost-1.92.0-b2-nodocs.tar.xz" "$ROOT/src/boost-1.92.0"
unpack "$DL/cryptopp-8.9.0.tar.gz" "$ROOT/src/cryptopp-8.9.0"
unpack "$DL/wxWidgets-3.2.12.tar.bz2" "$ROOT/src/wxWidgets-3.2.12"
unpack "$DL/libupnp-1.14.31.tar.bz2" "$ROOT/src/libupnp-1.14.31"
[ -d "$ROOT/tools/CMake.app" ] || tar -xf "$DL/cmake-4.5.1-macos-universal.tar.gz" -C "$ROOT/tools" --strip-components 1
[ -x "$ROOT/tools/ninja" ] || unzip -o -q "$DL/ninja-mac.zip" -d "$ROOT/tools"
echo "sources ready"
