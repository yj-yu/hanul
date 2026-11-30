# 천추 도트 아트 백로그 (도트 스프라이트와 타일 아트 채우기 스레드)

순서대로 한 사이클(약 1시간)에 하나씩. 끝나면 [x]와 PR 번호.

- [x] 마을 사람 10종 × 21문화 (SpriteGen folk.json) — PR #33
- [x] 전투 효과 시트: 불꽃·연기·먼지·피격 불꽃·불씨·화살·불화살 (tools/fxpaint) — PR #33
- [x] 마을 바닥: 지역 지형 바탕+얼룩, 울퉁불퉁한 흙길·바퀴 자국, 부유한 마을 돌길, 항구 모래·파도, 풀·꽃·자갈 (TownGround) — 2차
- [x] 유닛 공격 동작: 휘두르기(손 기준 회전)·찌르기·활 반동, 후속동작·피격·쓰러짐 프레임 — 3차
- [x] 공성 병기: 충차(3프레임)·운제(다리 올림/내림)·사다리·잔해, 불꽃·연기 연결 (PR #44). 투석기·노포는 시뮬에 없음, 생기면 추가
- [x] 배: 정크·긴배·다우 군선과 상선, 진영 색 돛 (PR #64). 항구 장식은 남음
- [ ] 들판(FieldView) 야생 타일·식생·동물(사슴·멧돼지·새) — 탐험 스레드와 협의
- [ ] 장원 건설용 건물 도트(문화별 지붕) — 장원 스레드와 협의
- [x] 아이템·유물 아이콘 32px 생성기 tools/iconpaint (Higgsfield 아이콘에 없는 49종, 2026-11-30). 교역품 아이콘은 남음
- [x] 날씨 파티클 스프라이트 (빗방울·눈송이·안개 덩어리·번개) — PR #67, fx/weather.png
- [x] 마을 장식 생물: 닭·개·고양이·소달구지 — PR #70, fx/animals.png
- [x] 장수 전용 공격 이펙트(문화 기술별 색 이펙트) — PR #73, fx/skills.png

참고 자료: 문화별 도시 컨셉 아트 21장(PR #45) tools/higgsfield/library/cities/city_<culture>.webp + README.md 스타일 가이드(성벽·지붕·랜드마크·시장·관아·병영·사람, 16px 격자, 실루엣 우선, 재질당 2-3단 명암). 마을 건물·주민을 그릴 때 이걸 따른다. 사본은 /mnt/project-files/screenshots/cities/.

## 우선순위 (Youngjae 2026-11-30 03:00: "그래픽 작업도 개선해")
- [x] 아이템 아이콘을 보물고 목록 줄마다 (PR #103). 지금 아이템 목록은 보물고뿐; 새 아이템 화면이 생기면 ItemIcons.For 사용
- [ ] 전투 가독성·손맛: 피격 번쩍임, 먼지, 깃발, 조명
- [ ] 지도 가독성: 군대 표시, 깃발, 조명
- [ ] 마을·인물 도트 다듬기 (pixelart-style.md 기준)

## 호평받는 효과 목록 (Youngjae 2026-11-30 03:14: "기존 게임들에서 호평받는 효과들은 다 적용해") — 저사양 유지
- [x] 발밑 그림자, 피아 구분 테두리, 왼쪽 보는 병사 위치 버그 (PR #108)
- [x] 깃발 천 흔들림 (fx/banners.png)
- [x] 히트스톱 (장수 일격·처치 때 몇 프레임 멈춤) — PR #113
- [x] 화면 흔들림 절제 (방향성, 감쇠, 옵션) — PR #113
- [x] 칼 궤적 (장수·기병 휘두르기 잔상) — PR #113
- [x] 먼지·파편 (기병 먼지, 흙·나무·돌 조각) — PR #114
- [x] 2D 동적 조명 (불, 횃불, 기술 빛) — PR #115. 해 방향 그림자는 남음
- [x] 기술 블룸 (PostFx bloom) — PR #115
- [x] 날씨 입자 보강 (바람 방향, 빗물 튐, 쌓이는 눈) — PR #122 (돌풍 바람, 젖은 땅·물웅덩이, 쌓이는 눈)
- [x] HD-2D 느낌 피사계 심도 (PostFx tilt: 전투 0.7, 캠페인 0.45) — PR #117
- [ ] 지도·마을에도 같은 원칙 적용 (빛, 그림자, 입자) — 마을 해 방향 그림자 PR #124 완료; 마을 젖은 땅·눈 쌓임 #194 완료; 남음: 지도 입자

## Youngjae 2026-11-30 04:05: "도트 그래픽으로 아름다움을 느껴야돼 아트웍이 필요하면 mcp 적극 활용해"
- [x] 전장 지형 타일 10종 Higgsfield 회화 → tools/mappaint/painted.py (PR #129, 10크레딧)
- [x] 문화별 마을 바닥 21종 PR #134 (21크레딧). 남음: 문화별 소품·나무·빛 색 (Youngjae 04:10 "독특한 마을들의 분위기 낼때도, 지형들 만들때도"): 문화마다 포장길·광장 바닥, 마을 풀밭 색, 소품
- [ ] Higgsfield/Figma로 참조 아트를 만들고 도트 규칙(팔레트 스냅, 셀아웃)으로 다듬어 넣기: 전장 지형 타일, 마을 바닥, 지도 장식부터 (초상·키아트는 Higgsfield 스레드 몫)

## 품질 기준 (Youngjae 2026-11-29 15:58: "도트 작업을 아주 잘 해야돼")
매 회차: 깔끔한 외곽선, 의도한 팔레트, 읽히는 실루엣, 제대로 된 명암, 애니메이션 타이밍. 도시 스타일 가이드(PR #45)와 Higgsfield 건물 스프라이트(PR #49, client/assets/town/hf)에 맞춘다. 약한 예전 스프라이트는 다시 그린다.
- [x] 다시 그리기: 공성 병기 충차 지붕, 운제 다리 (PR #44)
- [x] 다시 그리기: 주민 10종 실루엣·명암 점검 (옷 다섯 벌, PR #75)
- [x] 다시 그리기: 병사 공격/피격 프레임 타이밍 점검 (PR #79)
- [x] 다시 그리기: 병사 투구·외형 네 가지 (PR #84), 투구 12종·무기 4종 두 번째 무늬 (2026-11-30)

규칙: /mnt/project-files/pixelart-style.md (색조를 돌린 경사, 셀아웃, 베개 명암 금지, 덩어리, 1배 실루엣, 예비 동작과 눌림). 매 회차 적용한다.
- [x] SpriteGen 전체에 셀아웃과 색조를 돌린 경사 적용 (2026-11-29 18시)
- [ ] fxpaint, townpaint, uipaint에도 같은 규칙 적용
- [x] 지도 위 군대: 병력만큼 병사, 진영 깃발, 장수마다 다른 꼬마 (PR #44, 커밋 3e91d6f)
- [x] 문화별 나무 4종 + 거리 소품 12종 (21문화) PR #140 (21크레딧), tools/townpaint/decor.py
- [x] 자원 아이콘 16종 (은·금·명망·위신·신앙·식량·피로·길양식·질서·권위·병력·발전·스트레스·사기·세금·영토) 상단바 숫자 옆에 PR #142 (2크레딧), tools/uipaint/resources.py, UiKit.Painted/SetIcon, CampaignHud.Tally
- [x] 전략 지도 군대 표식: 장수 한 명 + 문장 깃발 + 병력 명판 PR #144
- [x] 나라별 문장 깃발 (문장 32종, 문화별 깃발 모양, 펄럭임) 지도 군대·도시 PR #144 (2크레딧), Heraldry.cs
- [x] 전장 부대 깃발에 문장 (바람 방향으로 펄럭, 아군 파랑/적군 빨강 꼬리) PR #148
- [x] 가문 방패 문장 (궁정 가문 쪽 가주 초상 모서리) PR #153
- [x] 6등신(40px 프레임) 맞춤: 지도·전장 깃대가 머리 위로 PR #159
- [x] 가문 방패를 인물(궁정)·내 장수·사건 창 초상에 PR #162 (Heraldry.Badge)
- [x] 마을 성문 지붕 양끝에 나라 깃발 PR #173
- [x] 관청·군영 지붕 깃발 (#175, TownView.Ridge + --walk=N:@venue)
- [x] 장원 문장: 본채 지붕 가문 깃발 + 제목 앞 방패 (#183)
- [x] 지도 도시 깃발 깃대 크기 점검 (#184: 마을 8x10/16, 수도 12x14/22)
- [x] 문화별 밤 불빛 색 (#208, townstyle ambience.light)
- [ ] 지도 장식, 전투 효과 미감
- [x] 장수·태수 가문 문장 깃발, 깃대 쪽 나라 색 띠 (#184)
- [x] 도감 삽화 30장 (#210, tools/codexpaint)
- [x] (영재 11:13) 무기·몬스터·용병 64칸 시트 3장 → 픽셀화 (#214, tools/artsheets): 지도 괴수, 용병 그림, 무기 아이콘. 남은 무기 54개·몬스터 56개는 새 콘텐츠용
- [ ] (영재 11:00 요청: 더 다양한 아트) 들판 생물군계(늪·사막·사냥터), 수몰지 장소, 문화별 건물, 효과 — 묶음 시트로 크레딧 절약

## 인수인계 (2026-11-30 11:55 UTC, 할당량 마감으로 중단)
- 열린 PR 없음. 마지막 머지 #214 (무기·몬스터·용병 시트, tools/artsheets). 매시 사이클(trig_01Mujf5fRfzGVocmy8yW4wjR)은 꺼 둠.
- 반쯤 한 일: 장소 64칸 시트 1장 생성 완료 (Higgsfield job 70da7523-c226-4fe0-9664-9ec61282b307), 원본 /mnt/project-files/pixelart/places_sheet_70da7523.png.
  순서: 43개 sitekind 이름순(bandit_hideout ... wonder) 다음 여분 21개(wishing tree, guardian statues, mine, dragon skeleton, haunted well, broken bridge, sunken bell tower, toll gate, yurt camp, salt pans, siege tower wreck, standing stones, mushroom ring, frozen shrine, lava vent, bamboo hermitage, waterfall cave, pirate cove, rune gate, watermill, market crossroads).
  다음 할 일: tools/artsheets/sheets.json에 "places" 추가(64px, out client/assets/explore/places, 이름 "kind:<sitekind>"), src webp로 1024 축소 저장, FieldView.SiteSheet가 places 아틀라스도 읽게(조각마다 텍스처), PieceOf가 "kind:"+KindOf(site).Id.Name 먼저 확인.
- 남은 목록: 들판 생물군계, 문화별 건물, 지도 입자, 남은 무기 54·몬스터 56 그림을 쓸 새 콘텐츠.
