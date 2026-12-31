"""Build the rolling download list from the assets actually on this release."""
import json
import re
import sys

REPO = "https://github.com/yj-yu/hanul"
ASSETS = REPO + "/releases/download/latest/"
MOBILE = re.compile(r"Heavenspire-mobile-v(\d+)\.(\d+)\.(\d+)\.sha256")


def notes(sha, assets):
    if not re.fullmatch(r"[0-9a-f]{40}", sha):
        raise ValueError("Expected a full commit ID")
    files = {a["name"] for a in assets if a.get("state") == "uploaded" and a["size"] > 0}
    root = f"{REPO}/blob/{sha}"
    media = f"https://raw.githubusercontent.com/yj-yu/hanul/{sha}/docs/media"
    lines = ["## 천추 · 휴대폰에서 플레이하기", ""]

    def link(title, name):
        return f"[{title}]({ASSETS}{name})"

    def matches(pattern):
        return sorted(name for name in files if re.fullmatch(pattern, name))

    # The desktop and mobile builds are released independently. Never infer a
    # phone package name from today's desktop SHA or a not-yet-uploaded build.
    versions = sorted((tuple(map(int, m.groups())) for file in files
                       if (m := MOBILE.fullmatch(file))), reverse=True)
    for number in versions:
        tag = "v" + ".".join(map(str, number))
        version = re.escape(tag)
        apks = matches(rf"Heavenspire-Android-arm64-{version}-[a-f0-9]{{7,40}}\.apk")
        if not apks:
            continue
        mobile = [link("안드로이드 앱 " + tag, apks[-1])]
        for label, asset in (("세로 플레이 영상", f"hanul-mobile-{tag}.mp4"),
                             ("휴대폰 화면 모음", f"hanul-phone-{tag[1:]}.zip"),
                             ("웹 전투 측정 자료", f"phone-cpu-{tag}.csv"),
                             ("체크섬", f"Heavenspire-mobile-{tag}.sha256")):
            if asset in files:
                mobile.append(link(label, asset))
        lines.extend([" · ".join(mobile), ""])
        break
    lines.extend([
        "**휴대폰 웹 버전**은 받은 플레이 주소를 아이폰 Safari나 안드로이드 Chrome에서 엽니다. "
        "**캠페인 시작**에서 국경 전쟁이나 대륙 전쟁을 골라 첫 장수를 만드세요. "
        "**새 후보**로 두 인물을 비교하고 오른쪽 위에서 변경을 되돌릴 수 있습니다. "
        "이 브라우저에 캠페인 세 개와 **빠른 전투** 한 건이 따로 저장됩니다.", "",
        "**기기용 게임**에서는 **빠른 전투 → 전투 시작**을 누르세요. "
        "스틱을 끌면서 공격하고 **지휘**에서 부대를 고릅니다. "
        "**새 여정 시작 → 군주로 통치 → 장수 만들기**에서는 첫 지휘관을 직접 임명합니다.", "",
        "<p>", *[f'  <img src="{media}/phone-{name}.png" alt="{alt}" width="31%">'
                 for name, alt in (("title", "첫 화면"), ("action", "장수 조작"), ("orders", "부대 지휘"))],
        "</p>", "",
        f"[설치와 터치 조작]({root}/docs/mobile.md) · [장수 비율 비교]({media}/phone-characters.png) · "
        f"[후보 비교]({media}/phone-compare.png) · [행군 계획]({media}/phone-march.png) · "
        f"[브라우저용 빌드]({root}/tools/phone/skirmish/source/README.md)", "",
        "Android 7 이상, ARM64, OpenGL ES 3 기기에서 APK를 설치하세요. 업데이트 시 기존 앱과 데이터를 유지하세요.", "",
    ])
    for number in versions:
        tag = "v" + ".".join(map(str, number))
        projects = matches(rf"Heavenspire-Xcode-{re.escape(tag)}-\d+\.zip")
        if not projects:
            continue
        project = max(projects, key=lambda p: int(p.rsplit("-", 1)[1][:-4]))
        ipa = project.replace("Xcode", "iOS-arm64-unsigned")[:-4] + ".ipa"
        lines.extend(["**아이폰에 직접 설치**하려면 Mac에서 " + link("Xcode 프로젝트 " + tag, project)
                      + "를 풀고 본인의 Apple 개발 팀을 선택해 서명하세요. "
                      + ((link("서명 전 IPA", ipa) + "는 Safari에서 직접 설치할 수 없습니다.") if ipa in files else ""), ""])
        break
    desktop = []
    for name, prefix in (("Windows", "Hanul-windows-x86_64"), ("macOS", "Hanul-macos-universal"),
                         ("Linux", "Hanul-linux-x86_64"), ("Windows 체험판", "Heavenspire-Demo-windows-x86_64")):
        packages = matches(rf"{prefix}-v[0-9.]+-\d{{8}}-{sha[:7]}\.zip")
        if packages:
            desktop.append(link(name, packages[-1]))
    if desktop:
        lines.extend(["### PC에서 플레이하기", "", " · ".join(desktop), "",
                      "새 폴더에 압축을 풀고 Windows는 `Hanul.exe`, macOS는 `Heavenspire.app`, "
                      "Linux는 `Hanul.x86_64`를 실행하세요. .NET 런타임이 포함되어 있습니다. "
                      "macOS 빌드는 임시 서명되어 있고 공증 전입니다.", ""])
    lines.append(f"[소스 {sha[:7]}]({REPO}/commit/{sha}) · [조작과 실행 옵션]({root}/README.md)")
    return "\n".join(lines)


if __name__ == "__main__":
    print(notes(sys.argv[1], json.load(sys.stdin)["assets"]))
