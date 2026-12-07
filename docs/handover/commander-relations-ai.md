# 인물의 선택으로 움직이는 세계

## 크루세이더 킹즈 3의 로컬 설치본에서 확인한 구조

- `common/scripted_relations`은 친구, 라이벌, 원한, 스승과 제자처럼 의미가 다른 관계를 정의한다. 관계의 종류와 호감이 함께 쓰인다.
- `common/character_memory_types`의 기억에는 사건에 관여한 인물과 지속 기간이 따로 있다. 같은 인물이 서로 다른 사건을 기억할 수 있다.
- `common/traits`의 성격은 사회성 같은 AI 판단 값에 영향을 준다. `common/character_interactions`에는 후보와 행동 주기, 제안자가 행동할 이유, 상대가 수락할 이유가 따로 정의된 상호작용이 있다.
- `common/on_action`은 생일, 혼인, 군대, 행사 같은 사건에서 후속 처리를 연결한다. 로컬에서 읽을 수 있는 규칙과 데이터의 구조를 참고했다.

## 천추의 행동 규칙

한 사람은 자신만의 목표, 관계, 기억과 약속을 가진다. 먼저 현재 하고 있는 일과 바뀐 상황을 읽는다. 다음으로 가능한 행동을 좁히고, 성향과 기대 이익, 비용, 위험, 신뢰를 비교한다. 상대가 있는 행동은 상대 역시 자기 기준으로 판단한다. 실행은 기존 게임 규칙과 명령 검증을 거치고, 결과는 기존 사건과 기억에 남긴다.

예를 들어 두 장수가 같은 전투에서 패했다. 한 장수는 부상병을 받아준 옛 동료가 있는 고을로 돌아가고, 다른 장수는 그곳 군주와의 원한 때문에 가문이 있는 쪽으로 물러난다. 한 사람이 구호를 청하면 상대는 두 사람의 관계뿐 아니라 자기 창고와 백성의 형편에 따라 수락 여부를 정한다. 이후 주민의 이동이나 거래 손실은 실제 월드 상태에서 발생한다. 플레이어는 현장의 증언, 편지, 장부를 통해 그 경위를 알아간다.

### 적용한 첫 범위

- 목표나 생활 일정이 없는 전투 경험자 중 방랑 중인 인물은 실제로 통행할 수 있는 이웃 고을만 평가한다. 본인에게 중요한 신뢰와 원한, 가문의 거점, 평판, 현지 위험과 여행 시간이 후보를 가른다. 지금 있는 곳 역시 친구나 원수가 있는지에 따라 머무를 가치가 달라진다.
- 구호·귀향·수련·일과 플레이어 조종이 여행 판단보다 앞선다. 여행은 기존 이동 시간과 도착 처리를 사용한다.
- 군대를 거느린 장수의 성격은 사기와 피로에 대한 위험 감수에 반영된다. 눈앞의 위협은 먼저 처리하고, 안전한 곳에서는 회복할 시간을 둔다. 고용된 부대의 보급은 충원과 추격보다 앞선다.

### 확장 순서

1. **인물 대 인물의 결정**. 이주에서 입조·지원 요청·사면·복수로 넓힌다. 제안과 수락의 동기를 각각 보여주고, 거절 뒤에는 상황이 달라지기 전까지 같은 요청을 반복하지 않는다.
2. **약속의 결과**. 이미 있는 혼인, 호위, 구호, 가문 협정의 성공과 파기를 실제 사건으로 기록한다. 다음 제안에서 약속의 당사자와 목격자가 서로 다른 반응을 보이게 한다.
3. **세대와 세계의 변화**. 개인이 남긴 신뢰와 원한 중 전승할 사건을 골라 가문의 기억으로 넘긴다. 인물이 죽거나 도시가 바뀌어도 후계자가 같은 상황을 자기 성격으로 새로 판단하게 한다.

