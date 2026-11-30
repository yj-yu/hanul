# Story chains (이야기 사슬): arcs whose scenes follow the answers given at the scene before. Hero arcs take the shapes
# people love in every land's tales (an oath of brothers, a lost heir, a rival genius, a lord's unjust order, a debt
# of one bowl of rice, a prophecy that comes true the wrong way, love across banners, a friend's betrayal); court arcs
# are each realm's great quarrel of the age, told as choices its ruler makes.
#
# An option is (name ko, name en, text ko, text en, {fame, silver, stress, lore}). `ai` is the answer taken when the
# keeper does not choose within `wait` days (the AI's choice too).
from common import B, C

# ================================================================ hero arcs

C("oath_brothers", "tale", "hero", "세 가닥 심지", "Three strands of wick",
  "길에서 만난 두 사람과 의형제를 맺을지, 그 맹세를 끝까지 지킬지.", "Whether to swear brotherhood with two met on the road, and whether to keep it to the end.")

B("ob1_meeting", "hero", 2, "주막의 두 사람", "Two at the inn",
  """{region}의 주막에서 {hero}는 두 사람과 한 상에 앉게 되었다. 하나는 소금 짐을 지고 다니는 말 많은 사내였고, 하나는 말없이 술만 마시는 거구의 대장장이였다. 셋은 같은 노래를 알았고, 같은 탐관을 미워했으며, 같은 꿈을 꾸었다. 주막의 등잔 기름이 다할 무렵, 소금 장수가 심지를 세 가닥으로 갈랐다. "이 불이 꺼지는 날까지 서로의 등잔이 되자는 말은 어떻소?\"""",
  """At an inn in {region}, {hero} came to share a table with two others: a talkative fellow who hawked salt, and a huge, silent smith who only drank. The three knew the same songs, hated the same corrupt officials and dreamed the same dream. As the inn lamp burned low, the salt peddler split its wick into three strands: "What do you say to being each other's lamp until this flame goes out?\"""",
  chain="oath_brothers", fame=20, minDay=15, lore=["lamp_oath"],
  options=[("심지 한 가닥을 받는다", "Take a strand of the wick",
            "{hero}는 심지 한 가닥을 받아 품에 넣었다. 그날부터 셋은 형제다.", "{hero} took one strand of the wick and tucked it away. From that day the three are brothers.", {"fame": 4, "stress": -5}),
           ("웃으며 술잔만 비운다", "Laugh and just drain the cup",
            "{hero}는 웃으며 잔을 비웠다. 맹세는 가볍게 하는 것이 아니다. 두 사람은 아쉬워하며 먼저 길을 떠났다.", "{hero} laughed and drained the cup. Oaths are not to be sworn lightly. The two set off first, a little disappointed.", {})],
  ai=1, wait=12)

B("ob2_trouble", "hero", 2, "형제가 갇히다", "A brother in chains",
  """소금 장수가 보낸 편지가 왔다. 대장장이 아우가 탐관의 아들을 때려 눕히고 {region}의 옥에 갇혔다. 사흘 뒤면 목을 벤다고 한다. 옥문을 열려면 은이 들고, 칼을 들면 이름에 금이 간다. 맹세는 서로의 등잔이 되자는 것이었다. 등잔은 어두운 옥에서 가장 필요하다.""",
  """A letter came from the salt peddler. Their smith brother had knocked down a corrupt official's son and been thrown in the gaol at {region}. In three days he would be beheaded. Opening the gaol would take silver; drawing a blade would scar {hero}'s name. The oath was to be each other's lamp, and a lamp is needed most in a dark gaol.""",
  chain="oath_brothers", after=["ob1_meeting"], chose=[("ob1_meeting", 0)], minDay=60,
  options=[("은을 풀어 옥문을 연다", "Spend silver to open the gaol",
            "{hero}는 가진 은을 털어 옥리에게 건넸다. 아우는 맨발로 걸어 나와 {hero} 앞에 무릎을 꿇었다.", "{hero} emptied a purse into the gaoler's hand. The brother walked out barefoot and knelt before {hero}.", {"silver": -60, "fame": 6}),
           ("밤에 옥을 깨뜨린다", "Break the gaol by night",
            "그 밤 옥의 담이 무너졌다. 셋은 함께 달아났고, 이튿날 고을마다 {hero}의 얼굴이 그려진 방이 붙었다.", "That night the gaol wall came down. The three fled together, and the next day {hero}'s face was posted in every county.", {"fame": 10, "stress": 10}),
           ("맹세를 저버린다", "Forsake the oath",
            "{hero}는 편지를 불에 넣었다. 사흘 뒤 {region}의 장터에서 북이 울렸다. 소금 장수는 다시 편지를 보내지 않았다.", "{hero} put the letter in the fire. Three days later drums sounded in the market of {region}. The salt peddler never wrote again.", {"stress": 20, "fame": -5})],
  ai=0, wait=10)

B("ob3_three_banners", "hero", 3, "세 사람의 깃발", "Three under one banner",
  """아우를 구한 뒤로 세 사람은 어디든 함께 갔다. 소금 장수는 말로 사람을 모으고, 대장장이는 맨 앞에 섰으며, {hero}는 둘이 서로를 놓치지 않게 길을 골랐다. 술집 노래꾼들은 세 사람을 '세 심지'이라 부르기 시작했다. 어느 밤 소금 장수가 말했다. "언젠가 우리 셋 중 하나가 먼저 가면, 남은 둘은 어떻게 하지?\"""",
  """After the rescue the three went everywhere together. The salt peddler gathered people with words, the smith stood at the front, and {hero} chose the roads so the two never lost each other. Tavern singers began calling them 'the three wicks'. One night the salt peddler asked: "Someday one of us will go first. What will the other two do?\"""",
  chain="oath_brothers", chose=[("ob2_trouble", 0)], minDay=120,
  options=[("원수를 갚는다", "Avenge him",
            "\"남은 둘이 원수를 갚는다.\" 셋은 다시 잔을 부딪쳤다. 그 맹세가 언젠가 둘을 죽일 수도 있다는 것을, 셋 다 알았다.", "\"The other two avenge him.\" They touched cups again, all three knowing the oath might one day kill the other two.", {"fame": 8}),
           ("살아서 그 몫까지 산다", "Live on for him",
            "\"남은 둘은 그 몫까지 오래 산다.\" 대장장이가 처음으로 크게 웃었다. 맹세의 뒷절이 바뀌었다.", "\"The other two live long enough for his share too.\" The smith laughed aloud for the first time. The oath's last line had changed.", {"stress": -10, "fame": 4})],
  ai=1, wait=12)

B("ob3_broken_oath", "hero", 3, "칼을 든 옛 형제", "An old brother with a blade",
  """{region}의 고갯길에서 {hero}는 낯익은 얼굴을 만났다. 맹세를 저버렸던 그날의 소금 장수였다. 이제 그는 도적 떼의 두목이었고, 그 옆에는 목에 칼자국이 있는 거구가 서 있었다. 살아 있었다. 누군가 그를 대신 구해 냈던 것이다. 소금 장수가 말했다. "서로의 등잔이 되자 했던가. 오늘은 불을 끄러 왔네.\"""",
  """On a pass at {region}, {hero} met a familiar face: the salt peddler, from the day the oath was forsaken. He was now the chief of a bandit band, and beside him stood a giant with a scar across his neck. Alive; someone else had saved him. The salt peddler said: "Each other's lamp, wasn't it? Today I've come to put out the flame.\"""",
  chain="oath_brothers", chose=[("ob2_trouble", 2)], minDay=150,
  options=[("무릎 꿇고 용서를 빈다", "Kneel and beg forgiveness",
            "{hero}는 고개 위 흙바닥에 무릎을 꿇었다. 대장장이가 칼을 내렸다. 소금 장수는 오래 말이 없다가 등을 돌렸다. \"다음에는 잔을 들고 오라.\"", "{hero} knelt in the dirt of the pass. The smith lowered his blade. The salt peddler was silent a long while, then turned away: \"Next time, come with a cup.\"", {"stress": -15, "fame": -3}),
           ("칼을 뽑는다", "Draw steel",
            "칼이 세 번 부딪쳤다. {hero}는 이겼고, 이긴 것이 하나도 기쁘지 않았다. 고개 아래로 내려가는 길이 몹시 길었다.", "Steel rang three times. {hero} won, and took no joy in it. The road down from the pass was very long.", {"fame": 8, "stress": 20})],
  ai=0, wait=8)

