# Codex continuation — 2026-12-04

Read CLAUDE.md and docs/handover/README.md first. Use this page as the integration index. Consult the art and simulation handovers for the underlying design and validation procedures.

## Current integration

- Fetch GitHub main before preparing a branch. The HD-2D transition, living markets and battlefield controls landed in [#987](https://github.com/yj-yu/hanul/pull/987), [#1010](https://github.com/yj-yu/hanul/pull/1010) and [#1021](https://github.com/yj-yu/hanul/pull/1021). Share overlapping scene work by PR or commit.
- Town streets, interiors, fields, roads and builders use HD-2D across graphics presets. Light graphics opens battles in 2D. Balanced and High open battles in HD-2D. Reproduce the two battle renderers with `--hd2d-battle` and `--flat-battle`.
- During exploration, middle drag or brackets rotate the camera. Shift with brackets changes the tilt and Home resets the view. In HD-2D battles, F8 cycles tactical, low and terrain-default angles. Shift+F8 restores the terrain angle and yaw. Alt with middle drag adjusts both, and M opens the overview in command mode.
- Market framing can be reproduced with `--campaign --hero=core:culture/misttower --scenario=five_continents --seed=3 --walk=cloudtower:market --town-zoom=2`. The Windows build also reopened the older Belin Solbanul save and showed the Jajakgol street and fields in HD-2D under Light graphics.
- The #1021 Windows camera fixture used 6,288 soldiers. The same pointer input selected squad 0 and sent it to (154, 81) with the camera at 29° pitch and 36° yaw. Both render modes reached tick 140 with `217b89b6d64a081b`. A 14-day world campaign produced 77 battles in either processing order and matched `1a68a6b6395ce299`.
- The origin market shows a relief wagon in transit and its eventual result. Successful delivery saves the updated market stock and its recent receipt. The cart and sacks remain visible in the destination for the remainder of the two-day arrival display. See [the living world handover](ai-native-living-world.md) for the Baeksugwan–Bukgwan verification.

## Existing ChatGPT contributions on main

- 113f8fe branching wartime letter story (not a complete delivery mechanic).
- e5e9aa6 AI-native living world roadmap.
- 805c5eb character-art-motion-v2.md: compact 4–4.5 head fantasy figures, equipment and motion.
- 546edcf campaign caravan graphics.
- 3444598 compact HUD chronicle and living-journey-modern-ui.md.
- 167f21f quieter UI sounds and fewer recommendations.
- 07e308f hd2d-art-pipeline.md.
- 3cf5a6c tools/hd2d asset manifest and integrity checker; candidates only, no verified imported assets.
- 2580824 hd2d-battle-pilot.md.
- patches/hanul-town-walk.patch: archived candidate patch, NOT applied or build-tested. Rebase/check against current TownView before use; review stuck handling, footstep names and actual gait. Do not blindly apply.

## Next work in separate worktrees

1. Refine the shared HD-2D environment and pixel characters. Use original assets or verify free commercial reuse rights and record the source.
2. Compact stylish characters, peaceful walking without swinging swords, equipment appearance, direction-aware motion. Preserve atlas anchors and validate animation sheets.
3. Profile small and grand battles while orbiting, issuing commands and rendering overlapping effects. Compare the same input and state hash in HD-2D and Light battle rendering.
4. UI simplicity: context actions, personality/goal-aware recommendation using existing Soul/ActionAdvisor, remove redundant menu paths without losing access, restrained audio. 
5. Journey: real routes, pilgrimage, discoveries and consequences, living towns, intergenerational history; reuse existing systems. 
6. Local AI and story: optional local models, validated commands, no inference inside deterministic tick, personal memories and original moving narratives.
7. Integrate against the current main tree and run the relevant regressions. Verify the exported Windows game before sharing a playable build.

## Local reference / tools

Use read-only observation for the Windows references. The installed samples are `J:\SteamLibrary\steamapps\common\Octopath_Traveler2_DEMO` and `C:\Users\young\Downloads\Wandering-Sword-AnkerGames\Wandering Sword`. The reference table below records which design principles to assess.

Blender 5.3 connected through MCP protocol 17 in a temporary factory scene. It exported the original stone-bank GLB documented in [the HD-2D art pipeline](hd2d-art-pipeline.md). Record the source or authorship and commercial reuse rights for each shipped asset.

## Completion gates

Implement and run tests rather than repeatedly writing design documents. Keep deterministic sim, hash/save/load, stable IDs, bilingual content, existing 48-game balance rules, low graphics fallback and license provenance. Actual screenshots/playtest and performance measurements required for visual claims. Commit work to GitHub with clear status (draft/verified), prefer independent branches for risky changes, do not force merge. Record blockers and next steps in handover. Never claim background agents are running unless verified. GitHub is source of truth for cross-environment work.

## HD-2D 레퍼런스와 품질 기준

두 작품을 모든 화면의 시각 품질을 검토하는 기준으로 삼는다. 화면 구성, 배경, 캐릭터, 음악은 천추의 세계와 플레이 방식에 맞춰 제작한다. 레퍼런스 게임의 설치 파일은 에셋 경로와 빌드 입력에서 제외하고, 신규 외부 에셋은 상업 배포 권한이 확인된 무료 라이선스와 출처를 기록한다.

| 레퍼런스 | 천추에 적용할 기준 |
| --- | --- |
| [OCTOPATH TRAVELER II 공식 영상](https://www.youtube.com/watch?v=Lly5iEcLx5U) | 캐릭터 스프라이트와 입체 배경 사이의 발밑 접촉, 전경·중경·원경, 명암과 색온도로 시선을 이끄는 연출. 마을 한 곳을 같은 구도에서 낮과 밤으로 비교한다. |
| [Wandering Sword 공식 스크린샷·영상](https://store.steampowered.com/app/1876890/Wandering_Sword/) | 건물과 길의 실루엣으로 이동 방향을 읽고, 작은 캐릭터도 복장과 장비로 식별하며, 탐험과 대화에서 다음 행동을 쉽게 찾는다. 천추의 지역 고유 건축과 기존 행동 목록을 사용한다. |

- 마을과 길: 마을에서 들판으로 걸어갈 때 깊이, 조명 방향, 발밑 그림자, 카메라 연속성을 확인한다. 전경이 가릴 때 캐릭터와 출입구를 주변 장식에서 구별할 수 있어야 한다.
- 모션: 40px 시트와 장비 앵커를 기준으로 평상시 걷기, 달리기, 전투 자세를 구별한다. 걷기 프레임과 발소리는 실제 이동 거리를 따르고, 피격 표현은 시뮬레이션 이벤트를 따른다.
- UI: 현 위치에서 가능한 주요 행동을 먼저 보여준다. 지도, 마을, 들판, 인물·내정 화면과 전투 HUD를 한국어·영어, 640×360 및 1280×720에서 검토한다. 배경의 블룸과 어두운 장면에서도 텍스트, 입력 포커스, 선택 상태가 읽혀야 한다.
- 대전투: 600·3,000·6,080명에서 카메라 이동, 전술 명령과 마법이 겹치는 구간의 p50/p95 및 메모리를 비교한다. 2D/HD-2D 재생은 동일한 시드와 입력으로 상태 해시를 비교한다. 저사양 폴백은 계속 검증한다.

먼저 천추의 고유한 마을 하나와 인접한 들판 하나를 끝까지 플레이하며 이 기준을 검증한다. 이후 대전투와 나머지 장소·화면으로 적용 범위를 넓힌다. 비교 화면, 실행 가능한 빌드, 계측 결과로 품질을 판단한다.

### 아트 제작 검수

첫 장면은 백수관의 성문, 수로, 행랑이 맞닿는 길을 기준으로 삼는다. 성문의 덩어리와 수로의 흐름으로 길을 읽고, 창호·등불의 따뜻한 빛과 처마·돌의 차가운 그림자를 대비한다. 재질마다 적은 수의 색조 경사를 사용하고, 등장인물은 몸집·머리·무기·깃발의 실루엣만으로도 구별되게 한다. 전경 물체가 가릴 때는 애니메이션과 장식보다 플레이어·출입구·명령 표시를 우선한다.

검수 세트에는 같은 구도의 낮/밤 장면, 1×·3× 네 방향 보행과 장비 포즈, 전투 중 HUD, 상호작용 직전의 화면을 넣는다. 최종 승인에서는 장소의 고유성, 깊이와 접지, 확대 시 도트 품질, 실전 가독성, 프레임 시간을 함께 본다.

## 초기 고정 카메라 3D 들판과 여행로 기록

`--hd2d-town`은 마을, 고을 주변 들판, 고을 사이 여행로의 3D 표현을 함께 켠다. `--hd2d-field`는 들판과 여행로만 켠다. `--fields`와 `--fields-way[=KIND]`를 붙이면 지도에서 시작하는 캡처를 재현할 수 있다.

들판 출구는 세계 지도 연결 방향과 고을의 실제 이웃을 사용한다. 여행로의 양 끝에서는 두 고을의 지표와 길 폭을 맞추고, 도착 시 출발지와 연결된 이정표 옆에 캐릭터를 배치한다. 성곽을 지나는 길은 바깥으로 굽히고, 강을 지나는 길에는 다리를 놓는다. 지표와 도로를 메시로 만들고 나무·바위를 종류별로 인스턴싱한다. 장수와 동료는 기존 도트 프레임으로 숲과 건물의 깊이 안에서 그린다. 입력은 3D 카메라에서 걸을 수 있는 지면 좌표로 되돌리고, 기존 여행 시계와 이동 조건을 사용한다. 신규 외부 에셋은 없다.

## 초기 고정 카메라 3D 마을 파일럿 기록

백수관 외부에 `--hd2d-town`을 적용한다. 성벽·탑·기와는 인스턴싱한 3D 메시이고, 건물 일부와 주민·장수는 기존 아틀라스에서 잘라 3D 깊이 안에 놓는다. 타일 좌표의 XZ 투영을 고정 카메라 각도에 맞춰 보정하므로 클릭 이동, 실제 이동 거리, 문 위치와 충돌 계약은 기존 마을 경로를 유지한다. UI와 대화는 기존 캔버스에서 동작한다. 실내·편집·저사양은 기존 마을 렌더러를 사용한다.

폴리곤 환경과 도트 캐릭터를 함께 배치하는 접근은 [Ragnarok Online 공식 소개](https://store.steampowered.com/app/215100/Ragnarok_Online/)를 참고했다. 고정 구도, 낮과 밤의 색온도, 도트 경계와 깊이 대비는 [OCTOPATH TRAVELER II 개발 인터뷰](https://www.unrealengine.com/developer-interviews/octopath-traveler-ii-builds-a-bigger-bolder-world-in-its-stunning-hd-2d-style)를 참고했다. 성벽과 탑의 돌·기와 재질은 코드에서 생성하며 신규 외부 에셋이나 유료 서비스를 사용하지 않았다.

가로 성문은 기존 통행 폭을 기준으로 석재 기단, 목재 기둥·보, 양끝이 들린 기와지붕을 절차적으로 만든다. 현수막의 지붕 접점은 3D 카메라로 화면에 투영한다. 문패, 주민 말풍선, 클릭 이동 표시는 화면 레이어에 그린다. 성벽과 기단에는 Poly Haven Rock 01을 가공한 48×48 CC0 도트 재질을 사용한다. 원본 출처, 해시, 변환 도구는 `THIRD_PARTY.md`에 기록한다.

정사영 카메라를 45도 아래로, 좌우로 28도 돌려 지붕과 옆면을 한 화면에 보이게 한다. 성벽·수로와 함께 기존 부지의 주요 건물과 나무를 카툰 명암의 메시로 배치한다. 장터의 열린 지붕, 군영의 높은 기와, 가게와 주막의 따뜻한 지붕을 구분한다. 수로는 길보다 낮고 경계에는 석축이 있다. 낮에는 방향광 그림자가 바닥에 드리우고 밤에는 성문 등불과 창호가 켜진다.

클릭은 카메라 광선과 지면의 교점으로 기존 마을 좌표에 전달한다. 키보드 이동은 화면 방향을 따르고, 문패·대화 표시·등불은 투영한 좌표에 놓는다. 화면 가장자리의 외곽 지형은 보기용이며, 실제 출입구와 보행 가능 범위는 기존 마을 계획을 따른다.

3D 모드는 도시 전환 시 각 지역의 `TownStyleDef`를 읽는다. 성벽·지붕·회벽·목재·문에는 문화별 색을 쓰고 야간 창호는 마을 조명색을 따른다. 기와, 경사, 평지붕, 돔 계열로 지붕 실루엣을 나누며, 세부 양식은 해당 계열의 색과 형태로 시작한다. 동일한 지붕 높이를 문패 배치와 클릭 판정에 사용한다.

도시의 큰길·광장·다리는 기존 타일 데이터를 기준으로 돌 경계, 광장 문양, 수로 난간을 배치한다. 경계는 길의 연결부를 가로막지 않게 놓고, 모든 장식은 지형 메시의 한 재질 표면으로 묶는다. 들판과 인접 고을로 이어지는 길은 같은 흙길 표현을 사용한다. 길의 너비와 포장 여부는 기존 길 데이터에서 읽고, 저사양 모드는 가장자리와 바탕만 그린다.

전략 지도에서 행군 미리보기와 이동 중인 부대·장수는 지도 아트의 도로 곡선을 공유한다. 확정 행군은 금색 실선, 미리보기는 금색 점선, 장수 여행은 청록색으로 구분한다. 행군 거리와 대상 정보는 지도 아래쪽에 고정한다. 새로 포장한 길은 돌길로, 옛길 흔적은 엷은 점선으로 그린다. 탐험 지도에서 아직 모르는 고을의 구간과 통행세·도적 표식은 숨긴다. 다섯 대륙을 축소해 볼 때 바깥바다의 그림 경계는 지도 바탕으로 부드럽게 이어진다. 월드 지형과 경로 판정에는 변화가 없다.

다음 아트 제작에서는 문화별 성문·처마와 수로의 실루엣을 확장하고, 배치한 소품과 장비가 이동 중에도 읽히는지 검수한다. 마을의 동물과 계절 효과, 저사양 프레임 비용을 점검한 뒤 기본 설정 적용을 검토한다.

## 산길·강가·해안의 3D 풍경

`--hd2d-town`의 들판과 여행로에서 산은 층리 암벽과 자갈, 강가는 물줄기와 여울, 해안은 물결·지형·바위 스택을 사용한다. 동굴과 바람재의 하늘사다리 폭포는 기존 명소가 발견되면 3D 모델을 표시한다. 물과 파도의 애니메이션은 GPU에서 그리고 지형 메시와 인스턴스는 장면 진입 시 생성한다. 기존 명소 카드와 여행 시계에 연결되어 있다.

세계 지도에서 V로 들판을 연다. 돌아오는 길에는 지도에서 진행 중인 여행로를 다시 열 수 있다. 같은 여행로를 다시 열면 현재 진행도를 사용하고, 멈춰서 둘러보는 상태에서는 마지막 보행 위치를 유지한다. 이정표와 성문을 클릭해 지면을 따라 이동한다.

도착 카드의 배경과 필드 소품은 기본 제공 ImageGen으로 생성한 원본이다. `client/assets/travel-vistas/`에 세 장의 JPEG와 투명 12×12 소품 시트를 저장한다. 소품 시트는 384×384이며 32×32 셀 가운데 경계가 깨끗한 11칸을 런타임에서 사용한다.

### ImageGen 프롬프트

#### mountain

```text
Use case: stylized-concept. Asset type: wide in-game landscape illustration for Hanul, an original East Asian fantasy strategy RPG. Quiet luxury of a hand painted early autumn travel landscape, carefully shaded cel-animation color blocks, faceted rock silhouettes, subtle clustered pixel-art brush edges in the foliage, depth in aerial perspective. Landscape 3:2 composition with the key scene concentrated in the middle third vertically so it can crop to a very wide banner. Medium-wide elevated oblique viewpoint. Full bleed image, no text, border, UI, watermark, characters, or logos. A grey-violet layered mountain pass with amber larches, jade pines, slate trail contours, an ancient stone staircase at a safe ledge, a deep dark cave mouth beneath an overhang, far indigo ridges and warm sunlight catching the high rock face.
```

#### river

```text
Use case: stylized-concept. Asset type: wide in-game landscape illustration for Hanul, an original East Asian fantasy strategy RPG. Quiet luxury of a hand painted early autumn travel landscape, carefully shaded cel-animation color blocks, faceted rock silhouettes, subtle clustered pixel-art brush edges in the foliage, depth in aerial perspective. Landscape 3:2 composition with the key scene concentrated in the middle third vertically so it can crop to a very wide banner. Medium-wide elevated oblique viewpoint. Full bleed image, no text, border, UI, watermark, characters, or logos. A broad jade river in a rocky gorge with a white-and-turquoise waterfall dropping from a stepped slate shelf, curled spray, ochre reeds, a low stone footbridge and amber trees. Soft teal aerial mist, fresh late morning light.
```

#### coast

```text
Use case: stylized-concept. Asset type: wide in-game landscape illustration for Hanul, an original East Asian fantasy strategy RPG. Quiet luxury of a hand painted early autumn travel landscape, carefully shaded cel-animation color blocks, faceted rock silhouettes, subtle clustered pixel-art brush edges in the foliage, depth in aerial perspective. Landscape 3:2 composition with the key scene concentrated in the middle third vertically so it can crop to a very wide banner. Medium-wide elevated oblique viewpoint. Full bleed image, no text, border, UI, watermark, characters, or logos. A windswept coast with a chalk-and-lavender headland, turquoise water and long bands of ivory seafoam breaking around angular rocks, a reed-lined ochre footpath following the headland, bowed pines and distant misty islets. Warm sun through broken clouds.
```

#### 12×12 도트 소품

```text
Use case: stylized-concept. Asset type: original game-ready pixel art terrain detail sprite atlas for Hanul. Strict square 12 by 12 matrix, 144 equally sized cells, each sprite centered and isolated, aligned to an exact uniform regular grid with identical gutters, transparent background and negative space around every sprite, no labels or drawn grid lines, no overlap across cells, no ground tiles or shadow spill. Pixel art clustered outlines and colors at low sprite resolution, elevated three-quarter East Asian fantasy landscape. Rows 1–4 slate, lichen boulders, amber larch saplings and alpine grasses. Rows 5–8 ochre reeds, small jade water lilies, mossy river stones and jewel toned ferns. Rows 9–12 chalk shells, salt-tolerant grass, kelp clusters, beach pebbles and sandstone fragments. Readable silhouettes, teal shadows, no characters and no text. One atlas only.
```

## 걸을 수 있는 지형과 산길의 절벽

산길은 길의 좌표를 기준으로 고도, 절벽, 골짜기를 연결한 인덱스 메시를 굽는다. 고도와 절벽 경계를 캐릭터 발 위치, 이동 판정, 마우스 지면 투영이 함께 사용한다. 카메라는 절벽 너머 골짜기가 보이도록 산길에서 고도와 시야를 조절한다. 절벽 전망대의 동굴과 계단은 경관이며, 일반 들판의 명소 동굴은 기존 탐험에 연결된다.

고을 주변과 다른 여행로에는 지형별 완만한 고도를 적용한다. 도로, 성문, 강과 해안, 주요 명소 주변을 평탄화하고, 높이 맵은 진입할 때 한 번 계산해 공유한다. 산길의 난간, 골짜기 수목과 절벽 바위는 인스턴싱한다. 시뮬레이션·저장 포맷에는 고도 데이터가 들어가지 않는다.

기본 제공 ImageGen으로 만든 편암 텍스처를 실제 3D 절벽 및 바위 재질에 사용한다. 게임 파일은 `client/assets/travel-vistas/schist-albedo.jpg` (512×512)다.

```text
Use case: stylized-concept. Asset type: seamless square albedo/diffuse texture for textured 3D rock faces in the original East Asian fantasy game Hanul. A close-up surface texture of elegant muted slate-gray and dusty lavender schist, irregular broken planes and a sparse, understated ochre lichen, with thin discontinuous diagonal cracks and subtle gray blue per-facet value variation. Hand-painted JRPG diorama material, deliberate broad angular shapes and restrained clustered pixel brush marks. Flat diffuse material, no baked cast shadows, no depth perspective or directional light, square edge-to-edge physically tileable with matched edges on all four sides. No horizon, no objects, no frames, no text, no decorative borders, no multiple swatches. Medium-low contrast like a mountain rock face viewed from twenty meters.
```

## ImageGen 지형 재질 시트 4×4

기본 제공 ImageGen에서 16칸을 한 번에 생성한다. 게임에 들어가는 파일은 `client/assets/travel-vistas/terrain-materials-4x4.jpg`이며 512×512 픽셀이다. 각 칸을 128×128 반복 텍스처로 따로 읽으므로 이웃 칸을 참조하지 않는다. 원본의 칸 테두리를 잘라낸 뒤 양쪽 가장자리를 서로 섞어 반복 이음새를 정리한다.

- 1행은 편암, 이끼 낀 화강암, 해안 사암, 현무암이다.
- 2행은 다진 흙, 회색 자갈, 판석, 황토색 자갈이다.
- 3행은 이끼 바닥, 고사리와 낙엽, 젖은 부엽토, 가을 풀밭이다.
- 4행은 갯모래, 강가 퇴적토, 사구, 건조 초원이다.

`tools/hd2d/terrain-material-atlas.ps1 -Source <ImageGen PNG> -OutputPath client/assets/travel-vistas/terrain-materials-4x4.jpg`로 같은 규격의 시트를 만든다. 지형과 길, 판석 다리, 암벽이 같은 시트를 사용한다. 여행로 양끝은 연결된 고을의 지면 재질로 섞인다. 재질 파일을 읽지 못하면 기존 텍스처를 사용한다.

### ImageGen 프롬프트

```text
Use case: stylized-concept. Asset type: a single original production diffuse/albedo contact sheet for an East Asian fantasy game's 3D terrain. Square canvas EXACTLY 4 columns by 4 rows, all 16 cells precisely equal square quadrants, aligned at 25%, 50%, 75% of image boundaries. Hard straight boundaries between adjacent squares; no margins, no gutters, no labels, no typography. Each square is an independent seamless continuous all-over surface, photographed perfectly overhead at the same scale, flat neutral illumination with no directional shadows, low-medium contrast. Restrained hand-painted environment textures, broad shapes and small clustered pixel-art marks. The rows must be: row 1 left to right lavender-gray layered slate; gray green fractured granite with pale lichen; muted beige coastal sandstone strata; iron-brown fractured basalt. Row 2 left to right packed warm taupe road dirt; cool gray compact gravel with sparse small stones; weathered gray irregular flat paving; dry pale ochre gravel. Row 3 left to right quiet olive moss and woodland soil; fern-green forest floor with a few maple leaves; dark teal wet woodland humus; low golden autumn grass on moist earth. Row 4 left to right desaturated warm ivory tidal sand; muted green-gray riverbank silt; light camel dune sand with faint ripple; faded dry olive steppe gravel. No scenery or landscapes, no large objects, no 3D spheres, no bevels. Each square fills its exact grid cell edge to edge. Make material differences very clear and keep every patch matte, color-balanced, beautiful and usable.
```

## 지표면 디테일 2×2

기본 ImageGen에서 만든 해안의 마른 흙, 숲의 낮은 풀, 산길 자갈, 강가의 이끼 돌을 `client/assets/travel-vistas/terrain-detail-2x2.jpg`에 담았다. 들판의 기존 지면에 간격과 농도가 다른 무늬를 섞는다. 마을 밖에서는 바닥 재질이 경계에서 점차 바뀌며, 산길에서는 발밑의 자갈 표면만 교체한다.

ImageGen 프롬프트. A square ORIGINAL 2 by 2 albedo texture atlas for an East Asian-inspired fantasy HD-2D role-playing game with four independent square ground surfaces. Exact quadrants split at the center, zero margins or seams between them, no headings or text, each surface is viewed orthographically straight down. Top left: coastal headland soil of muted warm grey compact earth with little ochre beach grass, soft sage leaves and scattered tiny light shell chips. Top right: mossy ash-green mixed beds of fine low grass and compact dark soil, tiny scattered clover and fern fragments, subtle moss transitions, suitable under pine and bamboo. Bottom left: compact ochre-grey mountain footpath with small rounded slate chips and sparse fine pale dust, stones embedded flush in the dirt. Bottom right: dark desaturated granite grit and green-brown moss for a riverbank above water, with restrained worn flat angular pebble clusters. All four surfaces are directionless, uniform broad overall value, low contrast, physically plausible and natural, understated painterly late-1990s JRPG pixel clusters visible on close inspection. Painted albedo game material, even diffuse neutral light, no perspective, no shading gradients, no shadows, no ambient occlusion or specular highlights, no horizon, no big landmarks, no obvious repeating motif in a tile. At the edges of each quadrant the same color and frequency as its center, suited for repeating on landscape meshes. Render all four as ground material, not images of scenery.

## 지형별 3D 랜드마크

해안의 해식 아치와 바위 기둥은 수면 안쪽에 배치한다. 사막은 사구와 사암 암봉, 구릉은 암반 선반, 숲과 밀림은 높이가 다른 수관, 강과 여울은 갈대 군락으로 구분한다. 지면 높이는 같은 필드 좌표에서 도로·고을·명소·물가로 가까워질수록 완만해진다. 랜드마크는 넓은 여유가 있는 위치를 고르고, 반복되는 나무와 바위와 갈대는 인스턴싱한다. 작은 지면 장식과 채집 대상도 3D 깊이 안에 놓아 수관이 앞을 가릴 수 있다.

## 실내의 3D 가구와 조명

주막·장터·대장간을 비롯한 실내에서 가구 배치의 기존 발밑 좌표를 사용해 탁자, 진열대, 작업대, 화로와 등잔을 입체로 그린다. 양탄자와 인물은 기존 스프라이트를 쓴다. 재질별로 가구를 묶어 렌더링하고 실내 바닥과 벽은 등잔과 바깥 시각의 영향을 받는다. 실내 입장 시 45도 경사로 방 안쪽과 가구의 앞면이 함께 보이며 2D/3D 전환과 카운터 상호작용을 사용할 수 있다.

## 3D 탐험 카메라

`--hd2d-town`으로 실행한 마을과 들판, 여행로에서 휠 버튼을 누른 채 끌면 시점이 회전하고 높아지거나 낮아진다. 휠 또는 Page Up/Down으로 확대 배율을 바꾸고 Home으로 기본 구도와 배율을 복원한다. `[`와 `]`는 회전, Shift를 함께 누르면 높낮이를 조절한다. 마을의 우클릭 상호작용은 그대로다. 3D 산길은 전망대로 만든 기본 각도를 중심으로 회전 범위를 제한한다. 저사양·실내·마을 편집에서는 해당 화면의 기존 입력을 사용한다.

## 동굴 방 미리보기

탐색 카드 옆에 3D 동굴 장면을 그린다. 입구와 더 깊은 방은 시점, 암반 색, 횃불과 고인 물로 구분한다. 방 번호는 기존 탐색 상태에서 읽으며 탐색 명령, 상처, 전리품을 비롯한 게임 규칙은 그대로 사용한다. 카드를 닫으면 별도 렌더링을 멈춘다.

## 장원의 3D 보기

장원 관리 화면은 기존 장원 지형과 건물 위치를 불러와 건물, 밭, 나무, 공사 중인 터를 3D로 표시한다. 주민은 시간대에 맞춰 다니며 화면 회전과 확대는 마을 조작을 사용한다. 건물이나 지붕을 클릭하면 관리 목록에서 해당 건물이 선택된다. 건설을 고르면 평면 격자가 열리고 기존 배치 조건과 어울림 표시를 사용한다. 놓기를 마치면 직전 보기로 돌아간다.

## 원근 카메라와 물가 아트

마을 산책·실내·들판·여행로·장원은 모든 그래픽 설정에서 HD-2D로 연다. 저사양 설정에서는 전투가 2D로 시작하며 탐험은 낮은 해상도에서 3D로 렌더링한다. 마을과 장원에서 건물을 놓을 때도 3D 시점을 유지하고, 땅에 부지 경계와 어울림 점수를 표시한다. 테스트용 `--flat-exploration`은 들판과 여행로에 적용한다. 창을 띄운 상태에서는 마을 거리와 실내가 항상 3D로 렌더링된다. 마을, 산길, 해안의 기본 각도는 각각 거리와 지붕, 골짜기, 해안선이 보이도록 다르다. 원근 카메라는 달리거나 걸을 때 부드럽게 따라간다. 가림이 발생한 주인공 픽셀에만 실루엣을 그린다. 휠 버튼을 누르고 끌거나 `[`·`]`를 눌러 회전한다. Shift를 함께 누르면 높낮이를 바꾸며 Home으로 복원한다.

논에는 둑과 수면, 밭에는 이랑과 작물 메시를 배치한다. 포구는 기존 수로·거리 경계에 석재 디딤단과 작은 목선 모형을 둔다. 여울의 얕은 수면, 바위와 갈대, 키가 다른 활엽수로 앞쪽에서 뒤쪽까지 높이를 나눈다. 나무와 작물, 주요 소품은 메시와 재질을 공유해 묶어서 그린다. 좌표, 통행 및 시뮬레이션 규칙은 기존 계획을 사용한다.

하늘은 CC0 사진을 축소해 색을 낮춘 구면 파노라마를 사용한다. 산길에는 기본 ImageGen으로 제작한 원경 `client/assets/travel-vistas/haze-ridges.jpg` (1280×427)를 추가한다. 카메라 회전과 이동에 맞춰 원경의 위치를 조정하며, 가까운 절벽과 나무의 깊이 아래에 그린다. 참고 스크린샷의 석축·수관·안개에서 구도와 재질 방향을 잡았다.

ImageGen 프롬프트. A wide original distant mountain panorama for Hanul. Only a pale steel-blue sky with thin ivory clouds and irregular East Asian green granite ridges in four overlapping bands of blue-grey mist. Distant jade slopes, dusty violet shadows, soft pixel clusters and restrained hand-painted details. Lower quarter fades to hazy blue grey. Full-bleed 3:1 composition, without foreground, buildings, characters or UI.

## 마을별 구도와 지역 원경

마을에 들어갈 때 지형과 광장 좌표에 맞춰 기본 방위를 정한다. 해안과 강가에서는 광장 주변 수로 쪽으로 화면 중심을 조금 옮긴다. 숲과 구릉은 카메라를 낮추고 마을 바깥에 굴곡이 있는 지면과 3D 나무, 돌을 배치한다. 카메라를 위에서 내려다보는 각도로 돌리면 원경이 점차 사라지며, 가까운 건물과 수목은 깊이 판정을 통해 원경을 가린다. 정자도 3D 건물 메시로 그린다.

기본 ImageGen에서 만든 원경 네 점은 `client/assets/travel-vistas/regional/`에 있다. 숲·밀림은 `woodland.jpg`, 강·해안은 `estuary.jpg`, 산·구릉은 `highland.jpg`, 평야·초원·사막은 `grassland.jpg`를 사용한다. 각 파일은 672×448이다. 기존 산길 전용 원경은 산길에서 사용한다.

### ImageGen 프롬프트

```text
Original Hanul HD-2D game background art contact sheet in a landscape 3:2 canvas split into exactly 2 columns by 2 rows of four independent wide landscape paintings, no visible dividers or margins, hard boundaries at half height/width, consistent production styling. Each cell is a separate distant horizon panorama only, camera looking diagonally out from a hill in an original Korean-inspired fantasy world. Top left: temperate Korean forest, overlapping pine and oak ridges, cedar silhouettes against soft fog and gray celadon sky. Top right: coastal estuary, pale turquoise water, low dark headlands, reed flats and small rocky offshore islets, soft desaturated blue sky. Bottom left: high granite ridges with jade shadows and warm clouds, distant terraced hills in violet mist. Bottom right: dry golden grass steppe, distant clay bluffs and low bronze hills under pale cool blue sky. Every image: the upper ~35 percent of each individual cell is pale sky, multiple overlapping landforms in the middle, lower ~20 percent gradually dissolves into pale haze. Quiet value separation and a restrained palette with subtle hand painted pixel clusters, strong distinct readable silhouettes when scaled down. Intermediate and far distance only, no buildings or humans or near objects, no lettering or UI, no exact franchise artwork. Avoid tall objects touching edges.
```

## 일출·일몰과 풍화 재질

햇빛의 색과 각도를 시각에 따라 보간한다. 하늘·원경은 같은 일출·일몰 값을 쓰며, 지붕 기와에는 빛바랜 얼룩과 이끼색을 섞는다. 넓게 퍼진 나무와 가늘게 자란 나무의 줄기와 수관을 다르게 배치했다. 수로 메시의 정점에는 둑까지의 거리 값을 넣어 얕은 물과 물결을 표현한다.

검증용 마을 진입 옵션은 지역 키도 받는다. `--campaign --hero --scenario=five_continents --seed=3 --walk=greenwood:square`와 `--walk=asashima:square`로 숲과 해안 구도를 재현할 수 있다.

## 시각별 안개와 해안 구릉

원경 안개는 플레이어 너머에서 시작하고 카메라 줌에 맞춰 거리를 조정한다. 하늘과 배경 그림도 같은 안개색을 사용하며, 해 질 무렵 수평선의 빛은 해가 있는 방향을 따른다. 해안 마을 밖의 낮은 구릉과 바닷가 숲, 암반은 마을 계획의 외곽에서 시작한다. 아사시마 나루의 일몰은 `--walk=asashima:@harbour --fast-forward=2700`으로 확인한다.

## 항구와 수로의 외곽

항구는 마을 끝을 지나 바다로 이어진다. 마을 양쪽 밖에는 휘어진 해안과 얕은 여울, 바위섬을 배치하고 나루 옆에 목선을 띄운다. 좁은 수로가 지도 가장자리에 닿으면 이어지는 굽이와 둑을 만든다. 마을 계획과 물의 이동 판정은 그대로 사용한다. 아사시마 나루는 `--walk=asashima:@harbour`로, 청하현의 수로는 `--walk=cheonghahyeon:square`로 확인할 수 있다.

## 3D 마을의 눈과 빗물

겨울에는 기존 2D 눈 지도를 3D 지면에 입힌다. 바깥 지면과 기와에는 경사와 얼룩에 따라 눈이 얹힌다. 여름에는 길 위에 빗물이 고이고 지면과 지붕의 색이 어두워진다. 눈 덮인 메시와 빗물 인스턴스는 해당 계절에 처음 필요할 때 만든다. 기존 계절, 마을 계획과 보행 판정을 사용한다. 같은 조건에서 `--town-season=spring`, `--town-season=winter`, `--town-season=summer`로 비교할 수 있다.

## 지붕, 창호와 수관

주택과 전각의 지붕 높이와 기울기를 달리하고, 동·서향 건물의 용마루를 정면에 맞춰 돌린다. 문틀과 창호 격자, 돌 창턱은 입체로 만든다. 목재, 석재 등 재질을 공유하는 직육면체는 한 번에 그린다. 잎 가장자리의 작은 구멍과 바람을 수관에 적용하고, 겨울에는 상단이 서리색으로 바뀐다. 들판의 소나무는 높이가 다른 가지층, 야자나무는 굽은 줄기와 긴 잎으로 구분한다.

## 들판 길과 폭포

길가와 물가의 경계에는 지면과 섞이는 가장자리를 만들었다. 흙과 퇴적물은 숲, 산길, 강가, 해안의 색을 달리 사용한다. 들판의 장식은 지형별 풀·꽃·암석 메시로 그린다. 폭포 물줄기는 바위 옆에서 흐트러지며, 물이 고이는 곳에서는 포말과 물방울이 퍼진다. 이동 판정과 발견 조건은 기존 세계 규칙을 사용한다.

## 3D 탐험과 공성전의 Windows 실기 검증

Godot 4.7.2 Mono Compatibility와 RTX 4060 Laptop에서 파이브 컨티넨츠 시드 13으로 지도에서 들판을 열고, 길 출발과 도착 및 마을 진입을 실제 입력 경로로 확인했다. 검증에 사용한 임시 조작 코드는 화면에 클릭과 키 입력을 보내고 이동 대기 동안 시계를 진행했다. 아래 값은 각 경로를 실행한 작업 기준과 마을 진입 시점이다.

| 길 | 출발 → 목적지 | 길 ID | 작업 기준 | 도착 틱 | 상태 해시 |
| --- | --- | ---: | --- | ---: | --- |
| 강가 | 남교진 → 칼라티르타 | 349 | `e94c420` | 2672 | `13e7937ed32a2bc5` |
| 산길 | 쿠로다케 → 이와미나토 | 334 | `371998a` | 4755 | `6fb576e27a06122e` |
| 해안 | 쿠로다케 → 아사시마 | 13 | `371998a` | 3896 | `8265e9f76ed5d972` |
| 숲길 | 자작숲 → 새벽숲 | 110 | `e49fff1` | 5421 | `9fef6214f01fffe9` |

들판, 여행로, 마을의 3D 보기에서 `[`와 `]`로 회전하고 Shift와 함께 눌러 기울인다. 휠을 눌러 끌어 회전하고, 휠을 굴려 확대하며 Home으로 기본 시점을 복원한다. 화면의 3D 버튼으로 평면 보기와 입체 보기를 바꾸고, F8로 넓게 보기를 전환한다. [조작 도움말 PR](https://github.com/yj-yu/hanul/pull/417)

Windows 배포본 `acf36be`는 남교진·자작숲·아사시마의 마을과 비 오는 강가 6,288명 전투를 실행했다. 맑은 산악 공성전의 2D와 3D는 모두 480틱에서 `9a6269cae500f531`을 기록했다. 3D 성벽은 기존 전투 배치 위에 돌벽, 망루, 목책 및 성문 파손 상태를 표시한다. [성벽과 성문 PR](https://github.com/yj-yu/hanul/pull/411)

들판의 흰 자작나무와 수로의 얕은 자갈층, 마을 장터의 천 차양과 산울타리를 추가했다. 지붕이나 나뭇가지에 가린 인물의 윤곽은 깊이 검사에 따라 나타난다. [자작나무](https://github.com/yj-yu/hanul/pull/409) · [천 차양](https://github.com/yj-yu/hanul/pull/413) · [인물 윤곽](https://github.com/yj-yu/hanul/pull/416) · [산울타리](https://github.com/yj-yu/hanul/pull/428) · [얕은 강바닥](https://github.com/yj-yu/hanul/pull/431)

하늘사다리 폭포는 세 번 크게 떨어지면서 여섯 개의 얕은 암반 턱을 더 지난다. 숲 바닥은 넘어진 나무와 그루터기, 버섯과 들꽃에 서로 다른 모양을 적용한다. 공성 장비 창은 제목을 눌러 접고, 전장에서 장비를 클릭해 다시 펼친다. [하늘사다리 폭포](https://github.com/yj-yu/hanul/pull/433) · [숲 바닥](https://github.com/yj-yu/hanul/pull/434) · [공성 장비 창](https://github.com/yj-yu/hanul/pull/436)

## Windows 확인과 마을 렌더링 후속 작업

Windows 배포판 `a90d521`에서는 같은 시드와 시각으로 문화권 21곳의 마을 광장을 열어 3D 거리와 지붕을 비교했다. `c7c9a1a`에서는 남교진·자작숲·아사시마, 비 오는 강가 6,288명 전투와 산악 공성전의 2D·3D를 다시 확인했다. 강가 전투는 105틱 `100d9e9777c03dc4`, 두 공성 렌더러는 480틱 `9a6269cae500f531`을 기록했다.

남교진에서 안수포로 가는 나루길 1번은 3D 들판에서 길에 들어가 목적지 마을까지 이동했다. 길가의 갈대와 연못 여울을 적용하기 전후 모두 2829틱 `d50ed3435048d2e6`로 도착했다. 벨린 솔바늘의 기존 저장을 복제해 `2fc9af7`에서 자작골 들판과 마을에 각각 들어갔다. F8과 카메라 회전이 작동했고 두 화면은 72001틱 `5543a0905464274b`였다. [나루길 수변 식생](https://github.com/yj-yu/hanul/pull/443) · [연못 여울](https://github.com/yj-yu/hanul/pull/457)

마을 바닥 합성을 RGBA8 버퍼로 바꿨다. 남교진의 바닥 합성 중앙값은 같은 Windows 환경에서 75.5→42.3ms와 69.6→45.5ms였다. 베르겐부르크와 바람목장을 포함해 작업 전후 바닥 이미지와 밉맵 바이트가 일치했다. 남교진과 베르겐부르크에서 3D 마을 간판은 확대 시에도 화면상 크기를 유지한다. [바닥 합성](https://github.com/yj-yu/hanul/pull/448) · [3D 간판](https://github.com/yj-yu/hanul/pull/453)

## 12월 1일 야외와 실내 HD-2D 통합 검증

해안 바위턱과 바람에 눕는 풀, 고갯길의 전나무·낙엽송, 수로의 버드나무와 징검다리를 보강했다. 바다 동굴, 메아리 동굴, 함몰 동굴은 서로 다른 원본 석재를 쓴다. 장터의 천 차양과 진열품, 실내 창의 방향에 따른 빛, 천원 논의 둑과 물꼬도 장면 안에 배치했다. 새 재질과 모델을 다시 만드는 방법 및 출처는 [HD-2D 아트 파이프라인](hd2d-art-pipeline.md)에 있다. [고갯길 식생](https://github.com/yj-yu/hanul/pull/501) · [수로](https://github.com/yj-yu/hanul/pull/494) · [동굴 석재](https://github.com/yj-yu/hanul/pull/497) · [논](https://github.com/yj-yu/hanul/pull/491) · [나룻배 화물](https://github.com/yj-yu/hanul/pull/511)

해안길과 나루길의 기본 시점은 물가에 비스듬히 놓여 수면과 길을 함께 볼 수 있다. 들판의 도착지 이름표를 눌러도 표지로 걸어간다. 얇은 잎의 밉맵은 줄기와 잎 끝을 더 오래 유지한다. 고정 카메라와 가림 윤곽선은 값이 변할 때만 Godot에 갱신을 보낸다. 윤곽선은 기존과 645프레임 상태가 일치했고, 정지 180프레임에서 해당 엔진 갱신이 720회에서 0회로 줄었다. [기본 시점](https://github.com/yj-yu/hanul/pull/502) · [도착지 이름표](https://github.com/yj-yu/hanul/pull/503) · [잎 밉맵](https://github.com/yj-yu/hanul/pull/499) · [윤곽선 갱신](https://github.com/yj-yu/hanul/pull/500)

숲·산길·강가의 겨울과 여름을 별도로 비교했다. 화면에서 표지를 누르고 출발 명령이 제출될 때까지 시작 틱 1650을 유지한 뒤 시계를 진행했다. 3개 경로에서 두 계절의 변경 전후 도착 틱과 상태 해시가 일치했다. 나루길 1번의 연못 6곳에는 버드나무 5그루와 물풀 덩어리 27개를 수로변 식생과 같은 배치 단위에 넣었다. [계절 지면](https://github.com/yj-yu/hanul/pull/507) · [나루길 연못](https://github.com/yj-yu/hanul/pull/514)

장원의 먼 바닥을 필터링하고, 축소와 낮은 카메라 시점에서 지형이 화면 끝까지 이어지게 했다. 72방향의 화면 모서리를 검사했을 때 지면이 없던 256개 지점을 모두 복구했다. 바닥의 원본 픽셀과 장원 상태는 비교 전후 일치했다. [장원 바닥](https://github.com/yj-yu/hanul/pull/516) · [장원 외곽](https://github.com/yj-yu/hanul/pull/518)

Windows에서 시드 13으로 지도, 들판, 3D 여행로를 지나 목적지 마을을 여는 순서를 실제 입력으로 확인했다. 아래 값은 `053bdb5`의 마을 진입 시점이다.

| 길 | 출발 → 목적지 | 길 ID | 도착 틱 | 상태 해시 |
| --- | --- | ---: | ---: | --- |
| 강가 | 남교진 → 안수포 | 1 | 2759 | `34d7ab398477c875` |
| 산길 | 쿠로다케 → 이와미나토 | 334 | 4724 | `62e5b456a0cfd5f7` |
| 해안 | 쿠로다케 → 아사시마 | 13 | 3823 | `4c7b28db0f8dbb71` |
| 숲길 | 자작숲 → 새벽숲 | 110 | 5389 | `2b701f5ad3371ad7` |

벨린 솔바늘의 저장 복제본을 `baff644`에서 열었다. 자작골 들판과 마을에서 F8을 두 번 눌러 화면을 전환하고, 시점을 회전했다. 두 화면 모두 `72001`틱 `5543a0905464274b`를 기록했다. 안개탑 장터에서 3D→2D→3D 전환, 회전과 Esc 복귀도 확인했다.

통합 소스 `baff644`의 6,288명 강가 전투에서 유닛 선택, 일시 정지, 대형 변경과 공격을 실행했다. 2D와 3D 모두 210틱 `848089a9d1f57c76`를 기록했다. Windows 배포판 `baff644`의 ZIP을 압축 해제한 뒤 남교진, 자작숲, 아사시마, 아사시마 나루와 안개탑 장터를 열었다. 배포판의 강가 전투는 105틱 `a7bd1bbb6ecfff67`, 산악 공성전의 2D와 3D는 480틱 `fc3f4229022453b5`였다. 대표 문화권 21곳의 마을 광장은 `a51c6c2`에서 확인했다.
