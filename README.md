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

## 원칙

- 시뮬레이션 코드(`sim/`)에는 `float`/`double`, 시스템 시간, 정렬되지 않은 Dictionary 순회가 없다. 모든 수치는 `Fix64`, 모든 난수는 월드의 `DeterministicRandom`에서만 나온다.
- 콘텐츠는 코드가 아니라 데이터다. 문화, 병종, 사건, 지역은 `content/` 아래 JSON이고, 코드는 틀만 만든다.
- 서버 권위. 클라이언트는 입력만 보내고, 모든 결과는 서버 시뮬레이션에서 나온다.
