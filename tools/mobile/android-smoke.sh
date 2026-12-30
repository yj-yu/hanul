#!/usr/bin/env bash
# Test the installed release using Android touch events.
set -euo pipefail
cd "$(dirname "$0")/../.."
app=game.hanul.heavenspire
mkdir -p build/proof
snap() {
    adb exec-out screencap -p > "build/proof/$1.png"
    adb shell pidof "$app" | grep -q '[0-9]'
    test "$(wc -c < "build/proof/$1.png")" -gt 120000
}
trap 'adb logcat -d > build/proof/logcat.txt; grep -E "Godot Engine|Hanul.Client|FATAL EXCEPTION|Exception:|ERROR:|Fatal signal" build/proof/logcat.txt | tail -60 | cut -c1-380 || true' EXIT
adb wait-for-device
adb shell settings put secure immersive_mode_confirmations confirmed
adb shell wm size 720x1280
adb shell settings put system accelerometer_rotation 0
adb shell settings put system user_rotation 1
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
adb shell dumpsys window windows > build/proof/focus.txt
if grep -F 'mCurrentFocus=' build/proof/focus.txt | grep -F 'Application Not Responding: com.android.launcher3}'; then
    adb shell am force-stop com.android.launcher3
    sleep 4
fi
adb shell dumpsys window windows | grep -F 'mCurrentFocus=' | grep -F "$app"
snap title
adb shell input tap 1070 620
wait_for_marker "Phone control guide opened"
sleep 3
snap guide
adb shell input tap 632 610
sleep 2
adb shell input tap 1070 336
sleep 6
snap setup
adb shell input tap 846 588
wait_for_marker "Phone scene res://scenes/Battle.tscn"
wait_for_marker "Phone deck "
sleep 12
snap battle
# System cutouts can shift the stick even on a landscape 1280 x 720 emulator.
read -r left right < <(adb logcat -d -s godot | tr -d '\r' | awk '/Phone deck / { l=$(NF-1); r=$NF } END { print l,r }')
(( left >= 0 && left <= 50 && right >= 590 && right <= 640 ))
adb shell input swipe "$((134+left*2))" 534 "$((212+left*2))" 492 1100
adb shell input tap "$((right*2-96))" 532
sleep 3
snap action
adb shell input tap "$((46+left*2))" 292
wait_for_marker "Phone shortcuts opened"
sleep 4
snap menu
adb logcat -d > build/proof/logcat.txt
if grep -Ei 'godot *:.*(ERROR:|Exception:|Program linking failed|failed to load project assembly|Missing (UI picture|sound))|Fatal signal|FATAL EXCEPTION|ANR in game\.hanul\.heavenspire|Application Not Responding: game\.hanul\.heavenspire' build/proof/logcat.txt; then exit 1; fi
grep -iq 'Godot Engine' build/proof/logcat.txt
