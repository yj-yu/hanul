# 천추 · HEAVENSPIRE

> 코드명 한울(Hanul). 저장소와 코드 이름은 그대로 두고, 플레이어가 보는 제목만 천추 / HEAVENSPIRE다.

하나의 하늘 아래 일곱 문화가 싸우는 동양 판타지 전쟁 게임. 작전 지도에서 세력을 움직이고, 전장에서는 내 장군이 되어 직접 싸운다.
도트 그래픽, 실시간 멀티플레이, 데이터로 끝없이 넓어지는 세계. 스팀 출시를 목표로 한다.

| 문서 | 내용 |
| --- | --- |
| [세계관 바이블](docs/hanul-world-bible.md) | 일곱 문화, 맥과 혈, 천추와 별조각, 인물, 아트와 음악 방향 |
| [게임 기획서](docs/hanul-game-design.md) | 역할, 작전 지도, 전투, 결투, 가문, 시대 주기, 수익 모델, 로드맵 |
| [기술 설계서](docs/hanul-tech-design.md) | 결정론 시뮬레이션, 서버 역할, 네트워크, 콘텐츠 팩, 파이프라인, CI |

## 저장소 구조

```
sim/        Hanul.Sim        엔진 독립 결정론 시뮬레이션 코어 (Fix64, 난수, 명령 큐, 상태 해시, 전투 규칙)
            Hanul.Sim.Tests  결정론·수치 테스트
shared/     Hanul.Shared     클라이언트와 서버가 함께 쓰는 프로토콜 타입
server/     Hanul.Server     전용 서버 하나의 바이너리 (--role gateway|zone|battle|director|all)
client/     Hanul.Client     Godot 4 (.NET) 클라이언트, 640×360 정수 배율 도트
bot/        Hanul.Bot        부하 테스트용 봇 클라이언트
content/    core/            기본 콘텐츠 팩(JSON), schema/ 콘텐츠 스키마
tools/      sprite-export, content-check 등 파이프라인 도구
infra/      docker-compose(PostgreSQL, Redis, NATS), 배포 설정
docs/       기획 문서 Markdown 사본
```

## 빌드와 테스트

```bash
dotnet restore Hanul.sln
dotnet build Hanul.sln -c Release
dotnet test Hanul.sln -c Release

# 네트워크 없이 전투 2,000틱을 돌리고 상태 해시를 찍는다. 두 번 돌려 같은 값이 나와야 한다.
dotnet run --project server/Hanul.Server -- --role battle --headless-ticks 2000 --seed 42
```

클라이언트는 Godot 4 (.NET) 에디터로 `client/project.godot`를 연다.

## 플레이하기

### 휴대폰에서 플레이하기

