# Prologues: the world's opening, each culture's, and the hero's.
from common import P

P("world", "world", 0, "천추", "Heavenspire", [
  ("nine_stars", "태초에 하늘과 땅은 한 몸이었다. 둘이 어떻게 갈라졌는지는 사당마다 다르게 말한다. 다만 갈라진 틈으로 흐르기 시작한 것이 맥이라는 데는 모두 동의한다.",
   "In the beginning sky and ground were one body. Every temple tells a different tale of how they parted; all agree that what began to flow through the rift was the Maek.", "창세", "The beginning"),
  ("old_towers", "옛사람들은 큰 혈마다 탑을 세워 맥을 다스렸다. 그리고 어느 해, 한꺼번에 사라졌다. 닫힌 탑만 남았다.",
   "The old folk raised a tower over every great well to govern the Maek. Then, in a single year, they vanished. Only the sealed towers remain.", "긴 침묵", "The Long Silence"),
  ("heavenspire", "난세 전 312년, 태조 기 현이 별쇠로 천추를 벼려 태경 대혈 위에 세웠다. 하늘을 꿰는 축. 삼백 년 동안 땅이 잠잠했다.",
   "312 years before Strife, Gi Hyeon forged Heavenspire from star-iron and raised it over the great well of Taegyeong: the spire that pins the sky. For three hundred years the land was still.", "난세 전 312년 · 태경", "312 years before Strife · Taegyeong"),
  ("black_moon", "그리고 검은 달이 뜬 밤, 천추가 깨졌다. 조각들이 빛줄기가 되어 사방의 대혈로 날아갔다.",
   "Then, on the night of the black moon, Heavenspire broke. Its shards flew off as streams of light to the great wells of many lands.", "난세 원년", "Year 1 of Strife"),
  ("seven_lands", "여러 땅은 저마다 조각을 쥐고 천명을 말한다. 다섯 조각을 모아 천추각에 올리는 자가 하늘을 다시 묶으리라.",
   "Each of the many lands clutches a shard and claims the Mandate. Whoever raises five shards in the Heavenspire Hall will bind the sky again.", "주장자들", "The claimants"),
  ("strife", "난세 {year}년. 거친 혈이 울고, 산등성이마다 봉화가 타오른다. 그런데 아무도 묻지 않는다. 천추는 왜 깨졌는가.",
   "Year {year} of Strife. Wild wells howl and beacons flare along the ridges. Yet nobody asks: why did Heavenspire break?", "난세 {year}년", "Year {year} of Strife"),
])

CULTURES = [
  ("cheonwon", "cheonwon_city", "천원 제국", "The Cheonwon Empire",
   "태경, 두 강 사이의 황도. 청동 글자 기둥이 울리고 서관이 땅에 글을 새긴다. 조각은 날아가도 자리는 남는다.",
   "Taegyeong, the capital between two rivers. Bronze columns of script ring and scribes carve writing into the land. The shards may fly, but the seat remains.", "태경", "Taegyeong"),
  ("hanmoe", "hanmoe_peaks", "한뫼 연합", "The Hanmoe Confederation",
   "안개로 숨 쉬는 산맥, 방울 단 뿔 투구, 한 줄로 우는 활시위. 흰뫼 하늘못 아래에 조각이 잠들어 있다.",
   "Mountains that breathe mist, horned helms hung with bells, bowstrings that sing as one. Beneath the Sky Pond of Huinmoe, a shard sleeps.", "바람재", "Baramjae"),
  ("amanagi", "amanagi_isles", "아마나기 열도", "The Amanagi Isles",
   "열두 화산섬, 천 개의 붉은 문. 모든 칼에 정령이 깃들고, 결의를 어긴 칼은 사람을 버린다.",
   "Twelve volcanic isles and a thousand red gates. A spirit dwells in every blade, and a blade forsakes whoever breaks their resolve.", "카스미노", "Kasumino"),
  ("karamsar", "karamsar_domes", "카람사르 오아시스 연합", "The Karamsar Oasis League",
   "노래하는 바람탑과 흰 돔. 별의 기하학이 맥을 길로 만들고, 긴 길의 통행세가 오아시스를 먹여 살린다.",
   "Singing wind towers and white domes. Star geometry turns the Maek into roads, and the Long Road's tolls feed the oases.", "미르자반", "Mirzavan"),
  ("eldmark", "eldmark_rainwood", "엘드마르크 왕국", "The Kingdom of Eldmark",
   "비의 숲과 회색 돌성. 성유물이 맥을 담고, 빛나는 문장이 기사들을 묶는다. 대성당 지하에 왕도 보지 못한 조각이 있다.",
   "Rain forest and grey stone castles. Relics hold the Maek and glowing heraldry binds the knights. Under the cathedral lies a shard even the king has not seen.", "로엔가르드", "Loengard"),
  ("jargai", "jargai_steppe", "자르가이 칸국", "The Jargai Khanate",
   "끝없는 풀과 푸른 하늘. 하늘이 곧 맥이다. 조각은 칸의 제단 마차에 실려 초원을 함께 달린다.",
   "Endless grass under a blue sky. The sky itself is the Maek. The shard rides with the khan on an altar wagon across the steppe.", "하늘 호수", "Sky Lake"),
  ("mahadipa", "mahadipa_temple", "마하디파 연합왕국", "The Kingdoms of Mahadipa",
   "계절풍과 정글, 일곱 단의 사원. 청동 바퀴가 바람 없이 돈다. 바퀴는 부서지지 않는다. 다만 돈다.",
   "Monsoon and jungle, a temple of seven tiers. The bronze wheel turns without wind. The wheel does not break; it turns.", "타라푸라", "Tarapura"),
]
for culture, scene, ko, en, tko, ten, cko, cen in CULTURES:
    P(culture, "culture", 10, ko, en, [(scene, tko, ten, cko, cen)], cultures=[culture])

