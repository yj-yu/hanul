# 천추의 새벽과 길가 풍경

[게임에 들어가는 원본](../../../client/assets/hd2d/journey)은 PNG 네 장과 GLB 일곱 개다. PixelCore와 Blender는 그림과 소품을 다시 만들 때만 필요하다. Godot는 설치된 도구와 무관하게 내보낸 게임 안에서 이 파일들을 읽는다.

## 다시 만들기

저장소 루트에서 실행한다. 검증한 환경은 Node.js 24.22.3, [PixelCore 0.4.0](https://github.com/xikhar/pixelcore/tree/d136d716ee02b6f2df9df9ccdcaea386108ba0e3), Blender 4.3.2와 Pillow가 있는 Python 3이다. 아래 예시는 별도 디렉터리에 다시 만들어 커밋된 파일과 비교한다.

```sh
work=$(mktemp -d)
git clone https://github.com/xikhar/pixelcore.git "$work/pixelcore"
git -C "$work/pixelcore" checkout --detach d136d716ee02b6f2df9df9ccdcaea386108ba0e3
art=tools/hd2d/first_light
out="$work/journey"
node "$art/bake.mjs" "$work/pixelcore/skills/pixelcore" "$out"
blender -b --factory-startup -t 3 --python-exit-code 1 -P "$art/forge.py" -- "$out"
python3 "$art/check.py" "$out"
diff -qr client/assets/hd2d/journey "$out"
```

그림을 바꿀 때는 `out="$PWD/client/assets/hd2d/journey"`로 지정하고 바꾼 쪽만 다시 만든다. `python3 tools/hd2d/first_light/check.py`는 저장소 안의 결과물을 검사한다. `bash tools/ci/check_raw_assets.sh`로 전체 에셋의 내보내기 설정도 확인한다. GLB 직렬화는 Blender 버전에 따라 달라질 수 있다.

## PixelCore 원화

| 원화 | 게임 파일 | 용도 |
| --- | --- | --- |
| `peaks.js` | `dawn_pass.png` · 896×896 | 먼 봉우리에서 가까운 능선까지 896×224 그림을 네 줄로 포갠다. `dawn_pass.gdshader`가 줄마다 시차를 주고 구름, 해, 새를 그린다. |
| `reeds.js` | `reed_rows.png` · 192×96 | 볏짚의 결을 따라 빛을 받고 묶음마다 그늘이 생긴다. 지붕 경사면의 좌표로 반복한다. |
| `meadow.js` | `meadow.png` · 256×256 | 들판과 구릉의 초지, 평지 전투와 숲의 빈터에 쓰인다. 길과 바퀴 자국, 눈은 게임이 더한다. |
| `waybook.js` | `waybook.png` · 192×96 | 메뉴의 평상시, 선택, 누름 상태와 문장 11개가 한 장에 들어 있다. 문장 순서는 `TitleScene.Entry`와 맞춘다. |

각 JS 파일은 PixelCore 장면이다. `bake.mjs`는 임시 폴더에서 PixelCore의 `openScene`과 `previewFrame`을 호출한다. 능선 그림은 `bg3`, `bg2`, `bg1`, `surface` 순서로 한 층씩 그린다. 깊이가 기록된 픽셀만 남겨 하늘과 가느다란 처마 사이에 테두리가 생기지 않게 한다. 지붕과 잔디는 축소할 때만 밉맵을 쓰고 글자 옆 문장과 능선에는 가장 가까운 픽셀을 쓴다.

## Blender 소품

`forge.py`는 가지와 꽃송이, 풀잎, 등롱을 각각 직접 모델링한다. 매화의 줄기와 바깥 윤곽을 유지하면서 가까운 강변(`river-plum`), 마을과 수평선(`bank-plum`), 넓게 보는 들판(`road-plum`) 순으로 잔가지를 줄인다. `pass-pine`은 소나무, `sword-grass`는 꽃이 섞인 풀, `bramble`은 낮은 철쭉, `way-lantern`은 길의 방향을 알려 주는 등롱이다.

- 각 GLB는 외부 이미지가 없는 단일 표면이다. 꼭짓점 색상 `Pigment`는 선형 RGB다. 같은 수종과 같은 재질을 여러 곳에서 그릴 때 Godot의 MultiMesh로 묶는다.
- UV의 첫 값은 한 면 전체에 같다. 0.01은 바닥 그늘, 0.10은 나무와 등롱 틀, 0.32는 솔잎과 풀, 0.40은 눈, 0.55는 매화 잎과 꽃, 0.70은 들꽃, 0.72는 화살표, 0.87은 등롱의 비단이다. 겨울 가지 위의 눈과 봄 꽃잎은 게임에서 계절에 맞게 골라 그린다.
- Godot 좌표계에서 등롱의 불빛은 높이 16, 화살표 방향은 +X다. 소품을 수정한 뒤에는 길 안내와 클릭 위치를 함께 확인한다.
- 이미지와 모델에 붙는 `.import`의 `importer="keep"`을 유지한다. 내보낸 게임에서 원본 바이트가 필요하다. PixelCore 엔진과 Blender는 배포 폴더에 복사하지 않는다.

## 게임에서 확인할 장면

Godot 4.7.2 .NET으로 클라이언트를 빌드한 뒤 빈 사용자 프로필에서 확인한다. 화면은 1280×720, 논리 좌표는 640×360이다. 캡처에는 `--fixed-fps 60`을 사용하고 아래 인수는 Godot의 `--` 뒤에 붙인다.

| 장면 | 게임 인수 |
| --- | --- |
| 첫 화면 | `--lang=ko --title-screenshot=/tmp/title.png --screenshot-frame=12` |
| 구름탑 광장 | `--campaign --speed=0 --seed=3 --hero=core:culture/misttower --scenario=five_continents --walk=cloudtower:square --town-zoom=2 --map-screenshot=/tmp/town.png --screenshot-frame=12` |
| 첫눈 | 위의 광장에 `--town-season=winter --fast-forward=1800` 추가 |
| 들판 | 위의 광장에서 `--walk=cloudtower:square --town-zoom=2` 자리에 `--fields` 사용 |
| 여름 지도 | `--campaign --speed=0 --seed=3 --scenario=border --fast-forward=300 --map-hour=12 --map-season=summer --map-screenshot=/tmp/atlas.png --screenshot-frame=12` |
| 평지 전투 | `--autoplay --seed=42 --terrain=plain --hour=12 --screenshot=/tmp/battle.png --screenshot-tick=30` |

지도에서 고을로 들어가는 과정은 [atlas_walk.gd](../atlas_walk.gd)의 새 유세 경로로 확인한다. 이 스크립트는 빠른 저장을 덮어쓰므로 분리한 사용자 폴더를 쓴다. 낙운성의 이동 시간과 지붕을 각각 눌렀을 때 같은 이정표가 열려야 한다. 그래픽 품질을 바꾸어도 지도를 확대하고 클릭하는 위치가 같아야 한다.