[세로 플레이 영상](https://raw.githubusercontent.com/yj-yu/hanul/main/docs/media/hanul-mobile.mp4) · [장수 비율 비교](docs/media/phone-characters.png) · [설치와 조작](docs/mobile.md) · [최신 배포](https://github.com/yj-yu/hanul/releases/tag/latest)

**아이폰과 안드로이드 웹**에서 받은 플레이 주소를 열고 **캠페인 시작**을 누른다. 국경 전쟁은 2개국과 10개 고을, 대륙 전쟁은 7개국과 60개 고을로 시작한다. 내 장수를 만들어 군단을 지휘하고 내정, 등용, 연구와 외교로 나라를 키운다. 캠페인 세 개와 빠른 전투 하나를 같은 브라우저에 보관한다. [웹 버전 안내와 빌드](tools/phone/skirmish/source/README.md)

**기기용 게임**은 세로 화면에서 **새 여정 시작 → 군주로 통치 → 장수 만들기**로 첫 지휘관을 정한다. **장수로 살기**로 개인 여정을 시작할 수도 있다. 바로 싸우려면 **빠른 전투 → 전투 시작**을 누른다.

<p>
  <img src="docs/media/phone-draft.png" width="32%" alt="첫 지휘관의 능력 배분">
  <img src="docs/media/phone-company.png" width="32%" alt="부대와 행군지 고르기">
  <img src="docs/media/phone-officers.png" width="32%" alt="장수의 다섯 능력치 비교">
</p>

안드로이드는 ARM64 APK를 설치한다. 아이폰에서 장수 여정까지 진행하려면 [개인 플레이 호스트](tools/phone/README.md)의 주소를 Safari에서 열거나 Mac의 Xcode에서 본인의 Apple 개발 팀으로 서명해 설치한다.

### 1. 그냥 받아서 실행 (설치 없음)

`main`에 푸시될 때마다 [export 워크플로](../../actions/workflows/export.yml)가 Windows/macOS/Linux 빌드를 만든다.
[Releases의 `latest`](../../releases/tag/latest)에서 OS에 맞는 zip을 받아 풀고 실행하면 된다
(Windows `Hanul.exe`, macOS `Heavenspire.app`, Linux `Hanul.x86_64`). .NET 런타임은 빌드에 들어 있다.
macOS 빌드는 임시(ad hoc) 서명만 되어 있고 공증은 아직이다. 처음 열 때 막히면 `Heavenspire.app`을 우클릭 > 열기, 또는 시스템 설정 > 개인정보 보호 및 보안 > "그래도 열기". "손상되었기 때문에 열 수 없습니다"가 뜨면 압축을 푼 폴더에서 터미널로 `xattr -cr Heavenspire.app`을 실행한 뒤 다시 연다.

### 2. 소스에서 실행 (개발용)

필요한 것: [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0), [Godot 4.7.2 **.NET** 판](https://godotengine.org/download)(이름에 `mono`가 붙은 쪽).

```bash
git clone https://github.com/yj-yu/hanul && cd hanul
dotnet build Hanul.sln -c Release        # 시뮬·서버
# Godot .NET 에디터로 client/project.godot 을 열고 F5, 또는:
godot --path client                      # 타이틀 화면
godot --path client -- --campaign --scenario=border --seed=7          # 궁정(세력) 플레이
godot --path client -- --campaign --scenario=border --seed=7 --hero   # 입지전: 떠돌이 영웅 한 사람
godot --path client -- --skirmish                                     # 전투만
godot --path client -- --skirmish --hd2d-battle --terrain=hills         # 실험용 3D 전장 지형
godot --path client -- --campaign --hero --scenario=border --seed=3 --walk=0 --hd2d-town  # 실험용 3D 마을·들판·여행로
```

`--hd2d-town`을 켜고 세계 지도에서 `들판 탐험`을 열면 고을 주변과 여행로도 같은 3D 시점으로 보인다. `--hd2d-field`는 들판과 여행로만 켠다. 저사양 설정에서는 기존 2D 화면을 사용한다.

`--scenario=border|world|five_continents`, `--culture=ID`로 세력을 고르고, `--hero=CULTURE`로 영웅의 출신을 정한다.
데스크톱 타이틀 화면에는 이어하기(저장이 있을 때) / 유세를 시작한다 / 불러오기 / 소규모 전투 / 나가기가 있다.

저장은 자동 저장(10일마다, 그리고 직접 싸우는 전투 직전), 빠른 저장(F5), 1~4번 칸으로 나뉜다. 파일은 Windows `%APPDATA%\Heavenspire\saves`, macOS `~/Library/Application Support/Heavenspire/saves`, Linux `~/.local/share/Heavenspire/saves`에 있다. 같은 폴더에 설정(`settings.cfg`)과 오류 기록(`logs/errors.log`, `logs/crash.log`)도 있다. 전체 엔진 출력이 필요한 테스트에는 `--log-file <경로>`를 사용한다. 기본은 1280×720 창 모드이고 Esc 메뉴의 설정에서 전체 화면과 음량을 바꾼다. `--load=SLOT`(auto, quick, 1~4)으로 바로 열 수도 있다.

### 조작

| 모드 | 키 |
|---|---|
| 지도(세력) | 좌클릭 부대 선택, 우클릭 행군·추격, H 정지, R 약탈, M 합류, Tab 다음 부대, C 궁정, N 내정, Space 멈춤, 1/2/3 속도, F1 도움말, Esc 메뉴(저장·불러오기·타이틀), F5 빠른 저장, F9 빠른 불러오기 |
| 지도(영웅) | 우클릭 이동(이웃 지역)·행군, B 사람 모으기, K 의뢰, J 입조, L 퇴조, Shift+O 산적행, C 곁의 사람·임무판(Tab 전환, E 길벗/임무 받기, X 내보내기/포기, S 의형제, W 청혼) |
| 전투(장군 조작) | WASD 이동, Space 공격, Shift 돌진, Q 독전, E/R 문화 기술, T 결투 |
| 전투(부대 명령) | 1~9 부대 선택, Tab 다음, G 이동(마우스), F 공격, H 대기, B 후퇴, Z/X/C/V 횡대·종대·산개·방진, Esc 선택 해제(선택이 없으면 메뉴) |

## 원칙

- 시뮬레이션 코드(`sim/`)에는 `float`/`double`, 시스템 시간, 정렬되지 않은 Dictionary 순회가 없다. 모든 수치는 `Fix64`, 모든 난수는 월드의 `DeterministicRandom`에서만 나온다.
- 콘텐츠는 코드가 아니라 데이터다. 문화, 병종, 사건, 지역은 `content/` 아래 JSON이고, 코드는 틀만 만든다.
- 서버 권위. 클라이언트는 입력만 보내고, 모든 결과는 서버 시뮬레이션에서 나온다.
