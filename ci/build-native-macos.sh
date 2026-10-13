#!/usr/bin/env bash
set -euo pipefail
repo_root="$(cd "$(dirname "$0")/.." && pwd)"
output_dir="${1:-$repo_root/runtime-sdk/unity/com.gameshield.runtime/Runtime/Plugins/macOS}"
if [[ "$(uname -s)" != Darwin ]]; then
  echo 'This build requires macOS and Xcode Command Line Tools.' >&2
  exit 1
fi
mkdir -p "$output_dir"
if [[ -n "${SDKROOT:-}" ]]; then
  sdk_path="$SDKROOT"
elif [[ -d "$(xcode-select -p)/SDKs/MacOSX.sdk" ]]; then
  # Use the configured CLT SDK, rather than a newer side-by-side SDK incompatible with its linker.
  sdk_path="$(cd "$(xcode-select -p)/SDKs/MacOSX.sdk" && pwd -P)"
else
  sdk_path="$(xcrun --sdk macosx --show-sdk-path)"
fi
source_file="$repo_root/runtime-sdk/unreal/GameShield/Source/GameShield/Private/Platform/Mac/GameShieldMac.cpp"
xcrun clang++ -isysroot "$sdk_path" -std=c++17 -Wall -Wextra -Werror -fvisibility=hidden -dynamiclib \
  -arch arm64 -arch x86_64 -mmacosx-version-min=11.0 \
  -framework Security -framework CoreFoundation \
  -install_name @rpath/libgameshield_native.dylib \
  "$source_file" -o "$output_dir/libgameshield_native.dylib"
codesign --force --sign - "$output_dir/libgameshield_native.dylib"
lipo "$output_dir/libgameshield_native.dylib" -verify_arch arm64 x86_64
echo "Built universal macOS library: $output_dir/libgameshield_native.dylib"
