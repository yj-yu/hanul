# The saga: the main storyline (world beats), the realms' arcs, the peoples' and the heroes' beats, and story quests.
from common import B, Q

# ================================================================ main storyline: five acts

B("w01_age_opens", "world", 1, "난세의 한 해가 열리다", "A year of Strife opens",
  """난세 {year}년. 천추가 깨진 뒤로 긴 세월이 흘렀다. 일곱 땅은 저마다 조각을 쥐고 천명을 말하고, 거친 혈 주위에는 맥짐승이 운다. {court}의 깃발 아래에서도 사람들은 묻는다. 누가 하늘을 다시 묶을 것인가.""",
  """Year {year} of Strife. Long years have passed since Heavenspire broke. Each of the seven lands clutches a shard and speaks of the Mandate, and vein-beasts howl around the wild wells. Under the banners of {court}, too, people ask: who will bind the sky again?""",
  lore=["who_broke", "seven_claimants"], minDay=0)

B("w02_comet_returns", "world", 1, "꼬리 둘 혜성이 다시 뜨다", "The two-tailed comet returns",
  """천추가 깨진 그해 이후 처음으로, 꼬리 둘 혜성이 북쪽 하늘에 다시 떴다. 이번에는 두 꼬리가 모두 태경을 가리킨다. 초원에서는 하늘무당 올가이가 모임불 앞에서 예언을 노래했다는 소식이 긴 길을 타고 내려왔다.""",
  """For the first time since the year Heavenspire broke, the two-tailed comet hangs in the northern sky again, and this time both tails point at Taegyeong. Down the Long Road comes word that the sky-shaman Olgai sang a prophecy before the gathering fire.""",
  lore=["olgai_prophecy", "olgai", "two_tailed_comet"], minDay=18, after=["w01_age_opens"])

B("w03_towers_hum", "world", 1, "옛탑이 울다", "The old towers hum",
  """혜성이 진 다음 날 밤, 대륙 곳곳의 옛탑이 한꺼번에 울었다. 문도 창도 없는 돌기둥에서 낮은 노래가 새어 나왔고, 탑 근처 마을의 개들이 밤새 짖었다. 수맥원은 아무 말도 하지 않았다. 그것이 더 무서웠다.""",
  """The night after the comet set, the old towers across the continent hummed all at once. A low song seeped from columns that have neither door nor window, and the dogs of the villages nearby barked all night. The Vein Keepers said nothing, which was more frightening still.""",
  lore=["long_silence", "old_towers", "towers_stir"], minDay=45, after=["w02_comet_returns"])

B("w04_black_moon", "world", 1, "검은 달의 그림자", "The shadow of the Black Moon",
  """{region}의 장터 기둥에 쪽지 한 장이 붙었다. "하늘을 다시 묶으면 누가 숨을 쉬지 못하게 되는가. 달그림자." 이튿날 밤 곳간 세 곳이 불탔다. 검은 달 교단이 다시 움직이기 시작했다.""",
  """A note was found pinned to a market post in {region}: "If the sky is bound again, who will no longer be able to breathe? Moonshadow." The next night three granaries burned. The Black Moon is moving again.""",
  lore=["black_moon", "moon_shadow"], minDay=75, after=["w01_age_opens"])

B("w05_two_shards", "world", 2, "두 조각이 한 손에", "Two shards in one hand",
  """{court}가 두 번째 별조각을 손에 넣었다. 그날 밤 두 조각이 서로를 향해 기울며 낮게 울었고, 사흘 거리 밖의 무당들까지 그 소리를 들었다. 별의 학당은 이것을 '조각의 노래'라 기록했다. 일곱 땅의 군주들이 일제히 {court} 쪽을 돌아보았다.""",
  """{court} has taken a second star shard. That night the two shards leaned toward each other and sang, low, and shamans three days' ride away heard it. The Star Academy recorded it as the song of the shards. The rulers of all seven lands turned to look toward {court}.""",
  lore=["shard_song", "star_shards"], shards=2)

B("w06_keepers_warn", "world", 2, "수맥원의 첫 경고", "The Vein Keepers' first warning",
  """{ruler}에게 이름 없는 편지 한 통이 왔다. 같은 필체, 같은 끝맺음. "혈을 서둘러 묶지 마라." 수맥원이 첫 번째 경고를 보냈다. 경고는 두 번까지라고 한다.""",
  """A letter with no name came to {ruler}, in the same hand and with the same closing words as ever: "Do not hurry to bind the wells." The Vein Keepers have sent their first warning. There are at most two, they say.""",
  lore=["vein_keepers", "nameless_abbot"], after=["w05_two_shards"], minDay=60)

