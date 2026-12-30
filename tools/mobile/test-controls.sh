#!/usr/bin/env bash
# Exercise real multi-touch events, then save and reload on an isolated campaign.
# Run after importing client/ and building the Debug assembly on Linux.
set -euo pipefail
cd "$(dirname "$0")/../.."
: "${GODOT:?Point GODOT to the .NET editor executable}"
mkdir -p build
suite=$(mktemp -d "$PWD/build/phone-tests.XXXXXX")
echo "Screenshots and isolated saves in $suite"
run_scene() {
    local driver=$1 name=$2
    shift 2
    export HANUL_SCREENSHOTS="$suite/$name"
    export XDG_DATA_HOME="$HANUL_SCREENSHOTS/user"
    mkdir -p "$XDG_DATA_HOME/Heavenspire"
    printf '[display]\nlow_graphics=false\nbalanced_spatial=false\nvsync=false\nframe_cap=0\n' \
        > "$XDG_DATA_HOME/Heavenspire/settings.cfg"
    local log="$HANUL_SCREENSHOTS/test.log"
    timeout 180 xvfb-run -a -s '-screen 0 1920x1080x24' "$GODOT" --path client \
        --audio-driver Dummy --rendering-driver opengl3 --fixed-fps 30 \
        --script "$PWD/tools/mobile/$driver.gd" -- --touch --lang=ko "$@" > "$log" 2>&1 || {
        tail -25 "$log"
        exit 1
    }
    if grep -E 'TOUCH FAILED|ERROR:|Exception:' "$log"; then exit 1; fi
    if [[ "$driver" != gesture-smoke ]]; then grep -F 'Phone shortcuts opened' "$log" >/dev/null; fi
    grep -F 'TOUCH PASSED' "$log"
}
run_scene gesture-smoke gestures
run_scene touch-smoke skirmish
grep -F 'Phone control guide opened' "$suite/skirmish/test.log" >/dev/null
run_scene save-smoke campaign --campaign --speed=0 --scenario=border --seed=3 --fast-forward=300
test -s "$suite/campaign/user/Heavenspire/saves/quick.hsav"
