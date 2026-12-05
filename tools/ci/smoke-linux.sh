#!/usr/bin/env bash
# Run from the repository root, after exporting the Linux client and installing xvfb.
set -euo pipefail
cd build/linux
chmod +x Hanul.x86_64
rm -f ../smoke.png
LIBGL_ALWAYS_SOFTWARE=1 timeout 300 xvfb-run -a -s "-screen 0 1280x720x24" ./Hanul.x86_64 --rendering-driver opengl3 --audio-driver Dummy -- --campaign --scenario=border --seed=3 --fast-forward=300 --map-screenshot=../smoke.png --screenshot-frame=8 2>&1 | tee ../smoke.log
test -s ../smoke.png
# An asset the build cannot read is a broken release even when it boots.
if grep -E "Missing (UI picture|sound|music|key art|portrait)|Could not (load|decode)|Exception" ../smoke.log; then
  echo "::error::the exported build could not read some of its assets"
  exit 1
fi
