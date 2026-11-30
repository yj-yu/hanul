"""Cultural traditions (문화의 전통): what every people carries from its own past. Each culture keeps two. A tradition
tells where it came from, adds a little to the realm (realm modifiers, kept small for balance), and ties the story to
war: legends of the culture's people hold their towns harder, and a victory carries a general's legend farther."""
from common import TRADITIONS, loc


def T(name, ko, en, tko, ten, cultures, effects=(), legend=0, theme=None, spread=0, fame=0):
    d = {"id": f"core:tradition/{name}", "names": loc(ko, en), "text": loc(tko, ten),
         "cultures": [f"core:culture/{c}" for c in cultures]}
    if effects: d["effects"] = [{"stat": s, "value": v} for s, v in effects]
    if legend: d["legendStrength"] = legend
    if theme: d["legendTheme"] = theme
    if spread: d["victorySpread"] = spread
    if fame: d["victoryFame"] = fame
    TRADITIONS.append(d)


T("jade_annals", "옥첩 사관", "The Jade Annals",
  "천원의 사관은 황제의 잘못까지 옥첩에 새긴다. 기록이 남는 나라의 이야기는 오래 간다.",
  "Cheonwon's annalists carve even an emperor's faults into jade tablets. A realm that keeps its records keeps its tales.",
  ["cheonwon"], [("learning", 1)], legend=6, theme="wisdom")
T("mandate_banners", "천명의 깃발", "Banners of the Mandate",
  "깃발 아래에서 이긴 싸움은 하늘의 뜻이라 노래된다. 천원 장수의 이름은 이길 때마다 한 고을 더 멀리 간다.",
  "A battle won under the banners is sung as heaven's will; a Cheonwon general's name travels a town farther with every victory.",
  ["cheonwon", "byeotnuri"], [("order", 1)], spread=1)
T("mountain_oath", "산의 맹세", "The Mountain Oath",
  "한뫼의 씨족들은 산마루에 돌을 쌓아 맹세한다. 그 돌탑 앞에서 한 이야기는 거짓이 될 수 없다.",
  "Hanmoe's clans swear by stacking stones on the ridges. A tale told before a cairn cannot become a lie.",
  ["hanmoe", "dolme_deephold"], [("rest", 1)], legend=6, theme="lineage")
T("ridge_runners", "능선의 전령", "Ridge Runners",
  "봉우리에서 봉우리로 소식을 나르는 전령들이 있다. 한뫼에서 이긴 싸움은 해 지기 전에 온 산이 안다.",
  "Runners carry news from peak to peak; a Hanmoe victory is known across the mountains before sundown.",
  ["hanmoe", "seorihol"], [("recruits", 5)], spread=1, fame=1)
T("blade_poems", "칼끝의 시", "Poems at the Blade's Edge",
  "아마나기의 무사는 싸우기 전날 밤 죽음의 시를 짓는다. 살아 돌아오면 그 시가 노래가 된다.",
  "An Amanagi warrior writes a death poem the night before battle; if they come back, the poem becomes a song.",
  ["amanagi"], [("rest", 1)], legend=5, theme="valour", fame=2)
T("tide_shrines", "물때의 사당", "Shrines of the Tide",
  "섬마다 물때를 섬기는 사당이 있어, 배가 드나들 때마다 이야기도 드나든다.",
  "Every isle keeps a shrine to the tides, and tales come and go with every ship.",
  ["amanagi", "haein_tidecourt", "black_sails"], [("commerce", 10)], legend=3)
T("caravan_fires", "대상의 모닥불", "Caravan Fires",
  "카람사르의 대상은 밤마다 모닥불 둘레에 앉아 이야기를 판다. 좋은 이야기는 낙타보다 비싸다.",
  "Karamsar's caravans sell stories round their fires at night; a good tale fetches more than a camel.",
  ["karamsar", "moraeiri_pack"], [("income", 5)], legend=6, theme="folk")
T("water_judges", "물의 재판관", "Judges of the Water",
  "오아시스의 물은 재판관이 나눈다. 공정하게 물을 나눈 재판관의 이름은 사막 끝까지 간다.",
  "In the oases, judges share out the water; the name of one who shares it fairly reaches the edge of the desert.",
  ["karamsar", "mahadipa"], [("order", 1)], legend=6, theme="wisdom")
T("hall_of_sagas", "영웅담의 전당", "The Hall of Sagas",
  "엘드마르크의 큰 전당에서는 겨울마다 영웅담을 읊는다. 그 자리에 이름이 오르는 것이 기사의 소원이다.",
  "Every winter Eldmark's great hall hears the sagas recited; to be named there is every knight's wish.",
  ["eldmark", "seorihol"], [("rest", 1)], legend=6, theme="valour")
T("charter_towns", "헌장 도시", "Charter Towns",
  "왕의 헌장을 받은 도시는 스스로 시장과 성벽을 지킨다. 헌장의 문구는 아이들도 외운다.",
  "Towns with a royal charter keep their own markets and walls; even children know the words of the charter.",
  ["eldmark", "misttower"], [("commerce", 10), ("order", 1)])
T("horse_songs", "말의 노래", "Songs of the Horse",
  "자르가이에서는 말이 죽으면 노래를 짓는다. 칸의 전마는 칸보다 더 많은 노래를 남긴다.",
  "In Jargai a song is made when a horse dies; a khan's warhorse leaves more songs than the khan.",
  ["jargai", "hornwind"], [("rest", 1)], legend=5, theme="valour")