B("ob4_last_cup", "hero", 4, "남은 잔", "The cup that remains",
  """소금 장수가 전장에서 돌아오지 못했다는 소식이 왔다. 대장장이 아우는 사흘 동안 칼을 갈았고, 넷째 날 {hero}의 문을 두드렸다. "형님, 맹세대로 하겠소?" 그 뒤에는 그를 따르겠다는 사내 쉰 명이 횃불을 들고 서 있었다.""",
  """Word came that the salt peddler had not come back from the field. Their smith brother whetted his blade for three days, and on the fourth knocked at {hero}'s door: "Elder brother, will we keep the oath?" Behind him stood fifty men with torches, ready to follow.""",
  chain="oath_brothers", chose=[("ob3_three_banners", 0)], minDay=240, fame=60,
  options=[("함께 원수에게 간다", "Ride with him to the enemy",
            "횃불 쉰 개가 밤길을 밝혔다. 원수의 진은 무너졌고, 아우는 돌아오지 않았다. {hero}는 혼자 남아 맹세의 마지막 줄을 지켰다.", "Fifty torches lit the night road. The enemy camp fell, and the brother did not come back. {hero}, left alone, kept the last line of the oath.", {"fame": 25, "stress": 25}),
           ("아우를 붙잡는다", "Hold him back",
            "{hero}는 아우의 팔을 붙잡고 놓지 않았다. 아우는 울었고, 밤새 울었으며, 아침에 칼을 내려놓았다. 맹세는 깨졌고, 아우는 살았다.", "{hero} gripped the brother's arm and would not let go. He wept, wept all night, and in the morning laid down his blade. The oath was broken, and he lived.", {"fame": -5, "stress": 10})],
  ai=1, wait=10)

B("ob4_long_life", "hero", 4, "세 가닥 심지의 등잔", "The lamp of three strands",
  """해마다 그 밤이 돌아오면 셋은 그 주막에 다시 모였다. 올해 소금 장수는 흰머리가 났고, 대장장이 아우는 손자를 데려왔다. 노래꾼이 '세 심지'을 부르자 주막의 모두가 따라 불렀다. 맹세의 뒷절을 바꾼 것은 잘한 일이었다.""",
  """Every year when that night came round, the three met again at that inn. This year the salt peddler had gone grey and the smith brought a grandson. When the singer struck up 'the three wicks', the whole inn sang along. Changing the oath's last line had been well done.""",
  chain="oath_brothers", chose=[("ob3_three_banners", 1)], minDay=300, gain=10)

# ---------------------------------------------------------------- the lost heir

C("lost_heir", "tale", "hero", "잿더미의 핏줄", "Blood in the ashes",
  "늙은 유모가 가져온 편지 한 장. 당신의 핏줄이 정말 그 집안의 것인지.", "One letter brought by an old nurse: whether your blood is truly of that house.")

B("lh1_letter", "hero", 2, "유모의 편지", "The nurse's letter",
  """{region}에서 등이 굽은 노파가 {hero}의 소매를 붙잡았다. "그 손목의 점, 나는 그 점을 안다." 노파는 누렇게 바랜 편지 한 장을 내밀었다. 스무 해도 더 전, 하룻밤에 멸문된 집안이 있었다. 유모 하나가 갓난아이를 안고 부엌문으로 달아났다. 편지에는 그 아이의 손목에 점이 셋 있다고 적혀 있었다.""",
  """In {region} a stooped old woman caught at {hero}'s sleeve. "That mark on your wrist. I know that mark." She held out a yellowed letter. More than twenty years ago a house was wiped out in a single night, and a nurse fled through the kitchen door with an infant. The letter said the child had three marks on the wrist.""",
  chain="lost_heir", fame=30, minDay=30, lore=["bell_ringer_heir"],
  options=[("편지를 품에 넣는다", "Keep the letter",
            "{hero}는 편지를 품에 넣었다. 노파는 고개를 끄덕이고 사람들 사이로 사라졌다. 그날 밤 {hero}는 잠들지 못했다.", "{hero} tucked the letter away. The old woman nodded and was lost in the crowd. That night {hero} could not sleep.", {"stress": 5}),
           ("편지를 불에 넣는다", "Burn the letter",
            "\"나는 내가 걸어온 길의 사람이다.\" {hero}는 편지를 화롯불에 넣었다. 노파는 울지도 웃지도 않았다.", "\"I am who my road has made me.\" {hero} put the letter in the brazier. The old woman neither wept nor smiled.", {"stress": -5})],
  ai=1, wait=12)

B("lh2_archive", "hero", 3, "지워진 족보", "The scraped genealogy",
  """편지의 인장을 따라 {hero}는 오래된 서고에 닿았다. 족보 한 장의 이름 하나가 칼로 긁혀 있었다. 그 옆에 남은 날짜는 {hero}가 태어난 해였다. 서고지기는 말했다. "그 집안의 원수는 아직 살아 있소. 지금은 꽤 높은 자리에 있지.\"""",
  """Following the letter's seal, {hero} came to an old archive. On one page of a genealogy a name had been scraped away with a knife; the date left beside it was the year {hero} was born. The archivist said: "That house's enemy is still alive. Sits rather high these days.\"""",
  chain="lost_heir", chose=[("lh1_letter", 0)], minDay=90,
  options=[("핏줄을 세상에 밝힌다", "Proclaim the blood",
            "{hero}는 장터 한가운데서 편지를 읽었다. 사람들이 웅성거렸다. 그날부터 {hero}를 보는 눈이 달라졌다. 어떤 눈은 고개를 숙였고, 어떤 눈은 칼집을 더듬었다.", "{hero} read the letter aloud in the middle of the market. A murmur ran through the crowd. From that day people looked at {hero} differently: some bowed, some reached for their sword hilts.", {"fame": 20, "stress": 15}),
           ("원수 곁으로 몰래 들어간다", "Enter the enemy's service in secret",
            "{hero}는 이름을 숨기고 원수의 집 문을 두드렸다. 원수는 {hero}의 솜씨를 마음에 들어 했다. 복수는 가장 가까운 자리에서 하는 것이다.", "Hiding the name, {hero} knocked at the enemy's door. The enemy liked {hero}'s skill. Revenge is best taken from close at hand.", {"stress": 10, "silver": 40}),
           ("족보를 덮는다", "Close the book",
            "{hero}는 족보를 덮었다. 이름은 이미 긁혀 나갔다. 긁힌 자리에 새 이름을 쓰는 것은 {hero} 자신의 몫이다.", "{hero} closed the book. The name was already scraped away; writing a new one in its place is {hero}'s own task.", {"stress": -10})],
  ai=2, wait=12)

