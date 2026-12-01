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

## 2026-12-02 KST · 검증해 합친 기능

- **장원과 시장**에서 목재·석재·철광석을 이웃 시장에 위탁한다. 발송은 실제 재고와 운임을 차감한다. 도착할 때 시세·길·시장 수용량을 다시 확인하고, 팔지 못한 물량은 창고에 자리가 날 때 되찾는다. 어린 시절 기억과 위탁 자료를 함께 담은 저장도 다시 읽었다. [통합 PR #557](https://github.com/yj-yu/hanul/pull/557)
- **포로의 재회**는 같은 사람을 나중에 다른 고을에서 다시 만났을 때 일어난다. 청하현에서 풀어 준 한비온을 낙운성에서 다시 만나 북관을 거쳐 솔벌까지 실제로 갔다. 양쪽 언어의 솔벌 도착은 12409틱 `8c34c7bd41a65a63`이었다. 직접 지난 일을 물으면 한비온이 그 고을과 목적지를 말한다. 이 회상은 실제로 자신을 풀어 준 사람과 이야기할 때 성립한다. [재회 #557](https://github.com/yj-yu/hanul/pull/557) · [대화 #559](https://github.com/yj-yu/hanul/pull/559)
- **여정 비교**는 지도에서 먼 목적지를 골라 연다. 경로를 지도에 고정할 수 있고, 맡은 일에 걸리는 시간을 고려한 마감도 확인할 수 있다. [여정 #531](https://github.com/yj-yu/hanul/pull/531) · [길 위험과 마감 #555](https://github.com/yj-yu/hanul/pull/555)
- **야전의 방어 시작**은 기존 전술 명령을 첫 틱에 한 번 적용한다. 6,080명 전투에서 2D와 HD-2D 모두 32개 아군 분대에 명령이 들어갔으며, 플레이 입력을 맞춘 두 실행은 `00aa51d40241cae9`였다. [야전 #537](https://github.com/yj-yu/hanul/pull/537)

Windows 중간 배포 기준은 `03c48301d4db667d3de5540029adb4b049c9c2cf`다. 별도 폴더에 ZIP을 풀고 그래픽 모드에서 장원을 열었다. 시드 13으로 1650틱까지 진행해 `96581e0e6ca683cc`를 확인했다. 이 커밋에는 위탁 판매와 포로 재회가 포함되고, 대화 응답은 이후 #559에서 들어갔다.

## 야전 밸런스 실험

기준 `519ca927`에서 21조합 × 48경기와 편차가 큰 6조합 × 24경기를 실행했다. 총 1,152경기 중 오류·무승부는 0건이었다. 6조합 중 4개는 추가 시드에서도 목표 승률 범위인 37.5–62.5%를 벗어났다.

기병의 노출 기마궁 요격 실험은 천원과 자르가이 사례의 편차를 키웠다. 6,080명·1,800틱 네 쌍의 실행에서 중앙값은 15.08초에서 19.58초로 늘었다. 사격선의 조기 철수 실험은 천원–카람사르에서 천원이 72경기 중 14승에서 25승으로 늘었으나 하한인 27승에 이르지 못했고, 대조 조합에도 승패 변화가 있었다. 두 후보는 실험으로 보존했다.