선택 비용은 결정하는 순간에만 낸다. 평상시 후보는 현재 고을, 인접 지역, 당사자의 기존 관계로 좁힌다. 결혼이나 군사 협정처럼 장기 효과가 큰 선택에는 더 넓은 후보 검토를 배정한다. 전투 AI와 인물 AI는 이미 생긴 사건을 매개로 연결하며, 렌더 프레임은 판단 주기를 결정하지 않는다. 같은 입력은 같은 결과를 내야 한다.

### 주민이 먼저 도움을 청한다

같은 고을에 있는 주민은 생활비가 부족하면 믿는 사람에게 소액의 은전을 청한다. 스트레스가 높거나 가까운 사람을 잃었거나 피란을 겪은 뒤에는 이야기를 들어 달라고 청한다. 부탁할 상대를 고를 때 자신의 신뢰, 의형제·배우자 관계, 함께 일하거나 싸운 최근 경험을 고려한다. 상대는 자신의 호감·성향과 남겨 둘 은전 또는 마음의 여유를 따로 따져 수락하거나 거절한다.

수락하면 실제로 은전이 이동하거나 스트레스가 줄고 서로의 호감이 달라진다. 양쪽은 수락과 거절을 각각 기억한다. 도움을 받았던 사람은 나중에 은혜를 갚을 수 있다. 최근에 거절당한 사람은 다음 기회에 다른 지인을 찾는다. 받아들인 부탁은 연대기에도 남는다. 한 번 참여한 사람은 8일을 쉬며, 이 기간은 생활 기록에 남아 저장 후에도 이어진다.

판단은 기존 아침 모임의 고을별 인물 목록을 재사용한다. 고을마다 4일에 최대 한 번, 순환하는 주민 8명과 각자의 기존 인연 최대 12명을 살핀다. 따로 전 인구의 조합을 만들거나 새 난수를 뽑지 않는다.

### 재회, 공동 작업과 조정의 선택

도움을 받은 인물이 일정이 비었고 은인이 안전한 이웃 고을에 머물면 기존 여행 절차를 밟아 찾아갈 수 있다. 양쪽이 실제로 같은 고을에서 여유가 생긴 뒤에야 보답한다. 생활비를 남기고 돌려줄 수 있으면 받은 은전을 돌려준다. 그렇지 않으면 함께 시간을 보내 마음의 부담을 덜어 준다. 양쪽이 새 일을 기억한다. 플레이어가 길양식을 받아 보답이 끝난 경우에도 같은 도움을 다시 갚지 않는다.

장터는 이미 호흡을 맞춘 조를 우선한다. 새 조가 필요하면 서로 호의를 주고받은 주민을 먼저 고려한다. 실제 품삯과 고을의 비용은 기존 장터 근무 규칙을 따른다.

각기 다른 조정의 관직을 가진 두 인물이 은혜를 갚거나 그 관계로 다시 만나면, 평화 상태의 두 조정에 자신들이 쌓은 신뢰를 전할 수 있다. 처음 도움을 받은 고을에서 국경을 넘어 이웃 고을에서 다시 만나 은혜를 갚으면, 두 고을도 그 일을 각자의 조정에 전해 상호 신뢰를 조금 높인다. 통치자는 최근에 전해진 증언을 고려하고, 관원의 증언은 그가 아직 같은 조정을 섬길 때 반영한다. 제안하는 쪽과 받아들이는 쪽은 양국 관계, 주변 정세, 증언을 각각 평가하고, 정식 외교 제안과 답변이 이루어져야 동맹이 성립한다.

기존 고을 일정과 최대 16개의 개인 기억을 재사용한다. 지형·여행·장터·외교 규칙을 그대로 이용하며, 증언은 새로운 통치자가 즉위하면 그 통치자가 접한 증언을 기준으로 다시 판단한다.

## 장기 캠페인의 이동 비용

- 이동 처리는 매 틱 살아 있거나 죽은 인물 전체를 훑는 대신, 출발한 인물만 ID 순서로 갱신한다. 목적지만 바꾸면 이미 등록된 인물을 다시 넣지 않는다. 도착이나 취소로 명단이 바뀌어도 다음 인물부터 이어서 처리한다.
- 이동 명단은 저장된 목적지에서 다시 만든다. 새 인물 등록과 기존 저장 로드는 같은 경로에서 이동 상태를 연결한다. 이 명단은 저장 형식과 상태 해시에 포함하지 않는다.
- 같은 시드로 적용 전후의 연대기와 상태 해시를 비교한다. 이동 인원을 고정하고 사망한 인물 수를 늘리는 별도 측정으로 이 처리 단계의 장기 비용을 확인한다.

