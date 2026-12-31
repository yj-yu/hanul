#!/usr/bin/env bash
# Build an iPhone archive for local signing, then boot the same content on Simulator.
set -euo pipefail
cd "$(dirname "$0")/../.."
: "${GODOT:?Point GODOT to the .NET editor executable}"
mkdir -p build/ios build/proof
build_dir="$PWD/build"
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
# Godot launches this project using Release. Use automatic development
# signing by default. Leave real, already-configured teams untouched.
python3 - "$out" <<'PY'
from pathlib import Path
import plistlib
import sys

root = Path(sys.argv[1])
pbx = root / "Heavenspire.xcodeproj/project.pbxproj"
original = pbx.read_text()
text = original
if 'DEVELOPMENT_TEAM = XXXXXXXXXX;' in text:
    text = text.replace('DEVELOPMENT_TEAM = XXXXXXXXXX;', 'DEVELOPMENT_TEAM = "";')
    text = text.replace('CODE_SIGN_IDENTITY = "Apple Distribution";',
                        'CODE_SIGN_IDENTITY = "Apple Development";')
# Xcode also stores a team in TargetAttributes, independently of build settings.
text = ''.join(line for line in text.splitlines(keepends=True)
               if line.strip() != 'DevelopmentTeam = XXXXXXXXXX;')
if text != original:
    pbx.write_text(text)

options = root / "Heavenspire/export_options.plist"
if options.is_file():
    config = plistlib.loads(options.read_bytes())
    if config.get('teamID') == 'XXXXXXXXXX':
        del config['teamID']
        if not any(config.get('provisioningProfiles', {}).values()):
            config.pop('provisioningProfiles', None)
        options.write_bytes(plistlib.dumps(config, sort_keys=False))
PY
find "$out" -name '*.xcframework' -prune | tee build/proof/frameworks.log
grep -q '_aot.xcframework' build/proof/frameworks.log
if [[ ${1:-all} == export ]]; then exit 0; fi
# Package a clean Xcode project before generating build output and test a relocated copy.
# Game data and the native framework must be usable without a local Godot installation.
if [[ ${GITHUB_ACTIONS:-false} == true ]]; then
    (cd build && zip -qry Heavenspire-Xcode.zip ios -x 'ios/*visionos*' '*/xcuserdata/*' '*/.DS_Store')
    isolated=$(mktemp -d "$RUNNER_TEMP/Heavenspire.XXXXXX")
    ditto -x -k build/Heavenspire-Xcode.zip "$isolated"
    ln -s "$PWD/build/proof" "$isolated/proof"
    out="$isolated/ios"
