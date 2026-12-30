#!/usr/bin/env bash
# Build an iPhone archive for local signing, then boot the same content on Simulator.
set -euo pipefail
cd "$(dirname "$0")/../.."
: "${GODOT:?Point GODOT to the .NET editor executable}"
mkdir -p build/ios build/proof
log="$PWD/build/proof/export.log"
out="$PWD/build/ios"
if [[ ${1:-all} != build ]]; then
    "$GODOT" --headless --path client --import > build/proof/import.log 2>&1
    "$GODOT" --headless --verbose --path client --export-release iOS "$out/Heavenspire.ipa" > "$log" 2>&1 || {
        grep -iE 'error|exception|failed' "$log" | tail -30 | cut -c1-450 || true
        find "$HOME/Library/Application Support/Godot/mono/build_logs" -name msbuild_log.txt -exec grep -iE 'error (MSB|IL|CS|NETSDK)|: error:|undefined symbols' {} + | tail -30 | cut -c1-420 || true
        exit 1
    }
    # The editor can exit zero even after a failed C# publish.
    if grep -E 'dotnet publish exited with code: [1-9]' "$log"; then exit 1; fi
fi
test -d "$out/Heavenspire.xcodeproj"
find "$out" -name '*.xcframework' -prune | tee build/proof/frameworks.log
grep -q '_aot.xcframework' build/proof/frameworks.log
if [[ ${1:-all} == export ]]; then exit 0; fi
cd "$out"
build_app() {
    local sdk="$1" dest="$2" output="$3"
    xcodebuild -project Heavenspire.xcodeproj -scheme Heavenspire -configuration Release \
        -sdk "$sdk" -destination "$dest" -derivedDataPath "$out/DerivedData" \
        CODE_SIGN_IDENTITY= CODE_SIGNING_ALLOWED=NO CODE_SIGNING_REQUIRED=NO DEVELOPMENT_TEAM= \
        ARCHS=arm64 CONFIGURATION_BUILD_DIR="$out/$output" build > "../proof/$sdk.log" 2>&1 || {
            grep -iE 'error:|undefined symbols|failed' "../proof/$sdk.log" | tail -60 | cut -c1-450 || true
            exit 1
        }
    test -x "$output/Heavenspire.app/Heavenspire"
    test -d "$output/Heavenspire.app/Frameworks"
}
build_app iphoneos 'generic/platform=iOS' device
mkdir -p Payload
ditto device/Heavenspire.app Payload/Heavenspire.app
test "$(plutil -extract CFBundleIdentifier raw Payload/Heavenspire.app/Info.plist)" = game.hanul.heavenspire
zip -qry ../Heavenspire-iOS-arm64-unsigned.ipa Payload
build_app iphonesimulator 'generic/platform=iOS Simulator' sim
device=$(xcrun simctl list devices available -j | python3 -c '
import sys,json
phones = [p for r,ds in json.load(sys.stdin)["devices"].items() if "iOS" in r for p in ds if p["name"].startswith("iPhone")]
print(phones[-1]["udid"])')
xcrun simctl bootstatus "$device" -b
trap 'xcrun simctl shutdown "$device" || true' EXIT
xcrun simctl install "$device" sim/Heavenspire.app
check_scene() {
    local name="$1" pid
    shift
    pid=$(xcrun simctl launch --stdout="$out/../proof/$name-stdout.log" --stderr="$out/../proof/$name-stderr.log" \
        "$device" game.hanul.heavenspire "$@" | awk '{print $NF}')
    for n in 1 2 3; do
        sleep 10
        xcrun simctl io "$device" screenshot "../proof/$name-$n.png"
        kill -0 "$pid"
    done
    test "$(wc -c < "../proof/$name-3.png")" -gt 120000
    if grep -Ei 'unhandled exception|Exception:|failed to load project assembly|missing (UI picture|sound)|Program linking failed|Shader compilation failed' "../proof/$name-"{stdout,stderr}.log; then
        exit 1
    fi
}
check_scene title
xcrun simctl terminate "$device" game.hanul.heavenspire
check_scene battle -- --skirmish --seed=42 --terrain=plain --hour=13
