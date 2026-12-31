#!/usr/bin/env bash
# Test the installed release using Android touch events.
set -euo pipefail
cd "$(dirname "$0")/../.."
app=game.hanul.heavenspire
mkdir -p build/proof
snap() {
    adb exec-out screencap -p > "build/proof/$1.png"
    adb shell pidof "$app" | grep -q '[0-9]'
    # Flat menus compress far better than the battlefield. Check the frame
    # dimensions and actual scan lines instead of the compressed byte count.
    python3 - "build/proof/$1.png" <<'PY'
import struct, sys, zlib
from pathlib import Path
png = Path(sys.argv[1]).read_bytes()
assert png[:8] == b'\x89PNG\r\n\x1a\n'
width, height = struct.unpack_from('>II', png, 16)
assert (width, height) == (720, 1440), (width, height)
pos, chunks = 8, []
while pos < len(png):
    length, kind = struct.unpack_from('>I4s', png, pos)
    if kind == b'IDAT':
        chunks.append(png[pos+8:pos+8+length])
    pos += 12 + length
raw = zlib.decompress(b''.join(chunks))
stride = len(raw) // height
assert len(raw) == stride * height and stride >= width * 3
assert len({raw[i:i+stride] for i in range(0, len(raw), stride)}) > 80, 'blank phone screen'
PY
}
trap 'adb logcat -d > build/proof/logcat.txt; grep -E "Godot Engine|Hanul.Client|FATAL EXCEPTION|Exception:|ERROR:|Fatal signal" build/proof/logcat.txt | tail -60 | cut -c1-380 || true' EXIT
adb wait-for-device
adb shell settings put secure immersive_mode_confirmations confirmed
adb shell wm size 720x1440
adb shell settings put system accelerometer_rotation 0
adb shell settings put system user_rotation 0
# Let Quickstep finish its first configuration change on this cold-booted emulator.
sleep 8
adb install -r build/android/emulator.apk
adb logcat -c
adb shell am start -W -n "$app/com.godot.game.GodotAppLauncher"
wait_for_marker() {
    for i in {1..60}; do
        if adb logcat -d -s godot > build/proof/scene.log && grep -Fq "$1" build/proof/scene.log; then return; fi
        if grep -Eq 'Program linking failed|Unhandled exception|failed to load project assembly' build/proof/scene.log; then return 1; fi
        sleep 2
    done
    return 1
}
wait_for_marker "Phone scene res://scenes/Title.tscn"
sleep 9
# A cold start can leave the emulator launcher's own ANR dialog over the game.
# Dismiss only that system component. A game ANR or any other overlay must fail.
adb shell dumpsys window > build/proof/focus.txt
if grep -F 'mCurrentFocus=' build/proof/focus.txt | grep -F 'Application Not Responding: com.android.launcher3}'; then
    adb shell am force-stop com.android.launcher3
    sleep 4
fi
adb shell dumpsys window | grep -F 'mCurrentFocus=' | grep -F "$app"
wait_for_marker "Portrait layout 360 x"
# Coordinates are phone points in the game's safe rectangle. Account for
# status/navigation bars on Android images with different system cutouts.
read -r top bottom < <(adb logcat -d -s godot | tr -d '\r' | awk '/Portrait layout 360 x/ { edge=$NF } END {split(edge,v,/\.\./); print v[1],v[2]}')
(( top >= 0 && top <= 65 && bottom > 600 && bottom <= 720 ))
press() { adb shell input tap "$(($1 * 2))" "$(($2 * 2))"; }
snap title
press 311 "$((bottom-34))"
wait_for_marker "Phone control guide opened"
sleep 3
snap guide
press 180 "$((bottom-42))"
sleep 3
press 87 "$((bottom-128))"
sleep 6
snap setup
press 182 "$((bottom-44))"
wait_for_marker "Portrait scene res://scenes/Battle.tscn"
sleep 10
snap battle
adb shell input swipe 162 "$(((bottom-83)*2))" 240 "$(((bottom-110)*2))" 1100
press 299 "$((bottom-58))"
sleep 3
snap action
press 55 "$((bottom-229))"
wait_for_marker "Portrait orders True"
sleep 2
snap orders
press 62 "$((bottom-128))"
press 62 "$((bottom-75))"
sleep 2
press 226 "$((top+244))"
press 26 "$((top+31))"
wait_for_marker "Portrait menu opened"
sleep 3
snap menu
adb logcat -d > build/proof/logcat.txt
if grep -Ei 'godot *:.*(ERROR:|Exception:|Program linking failed|failed to load project assembly|Missing (UI picture|sound))|Fatal signal|FATAL EXCEPTION|ANR in game\.hanul\.heavenspire|Application Not Responding: game\.hanul\.heavenspire' build/proof/logcat.txt; then exit 1; fi
grep -iq 'Godot Engine' build/proof/logcat.txt
