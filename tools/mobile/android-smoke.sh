#!/usr/bin/env bash
# Test the installed release using Android touch events.
set -euo pipefail
cd "$(dirname "$0")/../.."
app=game.hanul.heavenspire
mkdir -p build/proof
snap() {
    adb exec-out screencap -p > "build/proof/$1.png"
    adb shell pidof "$app" | grep -q '[0-9]'
}
trap 'adb logcat -d > build/proof/logcat.txt; grep -E "Godot Engine|Hanul.Client|FATAL EXCEPTION|Exception:|ERROR:|Fatal signal" build/proof/logcat.txt | tail -60 | cut -c1-380 || true' EXIT
adb wait-for-device
adb shell wm size 720x1280
adb shell settings put system accelerometer_rotation 0
adb shell settings put system user_rotation 1
adb install -r build/android/emulator.apk
adb logcat -c
adb shell am start -W -n "$app/com.godot.game.GodotAppLauncher"
sleep 26
snap title
adb shell input tap 1070 336
sleep 6
snap setup
adb shell input tap 846 588
sleep 24
snap battle
adb shell input swipe 134 534 212 492 1100
adb shell input tap 1184 532
sleep 3
snap action
adb shell input tap 46 292
sleep 3
snap menu
adb logcat -d > build/proof/logcat.txt
if grep -Eq 'Unhandled exception|Exception: .*Hanul\.|failed to load project assembly|Missing (UI picture|sound)|Fatal signal|FATAL EXCEPTION' build/proof/logcat.txt; then exit 1; fi
grep -iq 'Godot Engine' build/proof/logcat.txt