B("w07_beasts_rise", "world", 2, "맥짐승의 해", "The year of the vein-beasts",
  """거친 혈들이 더 거칠어졌다. 돌비늘 범이 산마을로 내려오고, 뿔 셋 소가 북쪽 길의 상단을 덮쳤다. 사람들은 천추가 없는 땅이 얼마나 오래 버틸 수 있는지 묻기 시작했다.""",
  """The wild wells have grown wilder. Stone-scaled tigers come down into mountain villages and three-horned oxen trample caravans on the northern road. People have begun to ask how long a land without Heavenspire can last.""",
  lore=["wild_wells"], minDay=150, after=["w03_towers_hum"])

B("w08_soyeon_record", "world", 2, "백리 소연의 기록", "Baekri Soyeon's record",
  """떠도는 군사 백리 소연이 {court}에 나타나 편지 꾸러미를 남기고 사라졌다. 태경 기록관에서 빼돌린 문서의 사본이었다. 거기에는 천추각의 열쇠를 가진 사람이 그 밤 한 명뿐이었다는 기록이 있었다. 소연은 그 편지를 태경 기록관에 돌려 달라고 부탁했다.""",
  """Baekri Soyeon, the wandering strategist, appeared at {court}, left a bundle of letters and was gone. They were copies of papers smuggled out of the Taegyeong archive, recording that on that night only one person held the key to the Heavenspire Hall. Soyeon asked that the letters be returned to the archive in Taegyeong.""",
  lore=["baekri_soyeon", "somyeong"], minDay=200, after=["w04_black_moon"], quest="story_soyeon_letters", questRegion="taegyeong")

B("w09_first_fall", "world", 3, "한 왕조가 무너지다", "A dynasty falls",
  """한 나라가 마지막 땅을 잃었다. 그 깃발은 이제 연대기에만 남는다. 타라푸라의 사제들은 수레바퀴 사원의 첫 계단에 모여 바퀴의 말을 소리 내어 읽었다.""",
  """A realm has lost the last of its land; its banner survives only in the chronicles. The priests of Tarapura gathered on the first step of the Wheel Temple and read the saying of the wheel aloud.""",
  lore=["wheel_saying"], fallen=1)

B("w10_three_shards", "world", 3, "천추각이 울다", "The Heavenspire Hall cries out",
  """{court}가 세 번째 조각을 얻자, 태경 지하의 받침이 크게 울었다. 별쇠 받침에서 지워졌던 이름 하나가 다시 떠올랐다. 천원의 천문관들은 날읽기의 마지막 장을 펼쳤다.""",
  """When {court} took a third shard, the pedestal beneath Taegyeong cried out. One of the names worn from the star-iron reappeared. Cheonwon's astronomers opened the last page of their almanac.""",
  lore=["heavenspire_hall", "almanac"], shards=3)

B("w11_keepers_second", "world", 3, "수맥원의 두 번째 경고", "The Vein Keepers' second warning",
  """두 번째 편지가 {ruler}에게 왔다. 이번에는 한 줄이 더 있었다. "지도리가 문을 붙잡으면 문은 썩는다." 늙은 황제 소명제의 유언이었다.""",
  """A second letter came to {ruler}, and this time there was one more line: "When the hinge grips the door, the door rots." They were the last words of the old emperor Somyeong.""",
  lore=["zaira_reckoning"], shards=3, after=["w06_keepers_warn", "w10_three_shards"])

B("w12_beyond_sea", "world", 3, "서리바다 너머의 배", "A ship from beyond the Frost Sea",
  """본 적 없는 돛을 단 배가 {region} 앞바다에 닿았다. 배에는 서리땅의 돌메와 볕땅의 모래이리가 타고 있었다. 그들은 바다 너머의 대륙들과, 끝땅의 얼음 밑에서 비치는 빛에 대해 말했다.""",
  """A ship under sails nobody had seen before came in off {region}, carrying Dolme of the Frostlands and Moraeiri of the Sunlands. They spoke of the continents beyond the sea, and of a light that shines up through the ice of the Last Land.""",
  lore=["beyond_sea", "ninth_shard"], minDay=270, after=["w07_beasts_rise"])

B("w13_four_shards", "world", 4, "하늘이 기울다", "The sky leans",
  """네 조각이 {court}의 손에 모였다. 조각의 노래가 하늘까지 높아져, 맑은 날에도 태경 하늘에 희미한 줄무늬가 보였다. 별의 학당은 자이라의 계산서를 다시 꺼냈다. 지우라던 셋째 줄을 모두가 읽었다.""",
  """Four shards are gathered in the hands of {court}. The song of the shards climbs into the sky, and faint stripes show over Taegyeong even on clear days. The Star Academy brought out Zaira's reckoning again, and this time everyone read the third line they had been told to strike.""",
  lore=["zaira_reckoning", "amane_dream"], shards=4)

B("w14_great_work", "world", 4, "큰 역사가 시작되다", "The great work begins",
  """{court}가 큰 역사를 일으켰다. 수만 명이 돌을 나르고, 서관과 무당과 사제가 한자리에 모였다. 사람들은 그것이 새 천추가 될지, 천추를 대신할 무엇이 될지 알지 못한다.""",
  """{court} has begun its great work. Tens of thousands haul stone, and scribes, shamans and priests gather in one place. Nobody knows whether it will be a new Heavenspire or something to take its place.""",
  lore=["amane_dream"], wonder=True)

