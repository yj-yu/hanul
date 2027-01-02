#!/bin/bash
set -euo pipefail
base=$(cd "$(dirname "$0")" && pwd)
game=${1:-"$base/../../phone/skirmish/dist"}
if [[ $# == 0 && -f "$base/Game/index.html" ]];then game="$base/Game";fi
test -r "$game/index.html" && test -r "$game/_framework/blazor.boot.json" || {
  echo "Pass a built web game folder or build tools/phone/skirmish first." >&2
  exit 2
}
work=$(mktemp -d "${TMPDIR:-/tmp}/hanul-ios-web.XXXXXXXX")
device=
cleanup() {
  if [[ -n "$device" ]];then
    xcrun simctl shutdown "$device" >/dev/null 2>&1 || true
    xcrun simctl delete "$device" || true
  fi
  if [[ "$work" == */hanul-ios-web.* ]];then rm -rf -- "$work";fi
}
trap cleanup EXIT
if [[ -n "${HANUL_PROOF:-}" ]];then
  mkdir -p "$HANUL_PROOF"
  proof=$(cd "$HANUL_PROOF" && pwd)
  if [[ -e "$proof/result.txt" ]];then echo "Choose an empty HANUL_PROOF directory." >&2;exit 2;fi
else
  proof=$(mktemp -d "${TMPDIR:-/tmp}/hanul-proof.XXXXXXXX")
fi
echo "Saving screenshots in $proof"
bundle="$work/PhoneUITest.app"
mkdir -p "$bundle"
cp -R "$game" "$bundle/Game"
cp "$base/steps.js" "$bundle/"
cd "$base"
cat > "$bundle/Info.plist" <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
<key>CFBundleDisplayName</key><string>천추</string>
<key>CFBundleExecutable</key><string>PhoneUITest</string>
<key>CFBundleIdentifier</key><string>game.hanul.webplaytest</string>
<key>CFBundleName</key><string>PhoneUITest</string>
<key>CFBundlePackageType</key><string>APPL</string>
<key>CFBundleInfoDictionaryVersion</key><string>6.0</string>
<key>CFBundleShortVersionString</key><string>1.0</string>
<key>CFBundleVersion</key><string>1</string>
<key>LSRequiresIPhoneOS</key><true/>
<key>UILaunchScreen</key><dict/>
<key>UISupportedInterfaceOrientations</key><array><string>UIInterfaceOrientationPortrait</string></array>
<key>UIStatusBarHidden</key><true/>
<key>UIViewControllerBasedStatusBarAppearance</key><false/>
<key>UIDeviceFamily</key><array><integer>1</integer></array>
</dict></plist>
PLIST
sdk=$(xcrun --sdk iphonesimulator --show-sdk-path)
xcrun --sdk iphonesimulator swiftc -swift-version 5 -parse-as-library -target "$(uname -m)-apple-ios16.0-simulator" -sdk "$sdk" -framework UIKit -framework WebKit ScreenTest.swift -o "$bundle/PhoneUITest"
codesign --force -s - "$bundle"
# Never install the fixture into a developer's existing iPhone Simulator.
read -r model runtime < <(xcrun simctl list -j | python3 -c '
import sys,json
s=json.load(sys.stdin)
runtimes=[r for r in s["runtimes"] if r["isAvailable"] and ".iOS-" in r["identifier"]]
for r in sorted(runtimes,key=lambda r:tuple(map(int,r["version"].split("."))),reverse=True):
    choices=[d for d in r.get("supportedDeviceTypes",[]) if d["name"].startswith("iPhone")]
    if not choices: continue
    d=min(choices,key=lambda d:(d["name"] not in ("iPhone 14","iPhone 16e","iPhone 13"),"Max" in d["name"],d["name"]))
    print(d["identifier"],r["identifier"])
    sys.exit()
sys.exit("An iOS Simulator runtime is required.")')
echo "$model $runtime"
device=$(xcrun simctl create "Hanul Web QA $$" "$model" "$runtime")
xcrun simctl bootstatus "$device" -b
xcrun simctl install "$device" "$bundle"
app=game.hanul.webplaytest
data=$(xcrun simctl get_app_container "$device" "$app" data)
dest="$data/Documents"
xcrun simctl launch --stdout="$proof/game.log" --stderr="$proof/diagnostics.log" "$device" "$app"
end=$((SECONDS+330))
while [[ ! -s "$dest/result.txt" && SECONDS -lt end ]];do sleep 2; done
find "$dest" -type f \( -name 'snap*.png' -o -name '*.txt' \) -exec cp {} "$proof/" \;
if test -f "$proof/steps.txt";then tail -50 "$proof/steps.txt"|cut -c1-256; fi
if ! grep -q '^PASS' "$proof/result.txt" || grep -qE '^(Error |Rejected |snapshot error)' "$proof/steps.txt";then
 xcrun simctl io "$device" screenshot "$proof/failure.png" || true
 tail -12 "$proof/diagnostics.log"|cut -c1-256
 exit 1
fi
echo "Completed UI sequence."
