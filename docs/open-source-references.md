# 참고한 오픈소스 프로젝트와 한울의 확장 구조

한울은 상업 출시를 목표로 하므로 GPL/AGPL 코드는 한 줄도 가져오지 않는다. 아래 프로젝트들은 **구조와 발상**만
참고했고, 실제 코드는 모두 한울 자체 구현이다. 반입한 에셋과 라이브러리 목록은 저장소 루트의 `THIRD_PARTY.md`에 있다.

| 프로젝트 | 라이선스 | 참고한 것 | 한울에 반영된 모습 |
| --- | --- | --- | --- |
| Unciv (Civilization V 재구현, Kotlin) | MPL-2.0 | 룰셋 전체가 JSON. 문명·유닛·건물·기술이 데이터이고, 효과는 `uniques`라는 문장형 규칙 문자열("[+20]% Strength when attacking")로 표현되어 모드가 새 규칙을 쓰지 않고 조합만 한다. 모드는 기본 룰셋을 통째로 바꾸거나(총 모드) 위에 덧씌운다(확장 모드). | `content/<pack>/`의 JSON 팩, `pack.json`의 `dependencies`와 네임스페이스. 다음 단계: 유닛 태그(`anti_cavalry`, `armor_piercing`)를 Unciv의 uniques처럼 **숫자 매개변수가 붙는 규칙 문장**으로 넓히고, 팩이 기존 id를 덧씌우는 "확장 팩" 로드 순서를 명시한다. |
| OpenRA (Command & Conquer 계열 엔진, C#) | GPL-3.0 (코드 미참조) | 모든 액터가 YAML의 **trait 목록**으로 정의되고, 엔진은 trait 조합만 실행한다. 모드는 `mod.yaml`로 규칙·맵·에셋을 묶고, 맵마다 규칙 덮어쓰기를 허용한다. 결정론적 동기 시뮬레이션과 주문(order) 기반 네트워킹. | 한울의 명령(Command) 전용 입력과 결정론 해시는 같은 계열의 설계. 다음 단계: 병종의 능력을 trait 목록으로 선언하고(`traits: ["charge", "volley", "trample"]`) 시뮬이 trait 테이블만 실행하도록 하여 새 병종이 코드 없이 추가되게 한다. |
| Battle for Wesnoth (C++) | GPL-2.0+ (코드 미참조) | WML(마크업)으로 캠페인·시나리오·유닛·이벤트를 쓰고, 이벤트는 `[event] name=turn 3 … [/event]` 같은 **트리거-조건-행동** 구조. 유닛 승급 트리(advancement)와 특성(trait)이 데이터. Lua를 WML 안에 끼워 복잡한 연출을 처리. | 한울의 `events` JSON(연대기·사건)은 같은 트리거-조건-행동 구조로 간다. 인물의 성격(`CharacterTrait`)은 Wesnoth의 유닛 특성처럼 생성 시 두 개가 붙는다. 스크립트는 넣더라도 **표현(연출) 층에만**, 시뮬은 데이터로만 움직인다. |
| Cataclysm: DDA (C++) | CC-BY-SA 3.0 (코드·데이터 미참조) | JSON 객체가 `copy-from`으로 다른 객체를 상속하고 `extend`/`delete`로 배열을 부분 수정한다. 수천 개 아이템이 이 상속으로 유지된다. 모드는 로드 순서대로 덮어쓴다. | 다음 단계: 모든 콘텐츠 JSON에 선택적 `"extends": "core:unit/hanmoe_infantry"`를 허용해 변형 병종·인물·사건을 짧게 쓴다. 스키마 검사는 상속 전개 후에 수행. |
| Freeciv (C) | GPL-2.0+ (코드 미참조) | 룰셋이 `.ruleset` 파일 묶음(civ2civ3, classic 등)으로 서버에 통째로 로드되고, 클라이언트는 룰셋 정보를 서버에서 받는다. 효과(effects)는 "요구 조건 벡터 + 효과 값" 표로 표현. | 한울 서버와 클라이언트가 같은 `ContentDatabase.Version`을 비교하는 구조와 같다. 효과 표(조건 → 수치)는 문화 보너스·지형 보너스를 넓힐 때 쓸 모양. |
| Godot 4 (엔진) | MIT | 리소스 로딩을 `res://` 가상 경로와 import 파이프라인으로 분리. | 생성 에셋(PNG, 폰트, 소리)은 import 파이프라인 대신 `FileAccess`로 직접 읽어 CI와 헤드리스 실행에서도 에디터 없이 동작한다(`GroundArt`, `UiSkin`, `GameAudio`). |
| Kenney 에셋 (아트·소리) | CC0 | 9-slice 패널 규격(48×48, 모서리 16px), 인터페이스 소리 묶음의 이름 규칙(`click_001`…). | `UiSkin`(StyleBoxTexture 9-slice), `GameAudio`(이름 + 번호 변형 재생). |

## 한울이 확장 가능한 플랫폼이 되기 위한 규칙

1. **모든 것은 데이터다.** 문화·병종·지역·시나리오·달력·사건·인물 이름 규칙은 `content/<pack>/`의 JSON이고 `content/schema/`로 검증된다. 시뮬 코드에 콘텐츠 id를 박지 않는다.
2. **팩은 네임스페이스를 가진다.** `core:` 외의 팩은 자기 네임스페이스로만 id를 만들고, `pack.json`의 `dependencies`로 의존을 밝힌다. 서버와 클라이언트는 `ContentDatabase.Version`이 같아야 같은 판에 들어간다.
3. **규칙은 어휘다.** 병종 태그, 장수 기술 종류, 인물 성격, 사건 종류는 닫힌 어휘를 시뮬이 실행하고, 콘텐츠는 어휘를 조합한다. 새 어휘를 더할 때는 결정론 테스트와 해시·저장 왕복을 함께 더한다.
4. **표현은 바꿔 끼울 수 있다.** 스프라이트는 텍스트 격자에서, 지도는 지역 JSON에서, 땅과 장식은 스크립트에서 생성된다. 외부 에셋은 `THIRD_PARTY.md`에 출처·라이선스를 적고 라이선스 원문을 옆에 둔다.
5. **시뮬은 결정론, 서사는 자유.** LLM·스크립트·랜덤 연출은 표현 층에서만 돌고, 시뮬의 상태를 바꾸는 입력은 명령(Command)뿐이다.

## 다음에 넣을 확장 장치 (우선순위 순)

1. `extends` 상속과 팩 덮어쓰기(로드 순서, `override: true`) — 변형 병종·맥겨레 병종을 짧게 쓰기 위해.
2. 병종 trait 어휘 확장(`charge`, `volley`, `trample`, `stone_footed`, `forest_born`, `terrifying`, `amphibious`, `swift`, `elusive`, `giant`, `marsh_born`) — 맥겨레 용병의 전장 특성.
3. 사건(Event) 데이터: 트리거(날짜·계절·인물 상태·지역 상태) → 조건 → 행동(관계 변화, 충성, 은, 병력, 연대기 문장) — 영웅입지전 모드의 뼈대.
4. 모드 폴더(`content/` 밖의 사용자 팩)와 Steam 워크숍 매핑.