B("w15_five_shards", "world", 5, "천명의 문턱", "The threshold of the Mandate",
  """다섯 번째 조각이 {court}에 닿은 밤, 백리 소연이 마지막 기록을 공개했다. 늙은 황제 소명제의 친필이었다. 천추는 깨진 것이 아니라 풀려난 것이었다. 삼백 년 동안 변방의 맥을 중심으로 끌어당겨 왔기에. 이제 {ruler} 앞에 질문이 놓였다. 천명을 다시 세우는 것은 옳은가.""",
  """On the night the fifth shard reached {court}, Baekri Soyeon made her last record public. It was in the hand of the old emperor Somyeong: Heavenspire had not been broken but released, because for three hundred years it had drawn the Maek of the borderlands toward the centre. Now a question lies before {ruler}: is it right to raise the Mandate again?""",
  lore=["truth_somyeong", "who_broke"], shards=5)

B("w16_wheel_turns", "world", 5, "바퀴가 한 번 돌다", "The wheel turns once",
  """{court}가 이 시대를 끝냈다. 연대기가 한 권 닫히고, 새 세대가 그 첫 장을 편다. 마하디파 사제들은 말한다. 바퀴는 부서지지 않는다. 다만 돈다. 끝땅의 얼음 밑에서는 아직도 빛이 비친다.""",
  """{court} has ended this age. One volume of the chronicle closes, and a new generation opens its first page. The priests of Mahadipa say: the wheel does not break; it turns. Under the ice of the Last Land, the light still shines.""",
  lore=["wheel_saying", "ninth_shard"], victory=True)

# ================================================================ the realms' arcs

def realm(culture, beats):
    for b in beats:
        B(*b[:7], cultures=[culture], **b[7])

realm("cheonwon", [
  ("c_cheonwon_1", "court", 1, "황도의 아침", "Morning in the capital",
   """태경 성문이 열리자 청동 글자 기둥들이 일제히 울었다. {ruler}는 천추각으로 내려가 빈 받침 앞에 섰다. 받침 둘레의 지워진 일곱 이름이 오늘따라 또렷이 비어 보였다.""",
   """When the gates of Taegyeong opened, the bronze columns of script rang together. {ruler} went down into the Heavenspire Hall and stood before the empty pedestal. Today the seven worn-away names around it looked emptier than ever.""",
   dict(lore=["heavenspire_hall", "gi_hyeon"], minDay=2)),
  ("c_cheonwon_2", "court", 2, "북관의 천문관", "The astronomers of the north pass",
   """천문관들이 날읽기의 새 장을 마쳤다. 흩어진 조각들이 모두 태경을 향해 기운다는 기록이었다. 그러나 북쪽 고개의 관측소에는 아직 전해지지 않았다. 누군가 날읽기를 백수관까지 가져가야 한다.""",
   """The astronomers have finished a new chapter of the almanac: every scattered shard leans toward Taegyeong. But it has not yet reached the observatory on the northern pass. Someone must carry the almanac to Baeksu Pass.""",
   dict(lore=["almanac"], minDay=40, quest="story_cheonwon_almanac", questRegion="baeksugwan")),
  ("c_cheonwon_3", "court", 3, "자리를 잃은 황도", "The seat lost",
   """태경이 {court}의 손을 떠났다. 조정은 자리를 옮겼지만, 천원 사람들은 안다. 조각은 날아가도 자리는 남는다던 말이, 이제는 자리도 잃었다는 말이 되었다.""",
   """Taegyeong has slipped from the hands of {court}. The court has moved, but Cheonwon folk know: "the shards may fly, but the seat remains" has become "now the seat is lost too".""",
   dict(lore=["founding"], lostSeat=True)),
])

realm("hanmoe", [
  ("c_hanmoe_1", "court", 1, "산성 회의", "The council of mountain forts",
   """바람재 산성에 성주들이 모였다. 북쪽으로 먼저 치자는 젊은 성주들과 산을 지켜야 한다는 어른들이 밤새 다투었다. 결론은 늘 그렇듯 늦었다. 회의가 끝날 무렵 흰뫼 쪽에서 안개가 내려왔다.""",
   """The castellans gathered in the fort of Baramjae. The young lords who wanted to strike north first and the elders who would hold the mountains argued all night. As always, the decision came late. As the council ended, mist came down from Huinmoe.""",
   dict(lore=["hanui", "sky_pond"], minDay=2)),
  ("c_hanmoe_2", "court", 2, "하늘못의 제물", "An offering for the Sky Pond",
   """큰무당 하늬가 사람을 보냈다. 겨울이 오기 전에 하늘못에 제물을 올려야 한다고. 못 속의 아이가 뒤척인다는 말도 덧붙였다. 길이 닫히기 전에 누군가 흰뫼에 올라야 한다.""",
   """The great shaman Hanui sent word: an offering must be raised to the Sky Pond before winter, and the child in the pond is stirring in its sleep. Someone must climb Huinmoe before the road closes.""",
   dict(lore=["hanui_song"], minDay=50, quest="story_hanmoe_offering", questRegion="huinmoe")),
  ("c_hanmoe_3", "court", 3, "산이 먹히다", "The mountain is eaten",
   """{court}의 조각이 둘을 넘었다. 그날 흰뫼의 눈이 한낮에 녹았다. 하늬는 국수를 끓이지 않았다. 대신 오래된 자장가를 처음부터 끝까지 불렀다.""",
   """The shards of {court} now number more than two. That day the snow on Huinmoe melted at noon. Hanui did not boil noodles; instead she sang the old lullaby from beginning to end.""",
   dict(lore=["hanui_song", "shard_song"], shards=3)),
])

