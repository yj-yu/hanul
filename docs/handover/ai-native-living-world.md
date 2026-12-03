# AI-native living world / 살아가는 세계

Roadmap introduced 2026-11-30. The verified implementation entries below supplement CLAUDE.md and the handover memories.

## Product promise
The player lives a life, not a checklist. Pixel art is a modern visual language. War remains the core strategic payoff, while travel, work, love, loss, family, culture and peaceful ambitions are valid lives. Steam release is the goal.

## Runtime architecture
- Preserve authoritative deterministic simulation, Fix64, sorted iteration, separate seeded streams, command validation, WriteHash and Save/Load.
- Keep all inference outside sim/. No cloud AI required. Existing ISentenceEncoder/e5, FreeTalk, ActionCatalog, OrderParser, Soul and AiPersonality are the first integration seams.
- Tier 0: deterministic needs, relationships, work, travel and goals for all people.
- Tier 1: existing semantic retrieval and authored replies for ordinary interactions.
- Tier 2: optional downloaded local LLM for salient conversations, grounded on a bounded snapshot of speaker, relationship, memories, place and known lore. Never pass hidden world truth or unrelated player information.
- Generated dialogue is presentation, not authoritative world state. Any proposed action is an existing typed command or a validated action registry entry; reject unknown ids, impossible actions and unauthorized orders. Explicit acceptance for player commitments. Persist accepted commands and canonical consequences, not inference randomness.
- Async cancellation, bounded queue/context/output, cache where safe, graceful fallback to authored replies when disabled or unavailable. No inference on render or simulation tick.
- Benchmark model candidates on Korean and English, memory, latency, license and distribution rights before choosing a model. Do not bundle model weights until approved and verified.

## First vertical slice
1. Conversation journal with several turns, speaker names and actual remembered events.
2. Context builder with knowledge filtering and tests (no future or secret leakage).
3. Optional local provider interface and fake-provider tests; no required dependency or cloud call.
4. One conversation that turns a desire into an existing legal action, with preview and acceptance.
5. A remembered promise, fulfilled or broken via a real game event, influences a later meeting; save/load and replay test.
6. NPC daily routine shown in town and reflected in dialogue; distant people use coarse deterministic schedules.
7. Playable demo: arrive in town, meet a person, earn a living, form a bond, travel and fight, return to a changed town.

## Parallel ownership
Dialogue team: client/shared presentation and local inference adapter. Sim team: deterministic memory/needs only. Content team: original bilingual voices and events via generators. Art team: modern pixel environments, UI team: journal and conversation UX. Integration owner coordinates shared contracts, schema, enum tails, HotkeyTable, ui.csv and CI. Separate workspaces for overlapping work; small disjoint changes can land on main with verification.

## Release gates
- Offline fallback playable; local model optional, no mandatory API key.
- Baseline and compare frame time, memory and simulation tick; report actual hardware and measurements.
- Determinism, save migration, multiplayer command validation and battle balance (48 games per pairing, 37.5–62.5%).
- Korean and natural English; clear AI availability settings and accessibility.
- Verify third-party asset/model commercial licenses, applicable Steam AI-content disclosures and current release policies before publishing.
- Never call an untested feature shipped. Record actual CI, screenshots and playtest evidence.

## Shared experiences in town

Named residents on a paid market shift walk to a free street tile beside the market and stay there until the job ends. The town view reads the existing shift record and recalculates the path when the assignment changes. Re-entering a town during the shift reconstructs the same job from the save.

At nine in the morning, towns take turns offering one paid shift to two available resident drifters. The town pays both workers and records a single local news item. Eligible people who remember the same shift favor each other when work opens again, and their first ordinary reunion gains a little more regard. The scheduler visits the population once at that hour and considers at most eight available candidates in each town. Shift records and reciprocal memories use the existing save data.