## 가까운 목적지와 국경 장터의 우호

- 평상시 일거리와 사람이 모이는 고을은 네 구간 안에서, 방랑과 유명한 무인을 찾는 일은 여섯 구간 안에서 고른다. 다른 대륙으로 가겠다는 명시적인 목표는 열여섯 구간 안의 해외 후보를 쓴다. 지도 시작 시 기존 도로 거리에서 지역 ID 순서로 후보를 만들고, 유명한 무인은 하루 한 번 실제 위치별로 모은다. 이동의 다음 구간은 기존 거리표와 인접 도로에서 찾는다.
- 국경 장터에서 보답을 나눈 두 NPC가 같은 조로 다시 일하면, 길이 열려 있고 양국이 평화 상태인 이웃 고을 한 곳을 통해 두 조정에 우호가 전해질 수 있다. 닫힌 도적길과 공략 중이거나 곤경에 처한 상대 고을은 건너뛴다. 품삯과 세력의 제안·수락 판단에는 기존 규칙을 쓴다.

## 조정의 결정이 전장과 다음 인사로 돌아오는 흐름

군주는 전쟁에서 무엇을 얻을지 정하고, 장수에게 어느 부대를 맡길지 고른다. 전장에서는 직접 지휘하거나 부관에게 임무를 맡긴다. 전투가 끝나면 누가 병사를 데리고 돌아왔는지와 누가 함께 싸웠는지가 다음 임명, 포상, 동맹에 쓰인다.

- 첫 적용은 빈 장수 자리다. 조정 AI는 무예와 통솔, 실제 전과, 최근 60일간 한 구간 안에서 함께 싸운 기록, 해당 부대에 남은 전우와 조정의 신뢰를 비교한다. 임명 메뉴에서 같은 근거를 확인할 수 있다.
- 다음 단계는 군의 목표를 한 가지로 지정하는 전쟁 회의다. 보급로 확보, 성채 구원, 후퇴 엄호처럼 달성 여부를 지금의 이동과 전투로 확인할 수 있는 목표부터 사용한다. 담당 장수는 자기 성향과 병력 형편에 따라 목표를 수행하거나 무리한 추격을 중단한다.
- 전후 처리는 승패와 별도로 맡은 목표를 점검한다. 구원한 고을과 살아 돌아온 전우를 근거로 승진·포상을 논하고, 같은 일이 반복되면 해당 가문과 지역의 다음 선택에 반영한다.

## Player delegation

The world map offers independently revocable permissions for military operations, government, appointments and
estates, diplomacy, automatic battle resolution, and the hero's monthly routine. A ruler can hand over the
court they currently govern. Route and halt orders take the player's campaign army back. The scope preferences
and last automated routine month are stored in the campaign save, while AI actions run through regular
simulation commands.

On the battlefield, Shift+K hands the army, its reinforcements and siege equipment to the lieutenant. A direct
order takes back the selected squad or engine. K toggles the selected squads independently. The commander's existing direct
control mode remains available. The lieutenant uses the same command stream as manual battlefield orders.

## Named advisors

The world-map delegation card opens the steward picker. Candidates show governance, loyalty and traits.
The appointed steward weighs public order against the tax relief threshold and adjusts the reserves kept for
relief and construction. The card shows the most recent explained order from that steward. If the person
becomes unavailable, domestic delegation suspends until the player appoints an eligible steward or restores
the court's default judgment.

Campaign battles offer a field lieutenant from the player's faction or company. The chosen person's command,
traits and loyalty set the morale thresholds for a covered withdrawal and a return to the line. The report
button explains a squad order issued through the lieutenant. Manual orders still reclaim that squad. The
campaign save stores the two appointments as character IDs and reads earlier saves with no named appointments.