B("lh3_adoption", "hero", 4, "원수의 양자", "The enemy's adopted heir",
  """원수가 {hero}를 불렀다. "자식이 없는 나에게 너는 하늘이 보낸 아이다. 내 이름을 받겠느냐?" 그날 밤 늙은 대장장이가 찾아왔다. 유모의 두 번째 편지였다. '그분의 집을 불태운 손은, 그 뒤 스무 해 동안 고아 백 명을 먹였다.'""",
  """The enemy summoned {hero}: "I have no child, and you are a child the sky sent me. Will you take my name?" That night an old smith came with the nurse's second letter: 'The hand that burned that house has, in the twenty years since, fed a hundred orphans.'""",
  chain="lost_heir", chose=[("lh2_archive", 1)], minDay=160,
  options=[("복수한다", "Take revenge",
            "양자를 맞는 잔치의 밤, 원수는 {hero}의 칼을 보고도 놀라지 않았다. \"그 손목의 점을 처음부터 보았다.\" 그는 눈을 감았다.", "On the night of the adoption feast, the enemy saw {hero}'s blade and was not surprised: \"I saw the marks on your wrist from the start.\" He closed his eyes.", {"fame": 15, "stress": 25}),
           ("이름을 받는다", "Take his name",
            "{hero}는 원수의 이름을 받았다. 두 개의 이름을 가진 사람은 두 배로 무겁다. 그래도 고아 백 명은 계속 밥을 먹을 것이다.", "{hero} took the enemy's name. One who carries two names carries twice the weight. Still, the hundred orphans will go on eating.", {"silver": 120, "stress": 10, "fame": 10}),
           ("둘 다 버리고 떠난다", "Leave both behind",
            "{hero}는 두 편지를 모두 원수의 탁자 위에 두고 새벽에 떠났다. 복수도 용서도 아닌 길이 있다는 것을, 길이 가르쳐 주었다.", "{hero} left both letters on the enemy's table and went at dawn. The road had taught that there is a path that is neither revenge nor forgiveness.", {"stress": -15})],
  ai=2, wait=10)

B("lh3_house_calls", "hero", 4, "옛 가신들", "The old retainers",
  """핏줄을 밝힌 뒤 석 달, 낯선 사람들이 하나둘 {hero}를 찾아왔다. 백발의 무관, 손이 굳은 서기, 문지기였던 사내. 모두 멸문의 밤에 살아남은 옛 가신들이었다. 그들은 {hero} 앞에 오래된 깃발을 펼쳤다.""",
  """In the three months after the blood was proclaimed, strangers came to {hero} one by one: a white-haired officer, a clerk with stiff hands, a man who had been a gatekeeper. All of them were old retainers who had survived the night the house fell. They unfolded an old banner before {hero}.""",
  chain="lost_heir", chose=[("lh2_archive", 0)], minDay=150, gain=12,
  lore=["bell_ringer_heir"])

# ---------------------------------------------------------------- the rival genius

C("rival", "tale", "hero", "해와 달", "Sun and moon",
  "한 해에 태어난 맞수. 이기려 할지, 함께 갈지.", "A rival born in the same year: whether to beat them, or walk with them.")

B("rv1_contest", "hero", 2, "한 수 차이", "By a single move",
  """{region}의 큰 장터에서 무예와 바둑을 겨루는 판이 열렸다. {hero}는 결승까지 올랐고, 마지막 상대는 같은 해에 태어났다는 젊은이였다. 한 수 차이였다. 그 젊은이는 {hero}에게 손을 내밀며 웃었다. "다음에는 그대가 이기겠지. 그래야 재미있으니까.\"""",
  """A great contest of arms and baduk was held in the market at {region}. {hero} reached the final, against a youth said to have been born in the same year. It came down to one move. The youth held out a hand to {hero} and smiled: "Next time you'll win. That's what will make it fun.\"""",
  chain="rival", fame=40, minDay=40, lore=["rival_geniuses"],
  options=[("다음 판을 약속한다", "Promise a rematch",
            "\"해마다 이날, 이 자리에서.\" 두 사람은 손을 맞잡았다. 그날부터 {hero}의 새벽은 조금 더 일찍 시작되었다.", "\"Every year, this day, this place.\" They clasped hands. From that day {hero}'s mornings began a little earlier.", {"fame": 4, "stress": 5}),
           ("벗이 되자고 한다", "Offer friendship",
            "\"이기고 지는 것보다 그대와 이야기하는 것이 더 재미있겠소.\" 젊은이는 잠시 놀라더니 술을 샀다.", "\"Talking with you would be more fun than winning or losing.\" The youth looked startled for a moment, then bought the wine.", {"stress": -5})],
  ai=1, wait=12)

B("rv2_yearly", "hero", 3, "세 번째 겨룸", "The third bout",
  """세 해째 같은 날, 같은 자리였다. 지금까지 한 번씩 이겼다. 오늘 판 앞에서 맞수가 낮게 속삭였다. "그대의 왼쪽 어깨가 지난해부터 굳은 것을 안다. 오늘은 그쪽을 노리지 않겠다." 구경꾼들은 아무것도 듣지 못했다.""",
  """Third year, same day, same place. They had won once each. Before the bout the rival whispered low: "I know your left shoulder has been stiff since last year. I won't aim there today." The onlookers heard nothing.""",
  chain="rival", chose=[("rv1_contest", 0)], minDay=200,
  options=[("그 말을 믿고 정정당당히 겨룬다", "Trust the word and fight fair",
            "맞수는 정말 왼쪽을 노리지 않았다. {hero}는 졌고, 진 것이 이상하게 기뻤다. 구경꾼들은 둘이 왜 웃는지 몰랐다.", "The rival really did not aim left. {hero} lost, and was strangely glad of it. The onlookers could not tell why the two were laughing.", {"fame": 6, "stress": -5}),
           ("그 틈을 이용해 이긴다", "Use the opening and win",
            "{hero}는 맞수가 비워 둔 쪽으로 파고들어 이겼다. 맞수는 아무 말 없이 고개를 숙이고 떠났다. 다음 해, 그 자리에 그는 오지 않았다.", "{hero} drove into the side the rival had left open, and won. The rival bowed without a word and left. The next year he did not come.", {"fame": 12, "stress": 15})],
  ai=0, wait=10)

B("rv2_friends", "hero", 3, "편지의 해", "The year of letters",
  """맞수와 {hero}는 해마다 몇 번씩 편지를 주고받았다. 한 사람이 문제를 내면 다음 달 다른 사람이 틀린 곳을 짚었다. 이번 편지에는 문제가 아니라 부탁이 적혀 있었다. "내 주군이 그대의 땅으로 군을 낸다. 전장에서 만나면, 봐주지 마라.\"""",
  """The rival and {hero} exchanged letters several times a year. When one set a problem, the other pointed out its flaw the next month. This letter held not a problem but a request: "My lord is sending an army to your land. If we meet on the field, do not spare me.\"""",
  chain="rival", chose=[("rv1_contest", 1)], minDay=200, gain=6)