fi
cd "$out"
build_app() {
    local sdk="$1" dest="$2" output="$3" arch="$4"
    xcodebuild -project Heavenspire.xcodeproj -scheme Heavenspire -configuration Release \
        -sdk "$sdk" -destination "$dest" -derivedDataPath "$out/DerivedData" \
        CODE_SIGN_IDENTITY= CODE_SIGNING_ALLOWED=NO CODE_SIGNING_REQUIRED=NO DEVELOPMENT_TEAM= \
        ARCHS="$arch" CONFIGURATION_BUILD_DIR="$out/$output" build > "../proof/$sdk.log" 2>&1 || {
            grep -iE -A 4 'error:|undefined symbols|failed|^ld:' "../proof/$sdk.log" | tail -60 | cut -c1-450 || true
            exit 1
        }
    test -x "$output/Heavenspire.app/Heavenspire"
    test -d "$output/Heavenspire.app/Frameworks"
}
build_app iphoneos 'generic/platform=iOS' device arm64
mkdir -p Payload
ditto device/Heavenspire.app Payload/Heavenspire.app
test "$(plutil -extract CFBundleIdentifier raw Payload/Heavenspire.app/Info.plist)" = game.hanul.heavenspire
zip -qry "$build_dir/Heavenspire-iOS-arm64-unsigned.ipa" Payload
# 4.7.2 mono advertises a universal simulator library in Info.plist but actually
# ships an x86_64-only .a. Read the library rather than guessing from the host.
simlib=(Heavenspire.xcframework/*-simulator/libgodot.a)
archs=$(xcrun lipo -archs "${simlib[0]}")
echo "Godot Simulator architectures $archs"
case " $archs " in
    *" $(uname -m) "*) simarch=$(uname -m) ;;
    *" x86_64 "*) simarch=x86_64 ;;
    *) echo "No compatible simulator slice"; exit 1 ;;
esac
xcrun simctl list runtimes
build_app iphonesimulator 'generic/platform=iOS Simulator' sim "$simarch"
device=$(xcrun simctl list devices available -j | python3 -c '
import sys,json
phones = [p for r,ds in json.load(sys.stdin)["devices"].items() if "iOS" in r for p in ds if p["name"].startswith("iPhone")]
print(phones[-1]["udid"])')
xcrun simctl bootstatus "$device" -b
trap 'xcrun simctl shutdown "$device" || true' EXIT
xcrun simctl install "$device" sim/Heavenspire.app
app=game.hanul.heavenspire
data=$(xcrun simctl get_app_container "$device" "$app" data)
# The Rosetta simulator may still show the splash screen after 30 seconds.
# Use the game's own completed frames and a new save slot for this run.
run=smoke-$(uuidgen)
check_scene() {
    local name="$1" pid frame="" until_time
    shift
    pid=$(xcrun simctl launch --stdout="$out/../proof/$name-stdout.log" --stderr="$out/../proof/$name-stderr.log" \
        "$device" "$app" -- "$@" | awk 'END {print $NF}')
    echo "Waiting for $name from process $pid"
    until_time=$((SECONDS + 360))
    while (( SECONDS < until_time )); do
        frame=$(find "$data" -type f -name "$run-$name.png" -print)
        # Godot can exit normally immediately after writing the PNG.
        if [[ -s "$frame" && $(tail -c 8 "$frame" | head -c 4) == IEND ]]; then break; fi
        if ! kill -0 "$pid" 2>/dev/null; then
            frame=$(find "$data" -type f -name "$run-$name.png" -print)
            break
        fi
        sleep 3
    done
    if [[ ! -s "$frame" || $(tail -c 8 "$frame" | head -c 4) != IEND ]]; then
        xcrun simctl io "$device" screenshot "../proof/$name-failure.png" || true
        find "$data" -type f \( -name errors.log -o -name crash.log \) -exec tail -40 {} \;
        echo "Missing finished $name frame"
        return 1
    fi
    cp "$frame" "../proof/$name.png"
    sips -g pixelWidth -g pixelHeight "../proof/$name.png"
    python3 - "../proof/$name.png" <<'PY'
from pathlib import Path
import struct, sys
width, height = struct.unpack('>II', Path(sys.argv[1]).read_bytes()[16:24])
if not 0 < width < height:
    raise SystemExit(f'Expected a portrait phone frame, got {width} x {height}')
PY
    if grep -Ei 'unhandled exception|Exception:|failed to load project assembly|missing (UI picture|sound)|Program linking failed|Shader compilation failed' "../proof/$name-"{stdout,stderr}.log; then
        return 1
    fi
    if kill -0 "$pid" 2>/dev/null; then xcrun simctl terminate "$device" "$app" || true; fi
}
check_scene title "--title-screenshot=user://$run-title.png" --screenshot-frame=12
check_scene battle --skirmish --seed=42 --terrain=plain --hour=13 \
    "--screenshot=user://$run-battle.png" --screenshot-tick=60
check_scene campaign --campaign --scenario=border --speed=0 --seed=3 --fast-forward=300 \
    "--save=$run" "--map-screenshot=user://$run-campaign.png" --screenshot-frame=12
save=$(find "$data" -type f -name "$run.hsav" -print)
test -s "$save"
# Read the CampaignSaveFile header. A non-empty file alone doesn't prove that the simulation ran.
python3 - "$save" <<'PY'
import struct, sys
with open(sys.argv[1], 'rb') as f:
    def skip_string():
        f.seek(struct.unpack('<I', f.read(4))[0], 1)
    if f.read(4) != b'HNSV':
        raise SystemExit('Not a campaign save')
    f.read(4)  # version
    for _ in range(3):  # scenario and both factions
        skip_string()
    seed, faction, hero = struct.unpack('<Qii', f.read(16))
    for _ in range(4):  # content version, title, subtitle and timestamp
        skip_string()
    tick, = struct.unpack('<i', f.read(4))
    print(f'iPhone save seed={seed} tick={tick}')
    if (seed, tick) != (3, 300):
        raise SystemExit('Unexpected campaign state')
PY