FOLK = [
  ("dolme_deephold", "dolme_hall", "돌메 깊은홀", "The Dolme Deephold",
   "산 밑 깊은홀에 망치 소리가 박자를 맞춘다. 돌메는 약속을 돌에 새기고, 돌이 닳을 때까지 지킨다.",
   "In the deep halls under the mountain, hammers keep the time. The Dolme carve their promises in stone and keep them until the stone wears away."),
  ("solbaram_greatwood", "solbaram_wood", "솔바람 큰숲", "The Solbaram Greatwood",
   "새벽땅의 큰숲, 솔바람의 첫 고향. 노래가 나무를 깨우고, 숲은 친구에게만 길을 낸다.",
   "The great forest of the Dawnlands, first home of the Solbaram. Song wakes the trees, and the forest opens paths only for friends."),
  ("dueok_fireisles", "dueok_isle", "두억 불섬", "The Dueok Fire Isles",
   "화산섬의 씨름판과 술독. 두억은 내기를 사랑하고, 한번 한 거래는 반드시 지킨다.",
   "Wrestling rings and wine jars on the volcanic isles. The Dueok love a wager, and keep every bargain they make."),
  ("haein_tidecourt", "haein_reef", "해인 물궁정", "The Haein Tide Court",
   "암초 아래의 물궁정. 해인은 파도의 노래로 천추가 서기 전의 바다를 기억한다.",
   "The tide court beneath the reefs. The Haein remember, in the songs of the waves, the sea as it was before Heavenspire."),
  ("moraeiri_pack", "moraeiri_dunes", "모래이리 큰무리", "The Moraeiri Great Pack",
   "볕땅의 큰 사막. 사구는 날마다 모양을 바꾸지만 모래이리는 길을 잃지 않는다. 길은 길을 아는 자의 것이다.",
   "The great desert of the Sunlands. The dunes change shape each day, but a Moraeiri never loses the way. A road belongs to whoever knows it."),
  ("yeoubi_markets", "yeoubi_market", "여우비 등불장터", "The Yeoubi Lantern Markets",
   "등불이 걸린 장터마다 여우비가 있다. 장사꾼이고, 첩자이고, 광대다. 해가 난 날의 비는 그들의 혼례다.",
   "Wherever lanterns hang over a market, there are Yeoubi: merchants, spies and players. Rain under a bright sun is their wedding."),
  ("barga_clans", "barga_tundra", "바르가 눈부족", "The Barga Snow Clans",
   "툰드라의 눈보라 속에서도 거인의 노래는 멀리 간다. 바르가가 맺은 의리는 평생이다.",
   "Even through tundra blizzards a giant's song carries far. A bond the Barga make lasts a lifetime."),
  ("garam_thrones", "garam_river", "가람 강왕좌", "The Garam River Thrones",
   "큰 강의 왕좌. 가람은 강이 넘칠 날을 석 달 전에 안다. 강은 서두르지 않지만 늘 바다에 닿는다.",
   "Thrones on the great river. The Garam know three months ahead when the river will flood. The river never hurries, yet always reaches the sea."),
  ("black_sails", "black_sails_sea", "검은 돛", "The Black Sails",
   "육지에는 왕이 많지만 바다에는 하나면 충분하다. 쫓겨난 자들이 검은 돛을 올렸다.",
   "The land has seven kings, but the sea needs only one. The cast-out raised the black sails."),
  ("byeotnuri", "byeotnuri_savanna", "볕누리 왕국", "The Byeotnuri Sun Kingdom",
   "향료바다 건너 볕땅의 사바나. 금과 상아와 큰 강의 왕국이 한울 대륙의 소문을 듣는다.",
   "The savanna of the Sunlands across the Spice Sea: a kingdom of gold, ivory and great rivers that hears the rumours of Hanul."),
  ("hornwind", "hornwind_plain", "뿔바람 부족연맹", "The Hornwind Tribes",
   "바람이 뿔피리처럼 우는 벌판. 부족들은 하나의 하늘 아래 저마다의 울타리를 친다.",
   "Plains where the wind howls like a horn. The tribes each raise their own fence under the one sky."),
  ("misttower", "misttower_peaks", "안개탑 도시연맹", "The Misttower League",
   "새벽땅의 안개 산맥, 옛사람들의 탑이 가장 많은 땅. 도시들은 탑 그늘 아래에서 자랐다.",
   "The misty ranges of the Dawnlands, where the old folk's towers stand thickest. The cities grew in their shadow."),
  ("seorihol", "seorihol_fjord", "서리홀 맹약", "The Frosthall Compact",
   "서리바다 건너 피오르와 긴 밤. 서리홀의 맹약이 얼음 위의 사람들을 하나로 묶는다.",
   "Fjords and long nights beyond the Frost Sea. The Frosthall Compact binds the people of the ice together."),
]
for culture, scene, ko, en, tko, ten in FOLK:
    P(culture, "culture", 10, ko, en, [(scene, tko, ten)], cultures=[culture])

P("hero", "hero", 20, "유랑객", "The drifter", [
  ("road", "그리고 당신. 가문도 깃발도 없이 긴 길 위에 선 한 사람. 이름은 아직 아무도 모른다.",
   "And you: one person on the Long Road, with neither house nor banner. Nobody knows your name yet.", "긴 길", "The Long Road"),
  ("road_inn", "주막에는 소문이 모이고 일거리가 걸린다. 칼 한 자루, 은 몇 닢, 그리고 길. 영웅의 일생은 여기서 시작한다.",
   "Rumours gather in the inns and work is posted on their boards. One sword, a few silver coins, and the road. A hero's life begins here."),
])