B("rv3_last_letter", "hero", 4, "남은 하나", "The one that remains",
  """맞수의 마지막 편지가 왔다. 병이 깊었다. 편지 끝에는 풀지 못한 문제 하나가 적혀 있었다. '남은 하나는 그대가 풀라.' 함께 온 보따리에는 그가 평생 쓴 붓과, {hero}를 이겼던 그날의 바둑돌 한 알이 들어 있었다.""",
  """The rival's last letter came. The illness had gone deep. At the end of the letter was one unsolved problem: 'The one that remains, you must solve.' In the bundle that came with it were the brush he had used all his life and a single baduk stone from the day he first beat {hero}.""",
  chain="rival", after=["rv1_contest"], minDay=420, fame=80,
  options=[("그 문제를 평생 붙든다", "Hold to the problem for life",
            "{hero}는 문제를 벽에 걸었다. 날마다 한 번 그 앞에 섰다. 풀지 못해도 좋았다. 맞수와 계속 이야기하는 것 같았다.", "{hero} hung the problem on the wall and stood before it once a day. Not solving it was fine; it was like still talking with the rival.", {"fame": 10, "lore": ["rival_geniuses"]}),
           ("붓을 꺾어 무덤에 보낸다", "Break the brush and send it to the grave",
            "{hero}는 붓을 꺾어 맞수의 무덤에 보냈다. 맞수가 없는 판은 더 이상 판이 아니다.", "{hero} broke the brush and sent it to the rival's grave. A board without the rival is no longer a board.", {"stress": -20})],
  ai=1, wait=14)

# ---------------------------------------------------------------- the loyal minister

C("loyal_minister", "tale", "hero", "충신의 길", "The loyal minister's road",
  "주군의 그릇된 명. 따를지, 간할지, 그리고 그 값.", "A lord's wrong order: whether to obey, or to remonstrate, and the price of each.")

B("lm1_order", "hero", 3, "그릇된 명", "A wrongful order",
  """{ruler}의 명이 내려왔다. 세금을 내지 못한 {region}의 마을 셋을 불태워 본보기로 삼으라는 것이다. 명을 전한 사자는 {hero}의 눈을 피했다. 조정의 다른 신하들은 이미 고개를 숙였다.""",
  """{ruler}'s order came down: burn three villages of {region} that could not pay their taxes, as an example. The messenger would not meet {hero}'s eyes. The other courtiers had already bowed their heads.""",
  chain="loyal_minister", posts=["courtier", "general", "governor"], minDay=30,
  options=[("명을 따른다", "Obey",
            "그 밤 세 마을이 탔다. {ruler}는 {hero}를 칭찬했다. 연기가 사흘 동안 하늘에 걸려 있었다.", "That night three villages burned. {ruler} praised {hero}. The smoke hung in the sky for three days.", {"silver": 40, "stress": 25}),
           ("엎드려 간한다", "Prostrate and remonstrate",
            "{hero}는 대전 앞 돌바닥에 사흘을 엎드렸다. \"백성을 태우는 불은 언젠가 궁궐로 옵니다.\" {ruler}의 얼굴이 굳었다.", "{hero} lay prostrate on the stone before the throne hall for three days: \"Fire that burns the people comes to the palace one day.\" {ruler}'s face hardened.", {"fame": 10, "stress": 10}),
           ("몰래 마을에 알린다", "Warn the villages in secret",
            "{hero}의 편지를 받은 세 마을은 그 밤 산으로 피했다. 불탄 것은 빈 집뿐이었다. 다만 누가 알렸는지 묻는 자가 생겼다.", "Warned by {hero}'s letter, the three villages fled to the hills that night; only empty houses burned. But someone began asking who had warned them.", {"fame": 5, "stress": 5})],
  ai=1, wait=8)

B("lm2_exile", "hero", 3, "귀양길", "The road of exile",
  """{ruler}는 간한 신하를 곁에 두지 않았다. {hero}에게는 먼 변방으로 가라는 명이 내렸다. 떠나는 날, 불타지 않은 세 마을의 사람들이 길가에 나와 밥을 싸 주었다. 귀양길이 꼭 내리막만은 아니었다.""",
  """{ruler} would not keep a remonstrating minister close. {hero} was ordered to a distant frontier. On the day of departure, people of the three villages that did not burn came out to the roadside with food. The road of exile was not all downhill.""",
  chain="loyal_minister", chose=[("lm1_order", 1)], minDay=50,
  options=[("변방에서 기다린다", "Wait at the frontier",
            "{hero}는 변방의 둑을 고치고, 아이들에게 글을 가르쳤다. 언젠가 부름이 올 것이다. 오지 않아도 둑은 남는다.", "{hero} mended the frontier dykes and taught the children their letters. A summons would come one day; if not, the dykes would remain.", {"stress": -10, "fame": 5}),
           ("다른 주군을 찾는다", "Seek another lord",
            "{hero}는 귀양지를 떠나 다른 깃발 아래로 갔다. 옛 주군은 그것을 배신이라 불렀고, 새 주군은 그것을 안목이라 불렀다.", "{hero} left the place of exile for another banner. The old lord called it betrayal; the new lord called it judgement.", {"fame": 8, "stress": 5})],
  ai=0, wait=12)

B("lm3_recall", "hero", 4, "다시 부르는 사자", "The messenger returns",
  """변방에 사자가 왔다. {ruler}의 땅에 불이 났다. 세금을 견디지 못한 고을들이 일어섰고, 그 불길은 정말로 궁궐 쪽으로 오고 있었다. 사자가 내민 것은 {ruler}가 손수 쓴 편지였다. '그대의 말이 옳았다.'""",
  """A messenger came to the frontier. Fire had broken out in {ruler}'s land: counties that could not bear the taxes had risen, and the flames really were coming toward the palace. The messenger held out a letter in {ruler}'s own hand: 'Your words were right.'""",
  chain="loyal_minister", chose=[("lm2_exile", 0)], minDay=150, gain=20)

B("lm2_ash", "hero", 3, "꿈에 오는 연기", "Smoke in dreams",
  """마을 셋이 탄 뒤로 {hero}는 같은 꿈을 꾼다. 연기 속에서 아이 하나가 {hero}의 이름을 묻는다. 깨어나면 손에서 탄내가 난다. {ruler}가 내린 은은 아직 상자 속에 그대로 있다.""",
  """Since the three villages burned, {hero} has dreamed the same dream: in the smoke a child asks {hero}'s name. On waking, {hero}'s hands smell of burning. The silver {ruler} gave still lies untouched in its chest.""",
  chain="loyal_minister", chose=[("lm1_order", 0)], minDay=70,
  options=[("그 은으로 마을을 다시 짓는다", "Rebuild the villages with that silver",
            "{hero}는 상자를 열어 은을 모두 세 마을에 보냈다. 꿈은 줄었지만, 사라지지는 않았다.", "{hero} opened the chest and sent all the silver to the three villages. The dreams grew fewer, but did not stop.", {"silver": -60, "stress": -20, "fame": 5}),
           ("잊으려 술을 마신다", "Drink to forget",
            "술은 꿈을 가렸지만 연기는 가리지 못했다.", "The wine hid the dream, but not the smoke.", {"stress": 5})],
  ai=1, wait=10)

# ---------------------------------------------------------------- rise from nothing

C("one_bowl", "tale", "hero", "국밥 한 그릇", "One bowl of soup",
  "빈손이던 날 받은 국밥 한 그릇. 이름을 얻은 뒤 그 빚을 어떻게 갚을지.", "A bowl of soup given on a day of empty hands, and how to repay it once a name is won.")