realm("amanagi", [
  ("c_amanagi_1", "court", 1, "천 개의 문", "A thousand gates",
   """카스미노 만에 안개가 걷히자 붉은 문 천 개가 드러났다. 하늘무녀 아마네가 가장 안쪽 사당에서 나와 섬주들에게 말했다. "올해는 칼이 덜 울기를." 섬주들은 고개를 숙였지만 칼자루에서 손을 떼지 않았다.""",
   """When the mist lifted from Kasumino bay, a thousand red gates appeared. The Sky Maiden Amane came out of the innermost shrine and told the island lords, "May the blades weep less this year." The lords bowed, but kept their hands on their hilts.""",
   dict(lore=["amane", "thousand_shrines"], minDay=2)),
  ("c_amanagi_2", "court", 2, "만령제의 등불 배", "The lantern boats of the spirit festival",
   """만령제가 다가온다. 후지가마에서 만든 등불 배를 카스미노까지 무사히 끌고 와야 하는데, 새벽바다에 검은 돛이 보인다. 칼을 찬 호위가 필요하다.""",
   """The spirit festival draws near. The lantern boats made in Fujigama must be brought safely to Kasumino, but black sails have been sighted on the Dawn Sea. An armed escort is needed.""",
   dict(lore=["shirosaki_toki", "kurodake_forge"], minDay=55, quest="story_amanagi_lanterns", questRegion="fujigama")),
  ("c_amanagi_3", "court", 3, "아마네의 꿈", "Amane's dream",
   """아마네가 꿈 이야기를 처음으로 섬주 회의에서 했다. 나무와 뿌리와 마른 땅의 꿈. 몇몇 섬주는 웃었다. 늙은 섬주 몇은 웃지 않았다.""",
   """For the first time Amane told her dream before the council of island lords: the tree, the roots, the parched land. Some laughed. A few old lords did not.""",
   dict(lore=["amane_dream"], minDay=160, atWar=True)),
])

realm("karamsar", [
  ("c_karamsar_1", "court", 1, "바람탑의 노래", "The song of the wind towers",
   """미르자반의 바람탑들이 아침 바람을 받아 노래했다. 긴 길의 통행세 장부가 샤의 탁자에 올랐다. 숫자는 좋았다. 그러나 별우물 바닥의 조각은 또 조금 동쪽으로 기울었다.""",
   """The wind towers of Mirzavan sang in the morning breeze, and the Long Road's toll ledgers were laid on the Shah's table. The numbers were good. But the shard at the bottom of the Star Well had leaned a little further east again.""",
   dict(lore=["star_well", "zaira"], minDay=2)),
  ("c_karamsar_2", "court", 2, "별우물의 관측 기록", "The Star Well's observations",
   """자이라가 별우물의 관측 기록을 자이간 학당으로 보내 달라 청했다. 조각이 기우는 각도를 계산서에 넣어야 한다고. 사막 길에 모래이리 약탈자가 출몰한다는 소문이 있다.""",
   """Zaira has asked for the Star Well's observations to be sent to the Academy in Zaigan, to add the shard's angle of lean to her reckoning. Moraeiri raiders are rumoured on the desert road.""",
   dict(lore=["star_academy"], minDay=45, quest="story_karamsar_reckoning", questRegion="zaigan")),
  ("c_karamsar_3", "court", 3, "셋째 줄", "The third line",
   """{court}의 조각이 셋이 되자 자이라가 학당 앞에서 계산서를 읽었다. 셋째 줄까지. 학당의 보수파가 그녀를 끌어내리려 했지만, 학생들이 막아섰다.""",
   """When the shards of {court} numbered three, Zaira read her reckoning in front of the Academy, all the way to the third line. The old guard tried to drag her down; the students stood in their way.""",
   dict(lore=["zaira_reckoning"], shards=3)),
])