T("great_gathering", "큰 모임", "The Great Gathering",
  "풀이 오르는 해마다 부족들이 한자리에 모여 지난 싸움을 이야기한다. 이긴 이의 이름이 모임에서 모임으로 간다.",
  "Each year the grass rises, the tribes gather to tell of the last wars; a victor's name passes from gathering to gathering.",
  ["jargai", "hornwind", "barga_clans"], [("recruits", 5)], spread=1)
T("thousand_temples", "천 개의 사원", "A Thousand Temples",
  "마하디파의 사원마다 벽화가 있어, 왕들의 행적이 그림으로 남는다. 글을 모르는 이도 전설을 읽는다.",
  "Every temple in Mahadipa has its murals, so kings' deeds stay as pictures; even those who cannot read can read a legend.",
  ["mahadipa", "byeotnuri"], [("growth", 1)], legend=6, theme="lineage")
T("sun_festival", "볕맞이 축제", "Festival of the Sun",
  "해가 가장 긴 날, 볕누리는 왕가의 조상을 맞는 축제를 연다. 축제의 노래는 왕가의 내력이다.",
  "On the longest day Byeotnuri welcomes its royal ancestors; the festival songs are the house's history.",
  ["byeotnuri"], [("order", 1)], legend=4, theme="lineage")
T("deep_ledgers", "깊은 장부", "The Deep Ledgers",
  "돌메의 깊은홀에는 천 년 치 장부가 있다. 빚도 원한도 은혜도 한 줄 빠짐없이 적혀 있다.",
  "The Deephold of Dolme keeps a thousand years of ledgers: debts, grudges and kindnesses, not a line missing.",
  ["dolme_deephold"], [("income", 5)])
T("fire_dances", "불춤", "Fire Dances",
  "두억의 족장들은 이긴 밤 화산 앞에서 불춤을 춘다. 불춤 이야기는 바다 건너까지 번진다.",
  "Dueok's chieftains dance before the volcano on a victory night; the tale of the dance spreads across the sea.",
  ["dueok_fireisles", "barga_clans"], [("rest", 1)], spread=1, fame=1)
T("river_courts", "강의 궁정", "River Courts",
  "가람의 왕좌는 강을 따라 옮겨 다닌다. 궁정이 머문 나루마다 그 왕의 이야기가 남는다.",
  "Garam's thrones move along the river; every ferry where a court stayed keeps that king's tale.",
  ["garam_thrones", "haein_tidecourt"], [("food", 10)], legend=5)
T("lantern_tales", "등불 이야기", "Lantern Tales",
  "여우비 장터의 등불 아래에서는 누구나 이야기꾼이다. 이야기 값으로 등불 기름을 낸다.",
  "Under Yeoubi's market lanterns everyone is a storyteller, and a tale pays for the lantern oil.",
  ["yeoubi_markets", "misttower"], [("commerce", 10)], legend=6, theme="folk")
T("greatwood_memory", "큰숲의 기억", "The Greatwood Remembers",
  "솔바람 사람들은 이야기를 나무에 새긴다. 나무가 자라면 이야기도 자란다.",
  "Solbaram's people carve their tales into trees; as the tree grows, so does the tale.",
  ["solbaram_greatwood", "untamed"], [("growth", 1)], legend=5)
T("pack_howl", "무리의 울음", "The Pack's Howl",
  "모래이리 큰무리는 사냥이 끝나면 다 함께 운다. 그 울음에는 사냥한 이의 이름이 들어 있다.",
  "When a hunt ends the Moraeiri Great Pack howls together, and the howl carries the hunter's name.",
  ["moraeiri_pack", "untamed"], [("recruits", 5)], fame=2)
T("black_flag_ballads", "검은 깃발의 노래", "Black Flag Ballads",
  "검은 돛의 뱃사람들은 약탈한 배마다 노래 한 곡을 남긴다. 항구 술집은 그 노래로 먹고산다.",
  "The Black Sails leave a ballad for every ship they take, and harbour taverns live on those songs.",
  ["black_sails"], [("income", 5)], spread=1, fame=1)
T("frost_vows", "서리 맹약", "The Frost Vows",
  "서리홀의 맹약은 얼음 위에서 맺는다. 얼음이 녹기 전에 깬 맹약은 없다고 한다.",
  "Frosthall's compacts are sworn on the ice, and they say none was ever broken before the thaw.",
  ["seorihol", "barga_clans"], [("order", 1)], legend=4, theme="lineage")
T("tower_scribes", "탑의 필사가", "The Tower Scribes",
  "안개탑의 필사가들은 도시마다 일어난 일을 베껴 서로 나눈다. 탑에서 탑으로, 이야기는 안개보다 빠르다.",
  "Misttower's scribes copy each city's doings and trade them; from tower to tower, tales move faster than the mist.",
  ["misttower"], [("learning", 1)], legend=4)
T("tide_court_heralds", "물궁정의 전령", "Heralds of the Tide Court",
  "해인 물궁정의 전령은 물고기 등에 소식을 싣는다고 한다. 바다에서 이긴 싸움은 썰물보다 먼저 닿는다.",
  "The Tide Court's heralds ride on the backs of fish, they say; news of a sea victory arrives before the ebb.",
  ["haein_tidecourt", "dueok_fireisles", "garam_thrones"], [("rest", 1)], spread=1)
T("untamed_fires", "주인 없는 땅의 화톳불", "Fires of the Untamed",
  "주인 없는 땅에서는 누구의 이야기든 화톳불 곁에서 들어 준다. 이름 없는 이가 이름을 얻는 곳이다.",
  "In the Untamed Lands anyone's tale is heard by the fire; it is where the nameless get a name.",
  ["untamed"], legend=4, theme="folk")