At a friendly first reunion, the pair can also discuss taking the next shift together. The exchange appears on the existing conversations page and survives saving through the ordinary talk log. Its talk ID sits after the older talk IDs so existing saves still resolve their conversation indices.

Autonomous shifts have a three-day recovery window for both workers. A shift shared with a played hero keeps its existing seven-day window.

To write another remembered exchange, add a bilingual answer to the matching topic in `tools/talk/topics.py`. Give it a recall cue for the existing simulation memory. Set the cue's listener flag for shared events and choose how long the event stays relevant. `prefer_recent_memory=True` lets the newest matching memory lead the answer and puts its topic ahead of generic suggestions. Add a recall detail token only when a line needs a number or name that the memory already stores.

The first examples use the wages and town from a market shift, the refuge and destination from return-road advice, and the skill demonstrated in an independent school lesson. The subject index keeps the cost of a conversation proportional to the replies authored for its topics.

## 2026-12-02 KST · 검증해 합친 기능

- **장원과 시장**에서 목재·석재·철광석을 이웃 시장에 위탁한다. 발송은 실제 재고와 운임을 차감한다. 도착할 때 시세·길·시장 수용량을 다시 확인하고, 팔지 못한 물량은 창고에 자리가 날 때 되찾는다. 어린 시절 기억과 위탁 자료를 함께 담은 저장도 다시 읽었다. [통합 PR #557](https://github.com/yj-yu/hanul/pull/557)
- **포로의 재회**는 같은 사람을 나중에 다른 고을에서 다시 만났을 때 일어난다. 청하현에서 풀어 준 한비온을 낙운성에서 다시 만나 북관을 거쳐 솔벌까지 실제로 갔다. 양쪽 언어의 솔벌 도착은 12409틱 `8c34c7bd41a65a63`이었다. 직접 지난 일을 물으면 한비온이 그 고을과 목적지를 말한다. 이 회상은 실제로 자신을 풀어 준 사람과 이야기할 때 성립한다. [재회 #557](https://github.com/yj-yu/hanul/pull/557) · [대화 #559](https://github.com/yj-yu/hanul/pull/559)
- **여정 비교**는 지도에서 먼 목적지를 골라 연다. 경로를 지도에 고정할 수 있고, 맡은 일에 걸리는 시간을 고려한 마감도 확인할 수 있다. [여정 #531](https://github.com/yj-yu/hanul/pull/531) · [길 위험과 마감 #555](https://github.com/yj-yu/hanul/pull/555)
- **야전의 방어 시작**은 기존 전술 명령을 첫 틱에 한 번 적용한다. 6,080명 전투에서 2D와 HD-2D 모두 32개 아군 분대에 명령이 들어갔으며, 플레이 입력을 맞춘 두 실행은 `00aa51d40241cae9`였다. [야전 #537](https://github.com/yj-yu/hanul/pull/537)

Windows 중간 배포 기준은 `03c48301d4db667d3de5540029adb4b049c9c2cf`다. 별도 폴더에 ZIP을 풀고 그래픽 모드에서 장원을 열었다. 시드 13으로 1650틱까지 진행해 `96581e0e6ca683cc`를 확인했다. 이 커밋에는 위탁 판매와 포로 재회가 포함되고, 대화 응답은 이후 #559에서 들어갔다.

### 도시 공사와 피란

- 장원에서 보내려는 자재를 고르면 도시의 실제 공사 수요가 표시된다. 바람재 제련소에 석재 5개를 보내고 3600틱에 영수증을 열었다. 일반 건설 진행으로 18000틱에 2단계가 됐다. 거리에서는 자재가 모자란 수레, 자재가 쌓인 현장, 공사 후 자리가 구분된다. 2D와 HD-2D는 같은 공사 상태를 사용했다. [자재 위탁 #563](https://github.com/yj-yu/hanul/pull/563) · [거리의 공사 #562](https://github.com/yj-yu/hanul/pull/562)
- 먼 목적지로 이동할 때 첫 구간의 식량값과 관문 통행세가 보인다. 검증에서는 은 20에서 식량값 1과 통행세 9를 차감했다. 취소한 실행에서는 같은 시점의 상태가 바뀌지 않았다. [여정 비용 #567](https://github.com/yj-yu/hanul/pull/567)
- 주민에게 감사를 얻은 영웅이 이끄는 야전에서는 출전 전에 현지 지형을 볼 수 있다. 약도와 실제 전장에서 같은 여울 90칸을 확인했다. [현지 정찰 #565](https://github.com/yj-yu/hanul/pull/565)
- 피란민은 출발 고을에서 이웃 고을까지 실제 이동 시간을 거친다. 안수포에서 떠난 하토가 건정주에 도착했고, 도착 후 대화에서 안수포를 떠난 일을 기억했다. 양쪽 언어에서 5894틱 `6adbea534eb388da`였다. [피란길 #572](https://github.com/yj-yu/hanul/pull/572)
- 시드 523의 비민바람은 바람재 홍수로 돌골에 피신한 뒤 북관에서 실제 구호 소식을 들었다. 두 구간을 돌아와 41357틱에 구호를 보낸 영웅과 다시 이야기했다. 주막·서당과 함께 검증한 두 언어의 실행 상태는 `63dc3693458584b7`이었다. [구호 후 귀환 #583](https://github.com/yj-yu/hanul/pull/583)

다음 Windows 중간 배포 `Hanul-windows-local-29c356a.zip`은 main `29c356ac4f5833ecd8e678d380481bc05914b51a`를 사용했다. SHA-256은 `f6382733c517b50559f79ca566eca62da9a9a83544ab38a92ca8b8b4939e2112`다. 별도 폴더에 풀어 한뫼 캠페인 새 게임을 실행했고 42틱 `4375b5a465590dea`에서 게임 화면을 확인했다. 위 피란길까지 포함한다.

### 길에서 만나고 마을에서 다시 보는 사람들

- 돌골 거리에서는 비민바람이 실제로 도착한 뒤 이름 있는 주민이 늘었다. 주민에게 우클릭으로 말을 건 뒤 다시 떠나는 것을 확인했다. 거리의 주민 목록은 실제 체류 여부를 따른다. [주민의 입출경 #593](https://github.com/yj-yu/hanul/pull/593)
- 같은 길을 반대 방향으로 걷는 백리 설을 5911틱에 마주쳤다. 가까이 왔을 때 이름이 나타나고, 바람재 도착 뒤에는 길에서 사라졌다. 한국어 HD-2D와 영어 2D 실행은 7027틱에서 같은 `de8b632446e2c8ed`였다. [길 위의 여행자 #611](https://github.com/yj-yu/hanul/pull/611)
- 은퇴하는 영웅은 같은 고을에 있는 후계자에게 진행 중인 공공 구호를 건넬 수 있다. 담설이 4501틱에 인수하고 8162틱에 같은 물자를 바람재에 전달했다. 별도의 주민 구호에서는 실제 물자가 도착한 뒤 수레와 제방 자재가 보였고, 도착 이틀 뒤로 날짜가 바뀌자 치워졌다. [후계자의 구호 #592](https://github.com/yj-yu/hanul/pull/592) · [고을의 구호 수레 #608](https://github.com/yj-yu/hanul/pull/608)
- 주막 단골이 자기 일정으로 돌아올 때 다시 방을 내줄 수 있다. 제자는 다른 고을까지 실제로 이동한 뒤 배운 기술로 서당 수업을 열 수 있다. [단골 #566](https://github.com/yj-yu/hanul/pull/566) · [제자의 서당 #576](https://github.com/yj-yu/hanul/pull/576)
- 고지 사격 훈련에서는 같은 수의 병사가 고지와 개활지에서 다른 결과를 냈다. 양쪽 모두 승리했고, 1,000틱에 남은 장창병은 고지 20명과 개활지 10명이었다. 6,288명 야전에서는 여울 진입과 선택한 분대의 현재 전열을 2D와 HD-2D 양쪽에서 확인했다. [고지 훈련 #599](https://github.com/yj-yu/hanul/pull/599) · [여울 #591](https://github.com/yj-yu/hanul/pull/591) · [전열 #590](https://github.com/yj-yu/hanul/pull/590)

Windows 중간 배포 `Hanul-windows-local-4c4bbdc.zip`은 `4c4bbdce985c6c4a96bffaa7f53f1cab188a21a3`에서 만들었다. SHA-256은 `cf85048177dc957520b0b717ea1ba662a1bc579076d6a056440b691efd7caefa`다. 새 폴더에 풀어 실제 한뫼 영웅으로 1650틱에 마을에 들어갔다. 실행 상태는 `6e291b5e48ca6e2e`였다. 이 배포는 구호 수레와 길 위 여행자를 합치기 전에 만들었다.

### 장날과 군영에서 이어지는 변화

- 대장날에 일정이 비어 있는 주민은 이웃 고을에서 실제로 출발해 이동 시간이 지난 뒤 도착한다. 장터의 등과 깃발도 현지 대장날이 시작하고 끝날 때 나타나고 사라진다. 시드 26의 90일 회귀에서는 기존 영웅의 밤 90회와 식사 84회 기록, 최종 상태 `f5d7471665088dce`가 일치했다. [장날의 왕래 #607](https://github.com/yj-yu/hanul/pull/607) · [광장 등과 깃발 #620](https://github.com/yj-yu/hanul/pull/620)
- 장터에서 가람한결과 두 차례 일했고, 두 사람 모두 실제 품삯을 받았다. 가람한결은 그 사이 가는 편과 오는 편을 자기 일정으로 움직였다. 후속 만남의 기억과 급료는 같은 사람에게 연결된다. [장터 일 #624](https://github.com/yj-yu/hanul/pull/624)
- 솔벌 전투에서 돌아온 부대의 정기 충원 3명을 장창병에 배정했다. 다음 전장에서는 장창병 40명이 나왔고 일반 충원 쪽에는 37명이 나왔다. 총병력 104명과 군량은 같았다. 별도 북관 실행에서는 시야에 들어온 보급로 위협을 확인하고 지도에서 후퇴를 명령한 뒤 실제로 배급이 이어졌다. [우선 충원 #609](https://github.com/yj-yu/hanul/pull/609) · [보급선 확인 #623](https://github.com/yj-yu/hanul/pull/623)
- 바람재에서 돌골로 가는 산길의 돌무더기와 여울을 같은 장면에서 확인했다. 절벽과 여울을 함께 적용한 렌더의 수치는 252 드로 호출과 190,082 프리미티브였다. [절벽 #615](https://github.com/yj-yu/hanul/pull/615) · [여울 #627](https://github.com/yj-yu/hanul/pull/627)
- 오대륙 지도 318지역과 43세력에서 AI 행군 탐색의 임시 저장공간을 재사용한다. 10,800틱 두 시드의 지도 계산 할당은 각각 2,011.4→39.7MB와 1,944.3→41.6MB였다. 전투 결과, 점령, 일별 상태와 여섯 저장은 일치했다. 틱 시간의 방향은 시드마다 달랐다. [행군 탐색 #629](https://github.com/yj-yu/hanul/pull/629)

Windows 중간 배포 `Hanul-windows-local-d288307.zip`은 main `d2883076825adcf398b8b9b545ba52378a37a5ab`을 사용했다. SHA-256은 `de7a15bffc55fd0326b8f16934a355d528b1707a8a45437d0072e5c0b6b6a714`이다. 새 폴더에 풀어 한뫼 캠페인으로 1650틱에 백수관 마을 HD-2D 화면을 열었고 상태 `a49d46744c344441`을 확인했다. 위 여정 중 보급선 확인과 행군 탐색은 이 배포 이후에 합쳤다.

### 여행 기록, 장원 식탁과 계속 바뀌는 고을

- 바람재에서 백수관을 첫 목적지로 고르고 청하현을 두 번째로 붙였다. 도중 정차 상태에서 지도 Shift+우클릭으로 선택한다. 실제 도착은 각각 4815틱과 7905틱이었다. 두 번째 구간은 백수관에서 통행세와 길 상태를 다시 살피고 플레이어의 출발 입력을 기다렸다. 네 구간 기록이 남았다. [두 번째 목적지 #637](https://github.com/yj-yu/hanul/pull/637) · [통과 기록 #628](https://github.com/yj-yu/hanul/pull/628)
- 길 위에서 서진설과 인사하면 그 시점의 행적이 인물 찾기에 남는다. 바람재에 도착한 뒤에는 길에서 더 보이지 않았다. 돌골에서는 실제 출발지 쪽 성문으로 들어온 방문객이 마을 안으로 걸어왔다. [실제 여행자와 인사 #648](https://github.com/yj-yu/hanul/pull/648) · [성문 입장 #643](https://github.com/yj-yu/hanul/pull/643)
- 직접 잡은 생선 세 마리를 장원에 맡겼다. 다음 끼니 한 마리를 써 두 마리가 남았고 식탁 품목 수가 하나에서 둘로 늘었다. 640×360에서 장원의 방어 탭과 집사 정책을 두 언어로 클릭했다. 별도 동료 품삯 화면은 실제 다음 품삯과 현재 공동 자금을 비교한다. [장원 식탁 #632](https://github.com/yj-yu/hanul/pull/632) · [장원 화면 #642](https://github.com/yj-yu/hanul/pull/642) · [동료 품삯 #646](https://github.com/yj-yu/hanul/pull/646)
- 바람재 홍수 때 길가가 실제 침수된 기간에 고인 물 여섯 곳이 나타났다. 아사시마의 낮은 사암 해안과 청하현 수로가 하천과 바다에 이어지며, 수로 벽의 물에 젖은 바닥을 두 카메라 방향에서 확인했다. [홍수 #651](https://github.com/yj-yu/hanul/pull/651) · [사암 해안 #635](https://github.com/yj-yu/hanul/pull/635) · [수로 제방 #650](https://github.com/yj-yu/hanul/pull/650)
- 고정소수점의 1 미만 제곱근 계산을 개선했다. 비 오는 강 전투 6,080명 판의 반복 실행 시간이 평균 12.4% 줄었다. 다른 지형에서는 효과가 달랐으며 전투 38건과 저장 6개의 내용은 기존과 일치했다. [고정소수점 계산 #645](https://github.com/yj-yu/hanul/pull/645)

Windows 중간 배포 Hanul-windows-local-1c339a8.zip은 main 1c339a8ccfd14814d72a36d89325b348b88b4ae9를 사용했다. SHA-256은 e610d4e0a167956b50f1fffe6dd15625406d00b096de7afe58c7dab06fb07adc다. 새 폴더에 풀어 실제 한뫼 캠페인에서 1650틱 HD-2D 마을 화면과 상태 b30af606ead9ac4f를 확인했다. 청하현 수로 제방은 이 배포를 만든 뒤 합쳤다.

### 집, 생업과 순례

- 집이 있는 고을에서 내 집 간판을 누르면 문까지 실제로 걷는다. 범하늬결이 마을에 있을 때 여덟 시간 쉬자 거친 잠 기록과 숙박비 없이 호감이 30에서 31로 올랐다. 여행 중인 식구와 포로는 이 저녁에 참여하지 않는다. [내 집 #669](https://github.com/yj-yu/hanul/pull/669)
- 서소진이 실제로 차린 찻집에서 2시간을 보내 공연 숙련이 0에서 2로 올랐다. 수업료 은 3은 주인의 주머니로 들어갔고 찻집 장부에도 기록됐다. 후원한 순례자가 실제로 성지에 도착해 그 사람을 다시 만났을 때 그가 겪은 일을 듣고 신앙 숙련과 기억을 남겼다. [찻집 수업 #668](https://github.com/yj-yu/hanul/pull/668) · [성지 재회 #639](https://github.com/yj-yu/hanul/pull/639)
- 같은 상단의 장부를 방문했을 때 실제 수레는 두 대에서 세 대, 거래 실적은 0에서 124로 바뀌었다. 위탁 석재를 보낸 별도 여행에서는 지배권이 바뀌자 수레가 돌아왔고 수취 가능 상태가 되자 길에서 사라졌다. [상단 장부 #640](https://github.com/yj-yu/hanul/pull/640) · [위탁 수레 #654](https://github.com/yj-yu/hanul/pull/654)
- 은 한 냥에 못 미치는 약탈도 실제 재고가 줄면 도시 해시를 갱신한다. 시드 211에서 저장을 거치지 않은 실행과 저장한 뒤 이어간 실행은 같은 값 776b762f4a73da98을 냈고, 수정 전후 원시 저장 파일은 바이트 단위로 일치했다. [도시 해시 #671](https://github.com/yj-yu/hanul/pull/671)

- 낙운성에서 청하현으로 가는 길에서 직접 구한 생선 세 마리 중 두 마리를 눌한결과 나눴다. 충성도는 50에서 51로 올랐다. 바람재에서 돌골로 처음 들어간 뒤에는 도착 표시가 뜬 상태로 걸을 수 있었고, 클릭할 때만 엽서를 펼쳤다. [동료 식사 #663](https://github.com/yj-yu/hanul/pull/663) · [도착 표시 #673](https://github.com/yj-yu/hanul/pull/673)

### 카메라와 Windows 플레이테스트

- 후지가마 등불길에 직접 만든 Blender 등롱 세 기와 현무암 층을 추가했다. 해안과 숲길의 야간 지면과 여행자 옷이 더 잘 읽히도록 조정했다. 아사시마 갯길의 보정 전후에는 D 키로 39.22픽셀씩 움직였고, 숲의 낮 화면은 PNG까지 같았다. [등롱 #659](https://github.com/yj-yu/hanul/pull/659) · [현무암 지형 #664](https://github.com/yj-yu/hanul/pull/664) · [야간 조명 #672](https://github.com/yj-yu/hanul/pull/672)
- 벨린 솔바늘의 이전 저장 복제본을 불러와 자작골 마을과 들판에서 3D 버튼 두 번과 왼쪽 회전 키 두 번을 사용했다. 양쪽 모두 72001틱 d93ee15005f64a71, 카메라 0도에서 -16도였다. 고을은 한국어와 영어 640×360에서 탭 8개, 축제 카드, 장부, 건설 안내를 실제로 확인했다. [고을 헤더 #662](https://github.com/yj-yu/hanul/pull/662) · [축제 일정 #657](https://github.com/yj-yu/hanul/pull/657)
- 통합 후보 935dfb19201bace292b7a613d0ce11ded3f3c0e1의 시뮬레이션과 대화 검사 1385건, 서버 검사 13건이 통과했다. 번역 4679개와 HD-2D 파일 520개를 검사했고 Windows에서 마을과 길을 열었다. 동일 시드 211과 틱 1650에서 소스로 실행한 클라이언트와 프리뷰 ZIP의 실행 상태는 모두 2eb132e4ed908e8c였다. 프리뷰 ZIP의 SHA-256은 406ea57556179fae9e0c508db6b8d50012116d0f6c6b62a4f4444d3b12b7383c다.
- 재섬과 갈고리섬 사이 늪지에서는 연못 가운데와 얕은 가장자리의 색을 나누고 젖은 퇴적층을 넣었다. 같은 클릭에서 37.03픽셀을 걸었고 물과 마른 땅 96지점의 판정이 일치했다. 인근 나루길의 대조 PNG는 바이트 단위로 같았다. [늪지 연못 #675](https://github.com/yj-yu/hanul/pull/675)
- 통합 후보로 바람재에서 출발해 백수관을 거쳐 청하현까지 갈 때 이동 중 저장했다. 새 화면에서 불러온 뒤 네 구간의 출발을 직접 눌렀고 한국어와 영어의 최종 상태는 2117f2aed03f1e4f로 같았다. 여정이 붙은 슬롯은 포맷 2를 쓰고 일반 슬롯은 바이트가 같은 포맷 1을 쓴다. [여정 저장 #678](https://github.com/yj-yu/hanul/pull/678)

### 전시 교역과 고을의 식량 회복

- 전쟁이나 적군 때문에 닫힌 고을 사이에서는 정기 교역과 화면에 보이는 상단 수레의 신규 적재가 모두 멈춘다. 이미 실은 수레가 닫힌 길에 닿으면 출발지 재고로 화물을 돌려보낸다. 휴전하거나 적군이 물러나면 기존 상인들이 실제 차익과 운송량으로 교역을 재개한다.
- 전쟁으로 막힌 교역로가 있는 고을은 식량 재고가 수요의 60% 이하, 그 밖의 고을은 25% 이하일 때 피란할 수 있다. 고을마다 하루 한 사람까지 열린 육로로 떠난다. 이름 있는 피란민은 고향의 재고가 수요의 75% 이상으로 돌아오고 안전한 육로가 이어지면 귀향한다. 플레이어가 보탠 식량과 상인이 실어 온 식량은 같은 장터 재고에 들어가며, 가격은 다음 장터 정산에서 그 재고를 반영한다.
- 시드 211의 기본 국경전 AI로 40일을 진행했다. 돌골의 주민 31번은 6일에 피란길에 올라 20일에 돌아왔고, 37번 주민은 8일에 따로 피란했다.
- 기존 전시 저장을 한국어와 영어 640×360에서 각각 열어 장터에서 생선 3마리를 직접 건넸다. 두 실행 모두 재고 0→3을 표시했고 캠페인 상태는 27859d3be528d349로 일치했다. 자동 테스트는 피란과 귀향, 전시 화물 반송, 실제 휴전 명령 후 교역 재개, 도중 저장·재실행을 확인한다.
- 출발지 장터의 구호 수레 메뉴에서 이동 중인 수레와 최근 입고 결과를 확인할 수 있다. 성공하면 도착지에 이틀 동안 수레와 식량 자루가 보인다. Windows에서 백수관에서 북관으로 보낸 쌀 10짐이 입고됐고 북관의 식량 재고가 0%에서 100%로 채워졌다. 두 화면의 7200틱 상태 해시는 `4202deb380c9209f`였다. 포위로 화물이 돌아온 경우에는 출발지에 반송 소식이 뜨고 도착지에 물자가 생기지 않았다. 최근 입고와 반송 기록은 재접속 후에도 남으며, 도착지의 수레와 자루는 남은 기간만큼 표시된다. 이전 캠페인 저장도 계속 열 수 있다.

## 야전 밸런스 실험

기준 `519ca927`에서 21조합 × 48경기와 편차가 큰 6조합 × 24경기를 실행했다. 총 1,152경기 중 오류·무승부는 0건이었다. 6조합 중 4개는 추가 시드에서도 목표 승률 범위인 37.5–62.5%를 벗어났다.

기병의 노출 기마궁 요격 실험은 천원과 자르가이 사례의 편차를 키웠다. 6,080명·1,800틱 네 쌍의 실행에서 중앙값은 15.08초에서 19.58초로 늘었다. 사격선의 조기 철수 실험은 천원–카람사르에서 천원이 72경기 중 14승에서 25승으로 늘었으나 하한인 27승에 이르지 못했고, 대조 조합에도 승패 변화가 있었다. 두 후보는 실험으로 보존했다.