realm("eldmark", [
  ("c_eldmark_1", "court", 1, "비 내리는 왕도", "Rain on the royal city",
   """로엔가르드에 겨울비가 내렸다. 대성당의 색유리가 비에 젖어 첫빛처럼 번졌다. 대사제 오트빈은 지하 성소의 열쇠를 목에 건 채 동방 원정을 설교했다. 왕의 자리에서는 아무도 박수 치지 않았다.""",
   """Winter rain fell on Loengard, and the cathedral's stained glass ran with it like First Light. High priest Otvin preached the eastern crusade with the sanctum key hanging at his neck. Nobody clapped from the king's seat.""",
   dict(lore=["otvin", "cathedral_sanctum", "otvin_sermon"], minDay=2)),
  ("c_eldmark_2", "court", 2, "숲 노파의 편지", "A letter from the forest crone",
   """하르트마르크 숲의 노파가 편지를 보냈다. 교단 모르게 전해 달라는 부탁과 함께. 편지에는 성소 벽화의 다른 읽기가 적혀 있었다. 성인이 가리키는 것은 원정의 길이 아니라, 불이 꺼질 곳이라고.""",
   """A crone of the Hartmark forest has sent a letter, asking that it be carried without the Order knowing. It gives another reading of the sanctum mural: the saint does not point the road of the crusade, but to where the fire will go out.""",
   dict(lore=["light_fire_war"], minDay=50, quest="story_eldmark_crone", questRegion="hartmark")),
  ("c_eldmark_3", "court", 3, "원정의 깃발", "The crusade's banner",
   """{court}가 동쪽에서 싸우고 있다. 오트빈의 설교가 이루어지는가. 기사들의 맹세는 올해 한 줄 더 길어졌다. 숲에서는 솔바람의 노래가 멎었다.""",
   """{court} fights in the east. Is Otvin's sermon coming true? This year the knights' oath grew by one more line. In the forest, the songs of the Solbaram fell silent.""",
   dict(lore=["otvin_sermon"], minDay=120, atWar=True)),
])

realm("jargai", [
  ("c_jargai_1", "court", 1, "모임불", "The gathering fire",
   """하늘 호숫가에 부족들이 모였다. 모임불은 꺼진 적이 없다. 제단 마차 위의 조각이 불빛을 받아 하늘색으로 빛났다. 올가이가 칸 곁에서 웃으며 말했다. "하늘의 조각이니 땅에 묶일 리가 없지." """,
   """The tribes gathered on the shore of Sky Lake by the fire that has never gone out. On the altar wagon the shard caught the firelight and glowed sky-blue. Beside the khan, Olgai laughed: "It is a shard of the sky. Of course the earth cannot hold it." """,
   dict(lore=["gathering_fire", "first_khan"], minDay=2)),
  ("c_jargai_2", "court", 2, "흰 무덤의 공물", "Offerings for the White Barrow",
   """첫 대칸의 무덤 사이로 말발굽 소리가 들린다는 소식이 왔다. 올가이는 공물을 올려야 한다고 했다. 소금과 비단과, 얼음강에서 주운 화살촉 하나를.""",
   """Word has come that hoofbeats are heard among the first great khan's cairns. Olgai says offerings must be made: salt, silk, and an arrowhead picked up at Ice River.""",
   dict(lore=["white_barrow", "ice_river"], minDay=45, quest="story_jargai_barrow", questRegion="white_barrow")),
  ("c_jargai_3", "court", 3, "하늘 아래 울타리 하나", "One fence under the sky",
   """{court}의 기수들이 얼음강 남쪽 땅을 밟았다. 첫 대칸이 멈춘 자리를 넘어선 것이다. 올가이는 그날 밤 예언을 노래하지 않았다. 다만 조용히 말을 쓰다듬었다.""",
   """The riders of {court} have set foot south of Ice River, past the place where the first great khan was stopped. Olgai sang no prophecy that night, only stroked a horse in silence.""",
   dict(lore=["olgai_prophecy"], holds=["ice_river"], minDay=30)),
])

realm("mahadipa", [
  ("c_mahadipa_1", "court", 1, "바퀴의 아침", "Morning of the wheel",
   """타라푸라의 청동 바퀴가 바람 없이 천천히 돌았다. 순례자들이 계단을 올라 바퀴를 한 번씩 밀고 소원을 빌었다. 향료 연기 속의 조각은 오늘도 고요했다.""",
   """The bronze wheel of Tarapura turned slowly without wind. Pilgrims climbed the steps, gave the wheel one push each and made their wishes. In the incense smoke the shard was still, as on every day.""",
   dict(lore=["wheel_temple", "ananta"], minDay=2)),
  ("c_mahadipa_2", "court", 2, "칼라티르타 순례", "The pilgrimage to Kalatirtha",
   """우기가 끝나 순례의 계절이 왔다. 수천 명의 순례자가 칼라티르타로 향하는데, 정글 길에 맥짐승이 나온다. 아난타가 순례자들과 함께 걷겠다고 했지만, 창을 든 호위가 필요하다.""",
   """The rains are over and the pilgrim season has come. Thousands are bound for Kalatirtha, but vein-beasts prowl the jungle road. Ananta has offered to walk with the pilgrims, but spears are needed too.""",
   dict(lore=["wheel_saying"], minDay=50, quest="story_mahadipa_pilgrims", questRegion="kalatirtha")),
  ("c_mahadipa_3", "court", 3, "수레바퀴 왕", "The Wheel King",
   """{court}가 조각 둘을 쥐었다. 왕들의 회의에서 {ruler}를 수레바퀴 왕이라 부르는 목소리가 처음 나왔다. 사제들은 바퀴를 세게 돌리지 말라고 경고했다.""",
   """{court} holds two shards. At the council of kings, a voice called {ruler} the Wheel King for the first time. The priests warned against turning the wheel too hard.""",
   dict(lore=["wheel_saying"], shards=2)),
])

