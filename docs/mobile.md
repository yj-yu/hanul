# 천추를 휴대폰에서 플레이하기

[최신 버전 받기](https://github.com/yj-yu/hanul/releases/tag/latest) · [터치 플레이 영상](https://raw.githubusercontent.com/yj-yu/hanul/main/docs/media/hanul-mobile.mp4)

## 안드로이드

1. 휴대폰에서 최신 릴리스의 **Assets**를 펼치고 `Heavenspire-Android-arm64-…apk`를 받는다. 64비트 ARM 앱을 실행할 수 있는 Android 7.0 이상과 OpenGL ES 3 지원이 필요하다.
2. 파일 앱의 다운로드 폴더에서 APK를 연다. 설치 권한 안내가 나오면 파일을 연 앱에만 권한을 허용한다. 설치를 끝내고 해당 권한을 다시 끌 수 있다.
3. **Heavenspire**를 열고 가로로 든다. 처음 그림과 데이터를 준비하는 동안 잠시 기다린다. 업데이트할 때는 기존 앱을 지우지 않고 새 APK를 덮어 설치해야 기기에 저장된 진행 상황이 유지된다.

배포 APK의 서명 인증서 SHA-256 지문은 다음과 같다.

```
E3:0C:A7:CE:7D:FD:86:6B:53:DC:01:26:D9:C5:3D:90:7B:59:30:97:89:E4:FB:07:67:2E:8F:7F:5F:75:21:49
```

## 아이폰

**개인 플레이 링크가 있다면** Safari에서 열고 **플레이**를 누른다. 공유 메뉴의 **홈 화면에 추가**를 선택하면 아이콘으로 다시 열 수 있다. 이 방식은 개인 호스트가 실행 중이어야 하고 한 기기에서만 이용할 수 있다. 소리는 전달되지 않는다. [개인 호스트 설정](../tools/phone/README.md)

**기기용 앱**은 iOS 15 이상과 Apple 서명이 필요하다. 릴리스에서 `unsigned`로 표시한 IPA는 서명 전 패키지이므로 Safari에서 파일을 눌러 바로 설치할 수 없다. 개인 팀 서명은 주기적으로 갱신해야 한다.

### Mac에서 아이폰으로 앱 실행하기

1. 릴리스에 `Heavenspire-Xcode-…zip`이 있으면 Mac에서 풀고 `ios/Heavenspire.xcodeproj`를 Xcode로 연다. 게임 코드와 데이터를 포함하므로 별도로 Godot과 .NET을 설치할 필요가 없다. 직접 프로젝트를 만들려면 아래의 iOS 빌드 과정을 따른다.
2. Xcode의 **Settings → Accounts** 또는 **Apple Accounts**에 본인의 Apple 계정을 추가한다. 프로젝트의 **Heavenspire** 타깃에서 **Signing & Capabilities → Automatically manage signing**을 켜고 **Team**에 본인의 개인 팀이나 개발 팀을 지정한다. 내보낼 때 넣은 팀 값은 임시 값이다.
3. 번들 ID를 등록할 수 없다는 오류가 나오면 본인만 쓰는 고유한 ID를 입력한다. 같은 폰에 이후 버전을 설치할 때도 동일한 팀과 ID를 유지한다.
4. 아이폰을 Mac과 연결하고 기기를 신뢰한 뒤 실행 대상으로 선택한다. 기기에서 요청하면 개발자 모드를 켠다. **Product → Run**으로 실행한다.

## 터치로 시작하기

가볍게 익히려면 **소규모 전투**를 누르고 **시작한다**를 선택한다. 긴 이야기는 **유세를 시작한다**로 들어간다.

| 하고 싶은 일 | 기기용 앱 조작 |
| --- | --- |
| 항목 선택, 지도 명령 | 한 번 누르면 선택하고 길게 누르면 명령한다. |
| 지도 이동과 확대 | 한 손가락으로 끌고 두 손가락을 벌리거나 오므린다. |
| 장군 조작 | 왼쪽 스틱으로 이동하면서 오른쪽 공격, 돌진, 기술 버튼을 누른다. |
| 부대 지휘 | 지휘를 누르면 조작판이 접히고 부대 패널이 나타난다. |
| 화면 가림 해소 | 왼쪽 **−** 로 접고 **•••** 로 다시 펼친다. |
| 방향키 전환 | 스틱 위의 **W** 버튼으로 이동 키와 방향키를 바꾼다. |
| 저장과 불러오기 | 캠페인에서 **☰** 를 열어 저장 또는 불러오기를 누른다. |

브라우저에서는 **전환**으로 부대를 지휘하고 **행동**으로 기술 1을 쓴다. **☰**에서 나머지 기술, 전투 정지, 저장과 불러오기를 선택할 수 있다. **전체 화면**을 지원하지 않는 경우에도 왼쪽 위의 확대 버튼으로 양쪽 조작판을 접을 수 있다.

앱과 개인 호스트는 저장 공간이 서로 다르다. 같은 기기에서도 앱을 삭제하면 로컬 저장이 사라질 수 있다. 앱은 기본 콘텐츠와 대화 데이터를 내장한다. 협동 접속 등 네트워크 기능을 제외한 기본 플레이는 오프라인으로 가능하다.

## 직접 빌드하기

[모바일 검증 워크플로](../.github/workflows/mobile.yml)는 별도 체크아웃에서 Godot 4.7.2 .NET과 같은 버전의 내보내기 템플릿을 설치한다. .NET 8 및 9 SDK가 필요하다. 모바일 빌드용 복사본의 `global.json`에서 SDK 기준 버전을 `9.0.100`으로 설정한다. 데스크톱 개발에는 기존 .NET 8 설정을 유지한다. `GODOT`은 에디터 실행 파일의 절대 경로다.

### Android

Linux에서 JDK 21, Android SDK 및 Build Tools 36을 설치한다. `ANDROID_HOME`과 `JAVA_HOME`을 지정하고 Build Tools 디렉터리를 `PATH`에 추가한다.

```sh
bash tools/mobile/android.sh arm64-v8a
bash tools/mobile/sign-android.sh build/android/Heavenspire-arm64-v8a.apk build/android/release.apk
```

두 번째 명령에는 `HANUL_KEYSTORE`, `HANUL_KEY_ALIAS`, `HANUL_KEY_PASSWORD_FILE`이 필요하다. 키 저장소와 암호 파일은 저장소 바깥에 보관한다. 테스트 빌드는 별도 키를 사용한다. 같은 앱을 업데이트하려면 기존 배포 서명을 유지하고 버전 코드를 올려야 한다.

### iOS

Mac에서 Xcode와 iPhone 시뮬레이터 런타임을 설치한다. `bash tools/mobile/ios.sh`가 기기용 앱, 서명 전 IPA와 시뮬레이터용 앱을 만든다. 시뮬레이터의 화면과 실행 로그는 `build/proof`에 남는다.

기기에서 실행하려면 위의 Mac 설치 절차에서 직접 생성한 `build/ios/Heavenspire.xcodeproj`를 사용한다. 시뮬레이터용 라이브러리의 아키텍처는 실제 파일을 검사해 선택한다.

### 회귀 검사

Linux에서 .NET 8, Xvfb와 편집기의 경로를 지정한 `GODOT` 환경 변수를 준비한다. 다음 명령은 게임과 같은 터치 이벤트로 이동과 공격을 동시에 입력하고, 별도 캠페인에서 빠른 저장 후 불러오기까지 확인한다. 임시 저장 파일과 화면은 `build/phone-tests.*`에 남는다.

```sh
"$GODOT" --headless --path client --import
dotnet build client/Hanul.Client.csproj -p:BundleHanulContent=true
bash tools/mobile/test-controls.sh
```

Android는 x86_64 에뮬레이터에서 앱을 설치하고 화면을 터치해 전투를 연다. 기기용 ARM64 APK는 내장 런타임, 게임 데이터, 파일 정렬과 서명을 검사한다. iOS는 기기용 ARM64 앱과 별개로 동일한 소스의 시뮬레이터 빌드를 실행한다. 실제 기기의 발열과 프레임 속도는 기종별로 확인해야 한다.
