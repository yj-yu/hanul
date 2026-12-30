#!/usr/bin/env bash
# Create the unsigned game. The private signing key is never needed in CI.
set -euo pipefail
cd "$(dirname "$0")/../.."
: "${GODOT:?Point GODOT to the .NET editor executable}"
: "${ANDROID_HOME:?Set ANDROID_HOME}"
: "${JAVA_HOME:?Set JAVA_HOME}"
abi="${1:-arm64-v8a}"
settings="${XDG_CONFIG_HOME:-$HOME/.config}/godot/editor_settings-4.7.tres"
if [ ! -e "$settings" ]; then
    mkdir -p "$(dirname "$settings")"
    cat > "$settings" <<SETTINGS
[gd_resource type="EditorSettings" format=3]

[resource]
export/android/java_sdk_path = "$JAVA_HOME"
export/android/android_sdk_path = "$ANDROID_HOME"
SETTINGS
fi
preset=client/export_presets.cfg
mkdir -p build/android build/proof
if [[ "$abi" == x86_64 ]]; then
    cp "$preset" build/android/original.cfg
    trap 'cp build/android/original.cfg "$preset"' EXIT
    sed -i '/^\[preset.4.options\]/,/^\[preset.5\]/{ s|architectures/arm64-v8a=true|architectures/arm64-v8a=false|;s|architectures/x86_64=false|architectures/x86_64=true|; }' "$preset"
elif [[ "$abi" != arm64-v8a ]]; then
    echo "Expected arm64-v8a or x86_64" >&2
    exit 2
fi
"$GODOT" --headless --path client --import > build/proof/import.log 2>&1
apk="$PWD/build/android/Heavenspire-$abi.apk"
log=build/proof/export.log
"$GODOT" --headless --verbose --path client --export-release Android "$apk" > "$log" 2>&1 || {
    grep -iE 'error|exception|failed' "$log" | tail -50 | cut -c1-380 || true
    exit 1
}
python3 tools/mobile/check_apk.py "$apk" "$abi"