# ================================================================ the peoples' arcs (any court that stands well with them)

PEOPLE_BEATS = [
  ("dolme", "돌에 새긴 약속", "A promise carved in stone",
   """깊은홀의 돌메 장로들이 {court}에 돌판 하나를 보냈다. 이름과 날짜와 한 줄의 약속이 새겨져 있었다. 돌이 닳을 때까지 간다는 그 약속이다.""",
   """The elders of the deep halls sent {court} a stone tablet carved with names, a date and a single line of promise: the kind that lasts until the stone wears away."""),
  ("solbaram", "숲이 길을 내다", "The forest opens a way",
   """솔바람의 노래꾼들이 {court}의 군대 앞에서 노래했다. 다음 날 아침, 숲의 길이 하나 더 열려 있었다.""",
   """Solbaram singers sang before the army of {court}. The next morning there was one more path through the forest."""),
  ("dueok", "씨름판의 맹세", "An oath in the wrestling ring",
   """두억 장사들이 {court}의 장수들과 씨름판에서 맞붙었다. 진 쪽이 술을 샀고, 이긴 쪽이 맹세했다. 두억은 한번 한 거래를 반드시 지킨다.""",
   """Dueok strongmen wrestled the generals of {court}. The losers bought the drinks and the winners swore an oath. The Dueok keep every bargain."""),
  ("haein", "파도의 노래", "The song of the waves",
   """해인의 노래꾼이 {court}의 포구에 올라 파도의 노래를 불렀다. 그 노래에는 천추가 서기 전의 바다가 들어 있었다.""",
   """A Haein singer came ashore at a harbour of {court} and sang the song of the waves. In it was the sea as it was before Heavenspire rose."""),
  ("moraeiri", "길을 아는 자", "Those who know the road",
   """모래이리 길잡이들이 {court}의 깃발 아래로 왔다. 그들에게 길은 길을 아는 자의 것이다. 오늘부터 그 길은 {court}의 것이기도 하다.""",
   """Moraeiri guides have come under the banner of {court}. To them a road belongs to whoever knows it; from today, their roads belong to {court} as well."""),
  ("yeoubi", "여우비의 혼례", "The fox-rain wedding",
   """해가 난 날 {region}에 비가 내렸다. 사람들이 웃으며 말했다. 여우비가 장가간다. 그날 등불장터에서 {court}에 보내는 선물이 도착했다.""",
   """Rain fell on {region} under a bright sun, and people laughed and said the Yeoubi were holding a wedding. That day a gift for {court} arrived from the lantern markets."""),
  ("barga", "거인의 의리", "A giant's loyalty",
   """바르가 열둘이 {court}의 진영으로 걸어 들어왔다. 말들이 뒤로 물러섰다. 맨 앞의 거인이 무릎을 꿇고 말했다. 평생이다.""",
   """Twelve Barga walked into the camp of {court}, and the horses backed away. The giant at the front knelt and said one word: lifelong."""),
  ("garam", "강은 서두르지 않는다", "The river never hurries",
   """가람의 강 지킴이가 {court}에 와서 석 달 뒤 큰물이 진다고 일러 주었다. 그리고 덧붙였다. 강은 서두르지 않지만 늘 바다에 닿는다.""",
   """A Garam river-warden came to {court} to warn of a great flood three months hence, and added: the river never hurries, yet it always reaches the sea."""),
]
for name, ko, en, tko, ten in PEOPLE_BEATS:
    B(f"p_{name}", "court", 2, ko, en, tko, ten, lore=[f"people_{name}"], people=name, standing=45, minDay=20)

# ================================================================ heroes' personal stories

B("h01_first_road", "hero", 1, "길 위의 첫날", "First day on the road",
  """{hero}는 {region}의 주막에서 첫 밤을 보냈다. 옆자리의 상단 일꾼이 긴 길의 소문을 늘어놓았다. 칠 년째 흉년인 고을, 맥짐승이 나온 고개, 사람을 구하는 길벗 연합의 숙소. 길은 넓고, 할 일은 많다.""",
  """{hero} spent a first night at an inn in {region}. A caravan hand at the next table rattled off the rumours of the Long Road: a county in its seventh lean year, a pass where vein-beasts were seen, a Gilbeot inn hiring hands. The road is wide, and there is much to do.""",
  lore=["long_road", "gilbeot"], minDay=1)