B("bw1_soup_inn", "hero", 1, "나루터 국밥집", "The soup house at the ferry",
  """주머니가 빈 지 사흘째, {hero}는 {region} 나루터의 국밥집 앞을 서성이고 있었다. 늙은 주모가 말없이 국밥 한 그릇을 내밀었다. 다음 날도, 그다음 날도. 엿새째 되던 날 {hero}가 "언젠가 반드시 갚겠습니다"라고 하자, 주모가 국자를 내려놓았다.""",
  """On the third day of an empty purse, {hero} was loitering outside a soup house at the ferry in {region}. The old woman who kept it held out a bowl of soup without a word. The next day, too, and the day after. On the sixth day, when {hero} said "I will repay you, I swear it," she put down her ladle.""",
  chain="one_bowl", posts=["drifter"], minDay=3, maxDay=200, lore=["ferry_debt"],
  options=[("고개 숙여 받는다", "Bow and accept",
            "\"갚으려거든 다음에 배곯는 아이한테 한 그릇 사 줘.\" 주모가 국자를 다시 들었다. {hero}는 그 말을 오래 기억했다.", "\"If you want to repay me, buy a bowl for the next hungry child,\" she said, and took up her ladle again. {hero} remembered it a long time.", {"stress": -10}),
           ("부끄러워 사양한다", "Refuse out of shame",
            "{hero}는 국밥 그릇을 돌려주었다. 그날 저녁 {hero}는 장터의 짐꾼 일을 얻었다. 굶지는 않았지만, 주모의 얼굴이 자꾸 떠올랐다.", "{hero} handed the bowl back. That evening {hero} found work as a market porter: no hunger, but the old woman's face kept coming back.", {"silver": 10})],
  ai=0, wait=6)

B("bw2_return", "hero", 4, "백 냥의 귀향", "Homecoming with a hundred pieces",
  """{hero}의 이름이 길 끝까지 알려진 해, 그 나루터로 돌아갔다. 주모는 더 늙었고, 여전히 국솥을 젓고 있었다. 그녀는 {hero}를 알아보지 못했다. 아니, 알아보고도 모르는 척했다.""",
  """In the year {hero}'s name became known to the end of the road, {hero} went back to that ferry. The old woman was older and still stirring her soup pot. She did not recognise {hero}, or else recognised {hero} and pretended not to.""",
  chain="one_bowl", chose=[("bw1_soup_inn", 0)], fame=90, minDay=90,
  options=[("은 백 냥을 내려놓는다", "Lay down a hundred pieces",
            "주모는 은을 보고 혀를 찼다. \"내가 그때 뭐라 했더냐.\" 그래도 그날 밤 나루터에서는 국밥이 공짜였다.", "The old woman clicked her tongue at the silver: \"What did I tell you back then?\" Still, that night the soup at the ferry was free.", {"silver": -100, "fame": 15, "stress": -10}),
           ("옆에서 함께 국솥을 젓는다", "Stir the pot beside her",
            "{hero}는 소매를 걷고 주모 옆에 섰다. 둘은 해가 질 때까지 말없이 배고픈 사람들에게 국을 퍼 주었다. 갚는다는 것이 꼭 은이어야 하는 것은 아니었다.", "{hero} rolled up a sleeve and sat beside her. The two ladled soup for the hungry in silence until sunset. Repaying need not always be silver.", {"stress": -20, "fame": 5})],
  ai=1, wait=12)

# ---------------------------------------------------------------- the prophecy

C("prophecy", "tale", "hero", "무당의 한마디", "The shaman's one word",
  "길가 무당이 던진 예언 한 줄. 믿을지, 비웃을지. 예언은 늘 맞지만, 생각한 쪽으로 맞지는 않는다.", "One line of prophecy from a roadside shaman. Believe or scorn it: prophecies always come true, never the way you think.")

B("pr1_seer", "hero", 2, "길가의 무당", "The roadside shaman",
  """{region}의 갈림길에서 눈먼 무당이 {hero}를 불러 세웠다. 무당은 {hero}의 손을 잡고 오래 웃었다. "너는 칼에 죽지 않는다. 너는 네가 가장 아끼는 것에 죽는다." 무당은 돈을 받지 않았다.""",
  """At a crossroads in {region}, a blind shaman called {hero} to a halt, took {hero}'s hand and laughed a long time. "You will not die by the blade. You will die by what you cherish most." The shaman would take no money.""",
  chain="prophecy", fame=25, minDay=50, lore=["prophecy_twisted"],
  options=[("예언을 믿는다", "Believe it",
            "{hero}는 그날부터 싸움 앞에서 망설이지 않았다. 칼에 죽지 않는다니까. 그리고 가장 아끼는 것이 무엇인지 날마다 생각했다.", "From that day {hero} never hesitated before a fight; the blade would not kill. And every day {hero} wondered what was cherished most.", {"fame": 6, "stress": 10}),
           ("웃어넘긴다", "Laugh it off",
            "\"그럼 아무것도 아끼지 않으면 되겠군.\" {hero}는 웃었다. 무당도 따라 웃었다. 그 웃음이 조금 오래갔다.", "\"Then I'll just cherish nothing.\" {hero} laughed, and the shaman laughed too. The laughter went on a little too long.", {})],
  ai=1, wait=10)

B("pr2_cherished", "hero", 3, "가장 아끼는 것", "What is cherished most",
  """싸움마다 앞에 섰지만 칼은 {hero}를 비켜 갔다. 사람들은 {hero}를 하늘이 지키는 사람이라 불렀다. 그런데 요즘 {hero}의 말이 자꾸 다리를 전다. 함께 길을 걸어온 그 말이. 무당의 말이 귓가에서 떠나지 않는다.""",
  """{hero} led every fight, yet blades passed {hero} by; people called {hero} sky-guarded. But lately {hero}'s horse, the one that has walked the whole road alongside, keeps going lame. The shaman's words will not leave {hero}'s ear.""",
  chain="prophecy", chose=[("pr1_seer", 0)], minDay=200,
  options=[("말을 놓아준다", "Set the horse free",
            "{hero}는 말을 초원에 놓아주었다. 말은 몇 번 뒤를 돌아보더니 달려갔다. 예언을 피한 것인지, 예언을 따른 것인지 {hero}는 알 수 없었다.", "{hero} released the horse onto the grassland. It looked back a few times, then ran. Whether that escaped the prophecy or fulfilled it, {hero} could not tell.", {"stress": -5}),
           ("끝까지 함께 간다", "Keep it to the end",
            "\"아끼는 것에 죽는다면, 그것도 좋은 죽음이다.\" {hero}는 말의 갈기를 쓰다듬었다. 그날부터 {hero}는 무당의 말을 무서워하지 않았다.", "\"If I die by what I cherish, that is a good death.\" {hero} stroked the horse's mane, and from that day no longer feared the shaman's words.", {"stress": -15, "fame": 8})],
  ai=1, wait=12)

# ---------------------------------------------------------------- love across banners

C("across_banners", "tale", "hero", "강 건너 등불", "A lamp across the river",
  "적의 깃발 아래 있는 한 사람. 그 마음을 따라갈지, 깃발을 따라갈지.", "Someone under an enemy banner: whether to follow the heart, or the banner.")

B("ab1_ice", "hero", 2, "얼음 위의 등불", "A lamp on the ice",
  """{region}의 강이 얼어붙은 밤, {hero}는 강 한가운데에서 등불 하나를 보았다. 등불을 든 이는 강 건너 적진의 사람이었다. 둘은 칼을 뽑지 않았다. 대신 밤새 얼음 위에 앉아 고향의 노래를 바꿔 불렀다. 새벽에 그 사람이 말했다. "다음 겨울에도 얼음이 두꺼우면.\"""",
  """On the night the river at {region} froze, {hero} saw a single lamp in the middle of the ice. Its bearer was from the enemy camp across the river. Neither drew a blade. Instead they sat on the ice all night trading songs of home. At dawn the stranger said: "If the ice is thick next winter, too.\"""",
  chain="across_banners", fame=30, minDay=80, lore=["lovers_banners"],
  options=[("다음 겨울을 약속한다", "Promise next winter",
            "{hero}는 등불 하나를 얼음 위에 두고 돌아섰다. 다음 겨울까지 열한 달이 남았다.", "{hero} set a lamp on the ice and turned back. Eleven months until next winter.", {"stress": -10}),
           ("깃발을 생각해 돌아선다", "Turn back for the banner's sake",
            "{hero}는 대답하지 않고 돌아섰다. 등 뒤에서 등불이 한참 동안 꺼지지 않았다.", "{hero} turned away without answering. Behind, the lamp did not go out for a long while.", {"stress": 10})],
  ai=1, wait=10)

