# 천추 UI 원칙

Nov 30, 2026 · @Youngjae

천추의 모든 화면은 아래 여덟 가지 원칙을 따른다. 크루세이더 킹스 3, 토탈 워, 문명 6, 인투 더 브리치, 하데스 같은 명작의 UI 결정과 셀리아 호덴트의 「게이머의 뇌」에서 가져왔다. 새 화면을 만들거나 고칠 때, 특히 다른 스레드가 일할 때 이 문서를 먼저 읽는다.

기준은 호덴트의 두 기둥이다. 사용성(바로 알아보고, 헷갈리지 않고, 실수를 되돌릴 수 있다)은 바닥이고, 몰입감(동기, 감정, 흐름)이 그 위다. 게임의 어려움은 전략과 선택에서 와야 하고, 메뉴를 찾는 데서 와서는 안 된다.

## 여덟 가지 원칙

| 원칙 | 배운 곳 | 천추에서 하는 법 |
| --- | --- | --- |
| 1. 명료함이 멋을 이긴다 | 인투 더 브리치: "멋진 아이디어도 명료함을 위해 버린다" | 한 화면에 글자 크기 세 단계까지. 남는 글자는 줄임표(…)와 툴팁으로, 절대 겹치지 않는다. 개발용 숫자(hash, fps)는 플레이어에게 안 보인다. |
| 2. 주 행동은 늘 보인다 | 토탈 워 트로이: 턴 끝내기가 알림 20개 뒤에 숨어 첫 턴에 40분 | 지금 가장 중요한 한 가지(다음 할 일, 한 달 보내기, 직접 싸운다)는 항상 같은 자리의 황금 버튼이다. 알림이 그 버튼을 가리지 못한다. |
| 3. 할 일은 목록으로, 한줄 문장으로 | 트로이의 "!" 버튼, 문명 6의 턴 버튼 | 놓친 일(놀고 있는 부대, 기다리는 나랏일, 빈 자리)은 이름이 들어간 한 줄로 모아 보여주고, 누르면 그곳으로 데려간다. |
| 4. 단계적으로 보여준다 | 크루세이더 킹스 3 튜토리얼: 글상자 67개를 3분의 1로 | 큰 메뉴 일곱 개(대화·관계 … 시스템)가 하위 메뉴로 펼쳐진다. 드문 명령은 접힌 채로(작전 ▸). 가르침은 플레이 중에, 필요한 순간에 한 줄로. |
| 5. 모르는 말은 그 자리에서 푼다 | 크루세이더 킹스 3·빅토리아 3의 중첩 툴팁 | 용어(권위, 민심, 혈통 등)에 마우스를 올리면 설명이 뜨고, 그 안의 용어도 다시 펼친다. 깊이는 두세 단계까지. |
| 6. 결과를 미리 보여준다 | 인투 더 브리치의 예고, 토탈 워의 전투 예측 | 명령을 내리기 전에 무엇이 바뀔지 숫자로 보여준다(은 -30, 질서 +2, 이길 확률). 어길 수 없는 일은 확인을 한 번 받는다. |
| 7. 모든 화면이 같은 패턴 | 닐슨 휴리스틱: 일관성과 표준 | 패널은 알약 탭, 오른쪽 위 ✕, 머리 끌기, Ctrl+F 찾기, 우클릭 빠른 메뉴, 아래쪽 행동 줄. 키는 단축일 뿐, 모든 명령은 마우스로도 된다. 색은 UiTheme 토큰에서만. |
| 8. 누르면 반응한다 | 하데스·스타듀 밸리의 손맛, 호덴트의 감정 | 모든 누름에 소리와 움직임(0.12초), 패널은 톡 뜨고, 화면 사이는 어두워졌다 밝아진다. 반응이 0.1초를 넘지 않는다. |

## 우리가 시험하는 것

남의 게임에서 가져온 원칙을 넘어, 천추가 먼저 해 보는 실험이다. 하나씩 넣고 화면으로 확인한 뒤 남길지 정한다.

- **다음 할 일 버튼**: 지도 오른쪽 위에 늘 같은 황금 버튼 하나. 숫자 배지가 놓친 일의 수를 알려 주고, 누르면 종류별로 묶인 할 일 목록이 펼쳐진다. 한 줄을 누르면 그 부대, 그 고을, 그 화면으로 바로 간다. 트로이의 "!"와 문명의 턴 버튼을 합친 것이다.
- **말로 찾기**: `/`의 행동 메뉴는 메뉴를 몰라도 하고 싶은 일을 한국어로 적으면 찾아 준다(오프라인 sense.bin).
- **접힌 명령**: 전투 작전 네 가지는 작전 ▸ 하나로 접혀 있다가 필요할 때 펼친다. 화면을 전장에 돌려준다.
- **개발 숫자 숨기기**: hash와 fps는 `--debug-hud`에서만 보인다.
- **부드러운 장면 전환**: 모든 장면 이동은 SceneFade로 어두워졌다 밝아진다. 움직임 줄이기 설정에서는 건너뛴다.

### 새 화면 점검표

1. 이 화면의 주 행동이 하나로 정해져 있고, 늘 같은 자리에 보이는가?
2. 패널에 알약 탭, ✕, 머리 끌기, Ctrl+F, 우클릭 메뉴가 있는가?
3. 모든 명령을 마우스로도 할 수 있고, 키는 툴팁에 적혀 있는가?
4. 640x360에서 글자가 겹치거나 넘치지 않는가? 영어로 바꿔도 그런가?
5. 숫자가 바뀌는 명령은 바뀔 값을 미리 보여 주는가?
6. 처음 보는 용어에 툴팁이 있는가?
7. 색, 크기, 움직임이 UiTheme 토큰에서 왔는가?
8. 스크린샷을 찍어 보고, 처음 보는 사람이 3초 안에 무엇을 누를지 아는가?

## 출처

- [Into the Breach dev on UI design: sacrifice cool ideas for the sake of clarity every time](https://gamedeveloper.com/design/-i-into-the-breach-i-dev-on-ui-design-sacrifice-cool-ideas-for-the-sake-of-clarity-every-time-) (Game Developer)
- [Deep dive: refreshing the Crusader Kings III tutorial mode through optimized UX](https://gamedeveloper.com/design/deep-dive-refreshing-the-crusader-kings-iii-tutorial-mode-through-optimized-ux) (Game Developer)
- [The Crusader Kings 3 team is working hard to make the game easier to learn](https://pcgamer.com/the-crusader-kings-3-team-is-working-hard-to-make-the-game-easier-to-learn) (PC Gamer)
- [Tooltips in tooltips](https://philip.design/blog/tooltips-in-tooltips) (Philip Hirschbühl)
- [Deep dive: evolving the UX/UI of A Total War Saga: Troy using player feedback](https://gamedeveloper.com/production/deep-dive-evolving-the-ux-ui-of-i-a-total-war-saga-troy-i-using-player-feedback) (Game Developer)
- [Design for joy: why games break traditional UX rules](https://ixdf.org/literature/article/design-for-joy-why-games-break-traditional-ux-rules) (IxDF, Celia Hodent의 사용성·몰입성 틀)
- Celia Hodent, *The Gamer's Brain* (2017), Jakob Nielsen의 열 가지 사용성 휴리스틱

이 문서는 docs/ui-principles.md로 내보내 다른 스레드가 따른다. 새 원칙은 이 문서에 먼저 적고 다시 내보낸다.