B("h02_name_spreads", "hero", 2, "이름이 퍼지다", "A name spreads",
  """주막에서 처음 듣는 이야기꾼이 {hero}의 이름을 노래에 넣었다. 조금 부풀려졌지만, 틀린 말은 아니었다. 그날 길벗 연합의 회색 수염 도산이 {hero}에게 술 한 잔을 보냈다.""",
  """A storyteller {hero} had never heard before put {hero}'s name in a song. It was a little inflated, but not untrue. That day Dosan Greybeard of the Gilbeot League sent {hero} a drink.""",
  lore=["dosan"], gain=3, fame=30, after=["h01_first_road"])

B("h03_first_oath", "hero", 2, "첫 맹세", "The first oath",
  """{hero}가 처음으로 한 군주 앞에 무릎을 꿇었다. 길 위의 사람이 깃발 아래 사람이 되는 날이다. 맹세의 말은 짧았고, 그 말의 무게는 길었다.""",
  """For the first time {hero} knelt before a ruler. It is the day a person of the road becomes a person of a banner. The words of the oath were short; their weight was long.""",
  lore=["mandate"], posts=["courtier", "general", "governor"])

B("h04_governor", "hero", 3, "고을을 맡다", "Charge of a county",
  """{hero}가 {region}의 태수가 되었다. 곳간 열쇠와 호적 장부와, 문 앞에 늘어선 백성들의 하소연이 한꺼번에 건네졌다. 칼보다 무거운 것이 있다는 것을 {hero}는 그날 알았다.""",
  """{hero} has been made governor of {region}. The granary keys, the census rolls and the line of petitioners at the door were handed over all at once. That day {hero} learned there are things heavier than a sword.""",
  lore=["long_peace"], posts=["governor"])

B("h05_banner", "hero", 4, "깃발을 세우다", "Raising a banner",
  """{hero}의 깃발이 올랐다. 이제 다른 군주들이 {hero}를 셈에 넣는다. 천추각의 빈 받침이 {hero}의 이름도 부르기 시작했을까.""",
  """{hero}'s banner has been raised. Now other rulers count {hero} in their reckonings. Has the empty pedestal in the Heavenspire Hall begun calling {hero}'s name, too?""",
  lore=["heavenspire_hall", "star_shards"], posts=["ruler", "chief"], gain=5)

B("h06_tower", "hero", 2, "닫힌 탑 앞에서", "Before a sealed tower",
  """{hero}가 {region}의 옛탑 앞에 섰다. 문도 창도 없는 검은 돌. 손을 대자 돌 안쪽에서 누군가 같은 자리에 손을 대는 것 같았다. 낮은 노래가 들렸다. 배운 적 없는데 아는 노래였다.""",
  """{hero} stood before the old tower at {region}: black stone without door or window. When {hero} laid a hand on it, it felt as if someone inside laid a hand on the same spot. A low song could be heard, one {hero} had never learned and yet knew.""",
  lore=["towers_stir", "long_silence"], gain=8,
  reach=["misttower", "cloudtower", "dawntower", "eltower", "kitotower", "laketower", "lanterntower", "mosstower", "panyatower", "startower", "maluspire"])

B("h07_great_well", "hero", 2, "대혈 앞에서", "At a great well",
  """{hero}가 {region}의 대혈에 닿았다. 발밑에서 맥이 북처럼 울렸다. 멀지 않은 곳에 별조각이 있다. 무당이 아니어도 그 방향을 알 수 있었다.""",
  """{hero} has reached the great well of {region}. The Maek drummed underfoot. A star shard lies not far off; even one who is no shaman could tell which way.""",
  lore=["star_shards", "maek"], gain=5,
  reach=["taegyeong", "baramjae", "kasumino", "mirzavan", "loengard", "sky_lake", "tarapura"])

B("h08_wild_well", "hero", 2, "거친 혈의 숨", "The breath of a wild well",
  """{region}의 땅이 뒤틀려 있었다. 나무는 거꾸로 자라는 듯했고, 돌에서 김이 올랐다. 거친 혈이다. {hero}는 멀리서 맥짐승의 울음을 들었고, 그 소리를 평생 잊지 못할 것 같았다.""",
  """The ground at {region} was twisted: trees seemed to grow upside down, steam rose from the stones. A wild well. {hero} heard a vein-beast cry in the distance and suspected it would never be forgotten.""",
  lore=["wild_wells"], gain=6, reach=["veinden", "veinfen", "wildwellspring", "silentwellspring", "nagadvipa"])