B("ab2_thin_ice", "hero", 3, "얇은 얼음", "Thin ice",
  """약속한 겨울이 왔지만 날이 따뜻했다. 얼음은 얇았고, 강 가운데에는 금이 가 있었다. 건너편에서 등불이 흔들렸다. 그 사람은 와 있었다. 양쪽 진영의 망루에서는 누가 강으로 나오는지 지켜보고 있었다.""",
  """The promised winter came, but it was warm. The ice was thin and cracked in the middle. Across the river a lamp swayed; the other had come. From the watchtowers of both camps, people were watching to see who would step out onto the river.""",
  chain="across_banners", chose=[("ab1_ice", 0)], minDay=300,
  options=[("얼음 위로 걷는다", "Walk out onto the ice",
            "얼음이 발밑에서 울었다. 둘은 강 한가운데서 손을 잡았고, 그 밤 둘 다 어느 진영으로도 돌아가지 않았다. 사람들은 둘이 빠졌다고도 하고, 함께 떠났다고도 한다.", "The ice groaned underfoot. The two clasped hands in the middle of the river, and that night neither returned to either camp. Some say they drowned; some say they left together.", {"fame": 10, "stress": -20}),
           ("등불만 놓아 보낸다", "Send only a lamp",
            "{hero}는 등불을 얼음 위로 밀어 보냈다. 등불은 미끄러져 가다가 금 앞에서 멈췄다. 건너편 등불도 똑같이 멈췄다. 두 등불은 아침까지 탔다.", "{hero} slid a lamp out over the ice. It stopped before the crack. The lamp from the other side stopped the same way. Both burned until morning.", {"stress": 10})],
  ai=1, wait=8)

# ---------------------------------------------------------------- the betrayal

C("betrayal", "tale", "hero", "등 뒤의 손", "The hand at your back",
  "가장 믿는 사람의 등 뒤에 숨은 편지. 따질지, 덮을지, 먼저 칠지.", "A letter hidden behind the one you trust most: confront, cover it up, or strike first.")

B("bt1_letter", "hero", 3, "소매 속의 편지", "A letter in the sleeve",
  """{hero}가 가장 믿는 동무의 소매에서 편지 한 장이 떨어졌다. 낯선 인장, 낯익은 글씨. {hero}의 행군 길과 군량의 수가 적혀 있었다. 동무는 아직 편지가 떨어진 것을 모른다.""",
  """A letter fell from the sleeve of the companion {hero} trusts most: an unfamiliar seal, a familiar hand. On it were {hero}'s marching route and the count of supplies. The companion does not yet know it fell.""",
  chain="betrayal", fame=50, minDay=100, lore=["traitor_general"],
  options=[("불러서 따진다", "Call them out",
            "{hero}는 편지를 탁자 위에 펼쳤다. 동무의 얼굴이 하얗게 질렸다가, 천천히 말을 시작했다. 고향에 볼모로 잡힌 가족이 있다고.", "{hero} spread the letter on the table. The companion's face went white, then slowly began to speak: there is family held hostage back home.", {"stress": 10}),
           ("모르는 척 거짓 길을 흘린다", "Pretend not to know, and feed a false route",
            "{hero}는 편지를 다시 소매에 넣어 두었다. 사흘 뒤 적은 아무도 없는 고개에 매복했다. 동무는 그날 밤 {hero}를 오래 바라보았다.", "{hero} slipped the letter back into the sleeve. Three days later the enemy lay in ambush on an empty pass. That night the companion looked at {hero} for a long time.", {"fame": 10, "stress": 5}),
           ("먼저 벤다", "Strike first",
            "칼은 빨랐고, 동무는 아무 말도 하지 못했다. 편지 뒷면에 적힌 마지막 줄을 {hero}가 읽은 것은 그 뒤였다. '이것이 마지막입니다. 가족을 찾으면 모든 것을 말하겠습니다.'", "The blade was quick and the companion said nothing. Only afterwards did {hero} read the last line on the back of the letter: 'This is the last. Once my family is safe I will tell you everything.'", {"fame": 5, "stress": 30})],
  ai=0, wait=6)

B("bt2_hostages", "hero", 3, "볼모를 구하러", "To free the hostages",
  """동무의 가족은 {region} 너머 산채에 붙잡혀 있다. 동무는 혼자 가겠다고 했다. {hero}는 이미 말에 안장을 얹고 있었다.""",
  """The companion's family is held in a mountain fort beyond {region}. The companion meant to go alone. {hero} was already saddling a horse.""",
  chain="betrayal", chose=[("bt1_letter", 0)], minDay=120, gain=12)

# ================================================================ court arcs: each realm's great quarrel

C("regency", "realm", "court", "섭정과 소제", "The regent and the boy emperor",
  "아홉 살 황제가 처음으로 자기 뜻을 말한다. 섭정 편에 설지, 황제 편에 설지.", "The nine-year-old emperor speaks his own will for the first time: stand with the regent, or the boy.")

B("rg1_first_command", "court", 2, "소제의 첫 명령", "The boy emperor's first command",
  """조회 자리에서 기 윤이 처음으로 섭정의 말을 끊었다. "올해 북관의 세금을 거두지 마라. 짐이 그렇게 정했다." 대전이 얼어붙었다. 단 모는 아무 말 없이 {ruler}를 바라보았다. 모든 신하가 {ruler}가 먼저 무릎을 꿇는 쪽을 따를 것이다.""",
  """At morning court Gi Yun cut the regent off for the first time: "Collect no tax from Bukgwan this year. We have decided so." The hall froze. Dan Mo said nothing and looked at {ruler}. Every minister would follow whichever way {ruler} knelt first.""",
  chain="regency", cultures=["cheonwon"], minDay=40, lore=["gi_yun", "dan_mo"],
  options=[("황제의 명을 받든다", "Uphold the emperor's command",
            "{ruler}가 먼저 무릎을 꿇었다. 신하들이 하나둘 따랐다. 단 모는 웃었다. 그 웃음의 뜻을 아는 사람은 없었다.", "{ruler} knelt first, and the ministers followed one by one. Dan Mo smiled; nobody knew what the smile meant.", {"fame": 10, "silver": -80}),
           ("섭정의 뜻을 따른다", "Follow the regent",
            "{ruler}는 섭정 쪽으로 고개를 숙였다. 아이는 입술을 깨물고 옥좌에서 내려가지 않았다. 그날 밤 황제의 방에는 늦게까지 불이 켜져 있었다.", "{ruler} bowed toward the regent. The child bit his lip and did not step down from the throne. That night the emperor's lamp burned late.", {"silver": 60, "stress": 10})],
  ai=1, wait=10)

