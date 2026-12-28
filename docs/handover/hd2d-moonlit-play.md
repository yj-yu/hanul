# 달빛 나루의 본편 적용과 녹화

2026-12-13 · 기준 커밋 `befabcb399c6bc9135ad2b33d5258874d6517377` · Godot 4.7.2 .NET Compatibility · .NET SDK 8.0.428

## 적용 범위

- 마을에서는 지붕 아래의 등불과 가판대 불빛이 노면을 비춘다. 카메라와 장군이 움직이면 월드 좌표에 놓인 반딧불이 장군 주변에서 흩어진다. 발밑 금색 표식은 다리 높이를 따르고 건물에 가려진다. 실내와 야외 필드에는 마을용 보정을 적용하지 않는다.
- 전장은 바닥의 물 영역에 달빛을 더하고, 기존에 보이는 병사의 도하 물보라 이벤트 최대 8개를 바탕으로 물결을 그린다. 여울 표지등은 기존 조명 풀을 공유한다. 낮은 시점에서 달과 산의 방향을 카메라 방위각에 맞춘다.
- 기존 시뮬레이션과 시간 제어를 유지한다. 실험 씬의 시간 역전은 본편에 연결하지 않았다. Light에서 마을의 추가 발광 효과와 반딧불을 끄며 기본 전장 선택은 기존과 같은 2D다.

## 녹화 재현

저장소 루트에서 실행한다. Linux의 예시이며 `GODOT`에는 .NET 버전의 실행 파일 절대 경로를 쓴다. 그래픽 디스플레이가 필요하다. 별도 프로필로 기존 세이브와 키 설정을 보호한다.

```bash
dotnet build client
work=$(mktemp -d)
export XDG_DATA_HOME="$work/data"
mkdir -p "$XDG_DATA_HOME/Heavenspire"
printf '[display]\nlow_graphics=false\nbalanced_spatial=true\nvsync=false\n' > "$XDG_DATA_HOME/Heavenspire/settings.cfg"
driver="$PWD/tools/hd2d/play_capture.gd"
"$GODOT" --path client --fixed-fps 24 --write-movie "$work/town.avi" --script "$driver" -- \
  --campaign --hero=core:culture/misttower --scenario=five_continents --seed=3 \
  --town-season=spring --walk=cheonghahyeon:square --town-zoom=1.6
"$GODOT" --path client --fixed-fps 24 --write-movie "$work/battle.avi" --script "$driver" -- \
  --skirmish --hd2d-battle --scale=2 --terrain=river --seed=7 --hour=21 \
  --weather=clear --look=104,63 --zoom=0.9
bash tools/hd2d/encode_play.sh "$work/town.avi" "$work/battle.avi" "$work/hanul.mp4"
```

두 번의 독립 실행을 이어 붙인다. 녹화 스크립트는 기본 Main 씬을 로드하고 Input.parse_input_event로 키를 보낸다. 마을은 Space로 시간을 재개한 뒤 D, A, W로 이동한다. 전장은 여울에 카메라를 놓고 F1으로 돌격 명령을 내린다. O로 2배속으로 바꾸고 F8과 대괄호로 시점을 바꾼다. 플레이 영상을 만들 때 자동 전투 옵션은 쓰지 않는다. 24 fps는 녹화 출력 규격이다. 소프트웨어 렌더링에서 실시간 성능은 별도 측정이 필요하다.

## 검증 기록과 다음 점검

- 빌드 경고와 오류 0건. `dotnet test sim/Hanul.Sim.Tests --filter 'FullyQualifiedName~DeterminismTests|FullyQualifiedName~GrandBattleTests'` 11개 통과.
- 영상과 별도로 동일 AI 입력의 강 전장을 두 렌더러로 비교했다. `--fixed-fps 10 -- --skirmish --autoplay --scale=2 --terrain=river --seed=7 --hour=21 --weather=clear --look=100,63 --screenshot-tick=140 --screenshot=/tmp/shot.png`에 각각 `--flat-battle`, `--hd2d-battle`을 추가했다. 둘 다 141틱에서 상태 해시 `70ab8c9dbcdb6cfe`를 기록했다.
- 다음 검증 대상으로 비와 눈, 시간대 경계에서의 전환, 저사양 모드 변경, 시야를 가리는 처마, 밀집 도하와 초저각 카메라의 전경을 우선한다. 실제 GPU에서 프레임 시간 분포를 별도 확인한다.