B("h09_ananta", "hero", 3, "떠도는 스승", "The wandering teacher",
  """맨발의 수행자가 {hero}의 모닥불 곁에 앉았다. 아난타라고 했다. 밤새 숨 쉬는 법을 가르쳐 주고, 새벽에 칼라티르타로 편지 한 통을 전해 달라 부탁했다. "바퀴 밑에 깔리는 사람이 조금 줄기를." """,
  """A barefoot ascetic sat down by {hero}'s campfire and gave the name Ananta. All night Ananta taught {hero} how to breathe, and at dawn asked for a letter to be carried to Kalatirtha. "So that a few fewer end up under the wheel." """,
  lore=["ananta", "wheel_saying"], gain=4, fame=15, minDay=90, quest="story_ananta_letter", questRegion="kalatirtha")

B("h10_soyeon", "hero", 4, "백리 소연과의 만남", "Meeting Baekri Soyeon",
  """비 오는 역참에서 말이 적은 여인이 {hero}에게 말을 걸었다. 백리 소연. 그녀는 {hero}의 이름을 이미 알고 있었다. "천추가 왜 깨졌는지 알고 싶은 사람은 많지 않아요. 당신은 그중 하나인가요?" """,
  """At a post station in the rain, a woman of few words spoke to {hero}: Baekri Soyeon. She already knew {hero}'s name. "Not many people want to know why Heavenspire broke. Are you one of them?" """,
  lore=["baekri_soyeon", "who_broke", "black_moon"], gain=6, fame=20, minDay=150, after=["w04_black_moon"])

# ================================================================ story quests

Q("story_soyeon_letters", "courier", "소연의 편지", "Soyeon's letters",
  """{court}가 백리 소연이 남긴 편지 꾸러미를 {region}의 기록관에 돌려보내려 합니다. 검은 달 교단이 그 편지를 노린다는 소문이 있습니다.""",
  """{court} wants the bundle of letters Baekri Soyeon left returned to the archive at {region}. The Black Moon is rumoured to be after them.""",
  days=40, silver=90, fame=10, merit=14)
Q("story_cheonwon_almanac", "courier", "날읽기 전달", "Carrying the almanac",
  """{court}의 천문관들이 새로 쓴 날읽기를 {region}의 관측소에 전해야 합니다.""",
  """{court}'s astronomers need their new almanac carried to the observatory at {region}.""", days=30, silver=60, fame=6, merit=10)
Q("story_hanmoe_offering", "courier", "하늘못 제물", "An offering for the Sky Pond",
  """{court}가 겨울이 오기 전에 {region} 하늘못에 올릴 제물을 보냅니다. 길이 닫히기 전에 올라야 합니다.""",
  """{court} is sending an offering for the Sky Pond at {region}, to be carried up before winter closes the road.""", days=30, silver=50, fame=7, merit=10)
Q("story_amanagi_lanterns", "escort", "등불 배 호위", "Escorting the lantern boats",
  """{court}가 만령제에 쓸 등불 배를 {region}에서 지켜 줄 호위를 구합니다. 새벽바다에 검은 돛이 보입니다.""",
  """{court} seeks an escort for the festival lantern boats at {region}; black sails have been sighted on the Dawn Sea.""", days=35, silver=80, fame=8, merit=12, men=60)
Q("story_karamsar_reckoning", "courier", "관측 기록 전달", "Carrying the observations",
  """{court}가 별우물의 관측 기록을 {region}의 별의 학당에 보내려 합니다. 사막 길에 약탈자가 나온다고 합니다.""",
  """{court} wants the Star Well's observations taken to the Star Academy at {region}. Raiders are said to haunt the desert road.""", days=30, silver=70, fame=6, merit=10)
Q("story_eldmark_crone", "courier", "숲 노파의 편지", "The crone's letter",
  """{court}에 숲 노파의 편지가 왔습니다. 교단 모르게 {region}까지 전해야 합니다.""",
  """A letter from a forest crone has come to {court}; it must reach {region} without the Order knowing.""", days=30, silver=60, fame=6, merit=8)
Q("story_jargai_barrow", "courier", "흰 무덤의 공물", "Offerings for the barrow",
  """{court}가 첫 대칸의 무덤에 올릴 공물을 {region}으로 보냅니다.""",
  """{court} is sending offerings for the first great khan's cairn at {region}.""", days=30, silver=50, fame=7, merit=10)
Q("story_mahadipa_pilgrims", "escort", "순례자 호위", "Guarding the pilgrims",
  """{court}가 {region}으로 가는 순례자들을 지킬 창을 구합니다. 정글 길에 맥짐승이 나옵니다.""",
  """{court} seeks spears to guard the pilgrims bound for {region}; vein-beasts prowl the jungle road.""", days=40, silver=90, fame=9, merit=12, men=60)
Q("story_ananta_letter", "courier", "아난타의 편지", "Ananta's letter",
  """{court}의 게시판에 맨발의 수행자가 남긴 편지가 걸렸습니다. {region}까지 전해 달라고 합니다.""",
  """A letter left by a barefoot ascetic hangs on {court}'s board, to be carried to {region}.""", days=45, silver=40, fame=8, merit=6)