B("rg2_secret_edict", "court", 3, "옷소매 속의 밀지", "The edict in the sleeve",
  """황제의 시종이 {ruler}에게 비단 띠 하나를 건넸다. 띠의 안쪽에 아이의 글씨가 있었다. '짐을 구하라.' 같은 띠를 설 백도 받았다는 소문이 돈다.""",
  """The emperor's attendant handed {ruler} a silk sash. Inside, in a child's hand: 'Rescue Us.' Word is that Seol Baek received the same sash.""",
  chain="regency", cultures=["cheonwon"], chose=[("rg1_first_command", 0)], minDay=120, lore=["seol_baek"],
  options=[("충의군과 손잡는다", "Join hands with the Loyal Army",
            "{ruler}는 설 백에게 사자를 보냈다. 두 깃발이 나란히 서면 단 모도 함부로 움직이지 못한다.", "{ruler} sent an envoy to Seol Baek. With two banners side by side, even Dan Mo cannot move freely.", {"fame": 15, "silver": -60}),
           ("밀지를 섭정에게 바친다", "Hand the edict to the regent",
            "단 모는 띠를 받아 들고 한참 말이 없었다. \"아이가 벌써 이런 것을 쓰는군.\" 황제의 시종은 그날 궁을 떠났다.", "Dan Mo took the sash and was silent a long while: \"The child writes such things already.\" The emperor's attendant left the palace that day.", {"silver": 100, "stress": 20}),
           ("띠를 간직하고 때를 기다린다", "Keep the sash and wait",
            "{ruler}는 띠를 상자 깊이 넣었다. 아이는 자랄 것이다. 섭정은 늙을 것이다.", "{ruler} put the sash deep in a chest. The child will grow. The regent will grow old.", {})],
  ai=2, wait=12)

C("castellan", "realm", "court", "다음 대성주", "The next great castellan",
  "마루한 뒤의 한뫼. 바람재의 활이냐, 산성의 옛 길이냐.", "Hanmoe after Maruhan: the Bow of Baramjae, or the fortresses' old way.")

B("cs1_council", "court", 2, "하늘못 회의", "The council at the Sky Pond",
  """성주들이 하늘못 가에 모였다. 마루한은 기침이 잦아졌다. 아라결이 일어섰다. "지키기만 하다가는 산 안에서 늙어 죽는다. 올봄 초원을 먼저 칩시다." 늙은 성주들이 고개를 저었다. 표는 {ruler}의 손에 달렸다.""",
  """The castellans gathered by the Sky Pond. Maruhan coughs more often now. Aragyeol rose: "If we only defend, we'll die of old age inside the mountains. This spring, let us strike the steppe first." The old castellans shook their heads. The vote rests in {ruler}'s hand.""",
  chain="castellan", cultures=["hanmoe"], minDay=40, lore=["maruhan", "aragyeol"],
  options=[("아라결의 공세에 표를 던진다", "Vote for Aragyeol's offensive",
            "젊은 성주들의 함성이 하늘못에 울렸다. 마루한은 오래 눈을 감고 있다가, 지팡이로 땅을 한 번 쳤다. 찬성이라는 뜻이었다.", "The young castellans' cheer rang across the Sky Pond. Maruhan kept his eyes closed a long while, then struck the ground once with his staff: assent.", {"fame": 12, "stress": 10}),
           ("산성의 옛 길을 지킨다", "Keep the fortresses' old way",
            "아라결은 활을 어깨에 메고 회의장을 나갔다. 마루한이 {ruler}의 손을 잡았다. \"고맙다. 그리고 미안하다.\"", "Aragyeol slung her bow and walked out. Maruhan took {ruler}'s hand: \"Thank you. And I'm sorry.\"", {"silver": 40, "stress": -5})],
  ai=1, wait=10)

B("cs2_maruhan_dies", "court", 3, "마루한이 내려오다", "Maruhan steps down",
  """마루한이 대성주의 자리에서 내려와 흰뫼로 올라갔다. 그는 떠나기 전 {ruler}에게만 말했다. "아라결은 바람이다. 바람은 막으면 꺾이고, 놓으면 산을 넘는다. 어느 쪽이 좋은지는 나도 모른다.\"""",
  """Maruhan stepped down as great castellan and climbed Huinmoe. Before leaving he told only {ruler}: "Aragyeol is the wind. Hold the wind back and it breaks; let it go and it crosses the mountains. Which is better, even I don't know.\"""",
  chain="castellan", cultures=["hanmoe"], after=["cs1_council"], minDay=200, lore=["league_hanmoe"],
  options=[("아라결을 대성주로 세운다", "Raise Aragyeol as great castellan",
            "바람재의 활이 하늘못 가에서 대성주의 띠를 받았다. 산성들의 문이 처음으로 바깥을 향해 열렸다.", "The Bow of Baramjae took the great castellan's sash by the Sky Pond. For the first time the fortresses' gates opened outward.", {"fame": 15}),
           ("늙은 성주 가운데서 고른다", "Choose among the old castellans",
            "한뫼는 서른세 번째 대성주를 맞았다. 백발이었고, 신중했다. 아라결은 바람재로 돌아가 문을 닫았다.", "Hanmoe welcomed its thirty-third great castellan, white-haired and careful. Aragyeol went back to Baramjae and shut her gate.", {"stress": 10, "silver": 30})],
  ai=0, wait=12)

C("isle_sword", "realm", "court", "검의 주인과 무녀", "The sword master and the maiden",
  "렌지의 본토 원정이냐, 무녀의 평화냐.", "Renji's crossing to the mainland, or the maiden's peace.")

B("is1_renji_asks", "court", 2, "렌지의 청", "Renji's request",
  """쿠로카와 렌지가 배 서른 척을 이끌고 {ruler} 앞에 왔다. "본토의 칼들이 나를 기다립니다. 허락만 해 주십시오." 그날 밤 하늘무녀 아마네의 사자가 왔다. 무녀의 말은 한 줄이었다. '바다를 건너는 아들은 돌아오지 않는다.'""",
  """Kurokawa Renji came before {ruler} with thirty ships: "The mainland's blades await me. Only give me leave." That night a messenger came from the shrine maiden Amane with a single line: 'Sons who cross the sea do not come back.'""",
  chain="isle_sword", cultures=["amanagi"], minDay=40, lore=["kurokawa_renji", "isle_lords"],
  options=[("렌지에게 바다를 열어 준다", "Open the sea to Renji",
            "새벽 안개 속으로 검은 돛 서른 개가 나아갔다. 해안의 무녀 사당에서는 종이 울리지 않았다.", "Thirty dark sails slipped into the dawn mist. At the shrine on the shore no bell rang.", {"fame": 15, "stress": 10}),
           ("무녀의 뜻을 따른다", "Heed the maiden",
            "렌지는 고개를 숙였다. \"주군의 뜻이라면.\" 그는 칼을 칼집에 넣었지만, 손을 칼자루에서 떼지 않았다.", "Renji bowed: \"If it is my lord's will.\" He sheathed his blade, but did not take his hand from the hilt.", {"stress": -5, "silver": 30})],
  ai=1, wait=10)

B("is2_duel_shore", "court", 3, "해변의 결투", "The duel on the shore",
  """렌지가 본토 해안에서 그 땅의 이름난 장수와 결투를 했다. 렌지가 이겼고, 칼을 돌려주었다. 그 장수가 렌지의 가신이 되겠다며 따라왔다. 본토의 소문은 이렇게 돈다. '열도의 검은 베는 칼이 아니라 묶는 칼이다.'""",
  """On the mainland shore Renji fought a duel with that land's famous general, won, and handed the blade back. The general followed him, asking to become his retainer. The mainland rumour runs: 'The isles' sword is not a blade that cuts but one that binds.'""",
  chain="isle_sword", cultures=["amanagi"], chose=[("is1_renji_asks", 0)], minDay=120, lore=["returned_blade"])

C("holy_flame", "realm", "court", "첫 불의 성전", "The holy war for the First Flame",
  "누르달의 성전이냐, 샤의 금으로 산 평화냐.", "Nurdal's holy war, or the shah's peace bought with gold.")

B("hf1_nurdal", "court", 2, "앉아서 자는 장수", "The captain who sleeps sitting up",
  """누르달 에쉬 사피르가 맹서병 천 명을 이끌고 궁 앞에 섰다. "서쪽의 불이 우리를 부릅니다. 칼을 허락하소서." 그 뒤에서 상인 가문들의 사자들이 어음 꾸러미를 들고 줄을 섰다. 전쟁은 장사를 망친다.""",
  """Nurdal esh Safir stood before the palace with a thousand oathsworn riders: "The fire in the west calls us. Grant us the sword." Behind them the merchant houses' envoys queued with bundles of bills. War ruins trade.""",
  chain="holy_flame", cultures=["karamsar"], minDay=40, lore=["nurdal", "mirzad"],
  options=[("성전을 허락한다", "Grant the holy war",
            "맹서병의 함성이 미르자반의 성벽을 흔들었다. 상인들은 장부를 덮고, 낙타를 동쪽으로 돌렸다.", "The oathsworn's cry shook the walls of Mirzavan. The merchants closed their ledgers and turned their camels east.", {"fame": 15, "silver": -100}),
           ("금으로 평화를 산다", "Buy peace with gold",
            "엘드마르크로 금 상자가 떠났다. 누르달은 앉은 채로 그 행렬을 끝까지 지켜보았다. 그는 아무 말도 하지 않았다.", "Chests of gold left for Eldmark. Nurdal watched the procession to its end, sitting. He said nothing.", {"silver": -40, "stress": 10})],
  ai=1, wait=10)

C("shard_crown", "realm", "court", "왕관과 성유물", "Crown and relic",
  "대성당의 별조각을 왕실 보고로 옮길지.", "Whether to move the cathedral's star shard into the royal treasury.")

B("sc1_vault", "court", 2, "대성당 지하의 열쇠", "The key beneath the cathedral",
  """힐드룬 로엔가르드가 열쇠 하나를 들고 왔다. 대성당 지하, 별조각이 놓인 방의 열쇠였다. "교단은 조각으로 왕을 묶고, 왕은 빚으로 공작을 묶습니다. 사슬을 끊으려면 열쇠가 필요하지요." 같은 날 오트빈은 설교에서 '성유물을 훔치는 자의 손은 썩는다'고 외쳤다.""",
  """Hildrun Loengard came bearing a key: the key to the room beneath the cathedral where the star shard lies. "The Order binds the king with the shard, and the king binds the dukes with debt. To break the chain, one needs a key." That same day Otvin cried from the pulpit: 'The hand that steals a relic will rot.'""",
  chain="shard_crown", cultures=["eldmark"], minDay=40, lore=["hildrun", "valtrik", "order_daylight"],
  options=[("조각을 왕실로 옮긴다", "Move the shard to the crown",
            "한밤에 대성당 지하의 문이 열렸다. 아침 미사에서 오트빈의 목소리가 떨렸다. 공작들은 처음으로 왕 쪽을 바라보았다.", "At midnight the door beneath the cathedral opened. At morning mass Otvin's voice shook. For the first time, the dukes looked toward the throne.", {"fame": 10, "stress": 15, "silver": 60}),
           ("교단과 타협한다", "Compromise with the Order",
            "조각은 대성당에 남고, 교단은 빚의 이자를 반으로 줄였다. 힐드룬은 열쇠를 품에 넣고 떠났다. 버리지는 않았다.", "The shard stays in the cathedral and the Order halves the interest. Hildrun pocketed the key and left. She did not throw it away.", {"silver": 30})],
  ai=1, wait=10)

C("black_horse", "realm", "court", "검은말부의 마지막 겨울", "The Black Horse's last winter",
  "추르간을 칼로 굴복시킬지, 혼인으로 묶을지.", "Whether to bend Churgan by the blade, or bind him by marriage.")

B("bh1_winter", "court", 2, "굶주리는 겨울", "The hungry winter",
  """검은말부의 겨울 목초지에 눈이 무릎까지 쌓였다. 추르간의 사자가 왔다. 무릎을 꿇겠다는 말은 없었다. 대신 아이들에게 먹일 양 천 마리를 빌려 달라고 했다. 바르추의 장수들은 지금이 검은말부를 끝낼 때라고 했다.""",
  """Snow lay knee-deep on the Black Horse's winter pastures. Churgan's envoy came, with no word of kneeling; instead he asked to borrow a thousand sheep to feed the children. Barchu's captains said now was the time to finish the Black Horse.""",
  chain="black_horse", cultures=["jargai"], minDay=40, lore=["churgan", "barchu"],
  options=[("양 천 마리를 보낸다", "Send the thousand sheep",
            "양 떼가 눈길을 따라 북쪽으로 갔다. 봄이 오자 추르간이 혼자 말을 타고 모임불 앞에 왔다. 무릎은 꿇지 않았지만, 고개를 숙였다.", "The flocks went north along the snowy trail. When spring came Churgan rode alone to the Gathering Fire. He did not kneel, but he bowed his head.", {"fame": 12, "silver": -60}),
           ("눈이 녹기 전에 친다", "Strike before the thaw",
            "기마군이 눈 속으로 달려갔다. 검은말부의 천막은 쓰러졌지만, 추르간은 잡히지 않았다. 초원의 노래꾼들은 그 겨울을 오래 노래하지 않았다.", "The riders charged into the snow. The Black Horse's tents fell, but Churgan was not caught. The steppe's singers did not sing of that winter for a long time.", {"fame": 8, "stress": 15})],
  ai=1, wait=10)

C("wheel_claim", "realm", "court", "넷째 바퀴", "The fourth wheel",
  "수르야세나의 바퀴를 굴릴지. 타라데비의 장부가 그 길을 막는다.", "Whether to roll Suryasena's wheel; Taradevi's ledger blocks the way.")

B("wh1_golden_wheel", "court", 2, "금빛 바퀴", "The golden wheel",
  """수르야세나가 금빛 바퀴를 성문 앞에 세웠다. "이 바퀴가 일곱 땅을 돌면, 내가 넷째 수레바퀴 왕이다." 그날 오후 타라데비의 서기가 장부 한 권을 가져왔다. 바퀴가 지나갈 길에 놓인 항구 열두 곳의 빚 문서였다.""",
  """Suryasena set the golden wheel before the city gate: "When this wheel goes round the seven lands, I am the fourth Wheel King." That afternoon Taradevi's clerk brought a ledger: the debt papers of the twelve harbours along the wheel's road.""",
  chain="wheel_claim", cultures=["mahadipa"], minDay=40, lore=["suryasena", "taradevi", "wheel_kings"],
  options=[("바퀴를 굴린다", "Roll the wheel",
            "코끼리 백 마리가 바퀴를 끌었다. 사원의 사제들이 노래를 멈추고 하늘을 올려다보았다.", "A hundred elephants drew the wheel. The temple priests stopped singing and looked up at the sky.", {"fame": 18, "silver": -80, "stress": 10}),
           ("타라데비와 손잡는다", "Join hands with Taradevi",
            "바퀴는 성문 앞에 서 있다. 대신 향료바다의 배들이 {court}의 깃발을 달았다. 금은 바퀴보다 빨리 굴렀다.", "The wheel stands at the gate. Instead the ships of the Spice Sea fly {court}'s banner. Gold rolled faster than any wheel.", {"silver": 120})],
  ai=1, wait=10)
