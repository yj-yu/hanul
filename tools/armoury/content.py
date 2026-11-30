#!/usr/bin/env python3
"""Write the armoury's weapons (content/<pack>/items) and the great beasts that guard the finest of them
(content/<pack>/monsters).

Every weapon and beast is named exactly as its painted piece in client/assets/icons/armoury.json and
client/assets/bestiary/monsters.json (cut by tools/artsheets), so the client finds its picture by name.
Tier 1 and 2 weapons join the world's draws (loot, vaults, a wanderer's pack, a house's arms); tier 3 ones are
trophies only, carried home by whoever slays the beast that keeps them.

    python3 tools/armoury/content.py --content content
"""
import argparse
import json
import os

C = lambda name: f"core:culture/{name}"

# id, tier, culture or None, ko, en, ko text, en text, stats
# stats: atk (attackPercent), spd (speedPercent), dfn (defense), hp (hpPercent), and ability points.
WEAPONS = [
    # ---- tier 1: plain wares, found anywhere or made by a culture's smiths
    ("sword_iron", 1, None, "무쇠 검", "Iron Sword", "대장간마다 걸려 있는 곧은 검. 흔하지만 믿을 만하다.", "A straight blade hanging in every smithy; common, and to be trusted.", dict(atk=5)),
    ("spear_iron", 1, None, "무쇠 창", "Iron Spear", "물푸레 자루에 무쇠 날을 박은 창. 줄을 선 병사의 벗.", "An iron head on an ash shaft; the friend of a soldier in the line.", dict(atk=4, dfn=1)),
    ("halberd_iron", 1, C("eldmark"), "무쇠 도끼창", "Iron Halberd", "엘드마르크 성벽 수비대가 드는 도끼창. 말 탄 자를 끌어내린다.", "The halberd of Eldmark's wall wardens; it drags riders from the saddle.", dict(atk=6, spd=-5, dfn=1)),
    ("trident_iron", 1, C("amanagi"), "무쇠 삼지창", "Iron Trident", "아마나기 어부들이 작살 대신 들고 나서는 삼지창.", "The trident Amanagi fishers carry when the harpoon will not do.", dict(atk=5, dfn=1)),
    ("axe_iron", 1, C("hanmoe"), "무쇠 도끼", "Iron Axe", "한뫼 나무꾼의 도끼. 전쟁이 나면 날을 한 번 더 간다.", "A Hanmoe woodcutter's axe; when war comes, the edge gets one more pass on the stone.", dict(atk=6, spd=-3)),
    ("crossbow_light", 1, C("cheonwon"), "가벼운 쇠뇌", "Light Crossbow", "천원 성벽에서 쓰는 쇠뇌. 활을 배우지 못한 이도 쏠 수 있다.", "A crossbow from Cheonwon's walls; even one who never learned the bow can shoot it.", dict(atk=5)),
    ("hammer_war", 1, None, "전쟁 망치", "War Hammer", "투구째로 머리를 울리는 묵직한 망치.", "A heavy hammer that rings a head inside its helmet.", dict(atk=7, spd=-6)),
    ("mace_spiked", 1, None, "가시 철퇴", "Spiked Mace", "쇠못을 박은 철퇴. 갑옷을 입은 적에게 칼보다 낫다.", "A mace studded with iron nails; better than a blade against armour.", dict(atk=6, spd=-4)),
    ("flail_iron", 1, C("karamsar"), "쇠사슬 도리깨", "Iron Flail", "카람사르 낙타병의 도리깨. 방패 너머로 휘어 들어간다.", "The flail of Karamsar's camel riders; it curls over a shield's rim.", dict(atk=6, spd=-3)),
    ("sickle_hook", 1, None, "갈고리 낫", "Hook Sickle", "들판의 낫을 벼려 만든 무기. 백성의 난에 늘 먼저 든다.", "A field sickle beaten into a weapon; the first thing raised in every peasant rising.", dict(atk=4, spd=3)),
    ("claws_iron", 1, C("jargai"), "쇠 손톱", "Iron Claws", "자르가이 씨름꾼이 주먹에 끼우는 쇠 손톱.", "Iron claws a Jargai wrestler slips over the fist.", dict(atk=4, spd=6)),
    ("darts_bundle", 1, None, "던지는 표창 묶음", "Bundle of Darts", "소매 속에 감춰 두는 표창 한 묶음.", "A bundle of darts kept up the sleeve.", dict(atk=3, spd=8)),
    ("kunai_three", 1, C("amanagi"), "세 갈래 비수", "Three Throwing Knives", "아마나기 밤일꾼들이 지니는 던지는 칼 세 자루.", "Three throwing knives carried by Amanagi's night workers.", dict(atk=3, spd=8, charm=-1)),
    ("whip_leather", 1, C("jargai"), "가죽 채찍", "Leather Whip", "말몰이 채찍을 길게 땋은 것. 사람에게도 쓴다.", "A herder's whip braided long; used on men as well.", dict(atk=3, spd=5, command=1)),
    ("staff_willow", 1, None, "버들 지팡이", "Willow Staff", "떠돌이 수행자의 지팡이. 길에서 개도 쫓고 도적도 쫓는다.", "A wandering ascetic's staff; it sees off dogs and robbers alike.", dict(atk=3, dfn=1, wisdom=1)),
    # ---- tier 2: fine work of a culture's masters
    ("sword_azure", 2, C("cheonwon"), "청강검", "Azure Steel Sword", "푸른빛이 도는 천원의 명검. 칼집에서 나올 때 물소리가 난다고 한다.", "A blue-sheened Cheonwon blade; they say it leaves the scabbard with the sound of water.", dict(atk=10, valour=2)),
    ("sword_jade", 2, C("cheonwon"), "옥장식 검", "Jade-Hilted Sword", "옥으로 손잡이를 감은 문관의 검. 베기보다 위엄을 세운다.", "A scholar-official's sword with a jade grip; it lends dignity more than edge.", dict(atk=7, charm=2, governance=1)),
    ("sword_blossom", 2, C("amanagi"), "벚꽃 검", "Blossom Sword", "칼날에 꽃잎 무늬가 번진 아마나기의 검.", "An Amanagi sword whose steel blooms with a petal pattern.", dict(atk=10, spd=3, valour=1)),
    ("sword_gilt", 2, C("mahadipa"), "금박 검", "Gilt Sword", "마하디파 왕궁 근위대의 금박 입힌 검.", "The gilded sword of Mahadipa's palace guard.", dict(atk=9, charm=2)),
    ("sword_amber", 2, C("karamsar"), "호박 자루 검", "Amber-Pommel Sword", "자루 끝에 호박을 박은 카람사르 대상의 검. 길잃은 이를 오아시스로 이끈다고 믿는다.", "A Karamsar caravan sword with amber in its pommel, believed to lead the lost to water.", dict(atk=9, spd=3, wisdom=1)),
    ("dao_gilt", 2, C("cheonwon"), "금장 대도", "Gilt Broadsword", "천원 장수가 행렬 앞에서 드는 금장식 대도.", "The gilded broadsword a Cheonwon general bears at the head of a march.", dict(atk=11, command=1)),
    ("dao_jade", 2, C("cheonwon"), "비취 대도", "Jade Broadsword", "비취 고리를 단 대도. 휘두르면 고리가 서로 부딪혀 운다.", "A broadsword hung with jade rings that chime against each other as it swings.", dict(atk=10, valour=2)),
    ("dao_blossom", 2, C("amanagi"), "꽃무늬 외날도", "Blossom Saber", "아마나기 무사의 외날도. 꽃이 지듯 단숨에 벤다.", "An Amanagi warrior's single-edged blade; it cuts the way a blossom falls, all at once.", dict(atk=11, spd=4)),
    ("dao_wave", 2, C("amanagi"), "물결 대도", "Wave Broadsword", "날에 물결무늬가 흐르는 해안 무사의 대도.", "A coast warrior's broadsword with waves running down its steel.", dict(atk=10, spd=3, valour=1)),
    ("dao_long", 2, C("hanmoe"), "한뫼 장도", "Hanmoe Long Saber", "한뫼 산사람들이 두 손으로 쥐는 긴 칼.", "The long saber Hanmoe's hill folk grip with both hands.", dict(atk=13, spd=-3, valour=1)),
    ("spear_azure", 2, C("hanmoe"), "청날 창", "Azure Spear", "한뫼 기병대장이 드는 푸른 날의 창.", "A blue-headed spear carried by Hanmoe's cavalry captains.", dict(atk=10, dfn=1, command=1)),
    ("spear_gilt", 2, C("mahadipa"), "금장 창", "Gilt Spear", "코끼리 등에서 내려 찌르는 마하디파의 금장 창.", "Mahadipa's gilded spear, thrust down from an elephant's back.", dict(atk=10, dfn=1, charm=1)),
    ("trident_sea", 2, C("amanagi"), "바다 삼지창", "Sea Trident", "산호를 감은 삼지창. 바닷사람들은 이것으로 파도를 가른다고 한다.", "A trident wound with coral; sea folk say it parts the waves.", dict(atk=10, dfn=2)),
    ("axe_gilt", 2, C("eldmark"), "금장 도끼", "Gilt Axe", "엘드마르크 백작이 사냥에서 드는 금장 도끼.", "The gilded axe an Eldmark count carries to the hunt.", dict(atk=12, spd=-3, charm=1)),
    ("axe_jade", 2, C("hanmoe"), "옥도끼", "Jade Axe", "옥돌을 갈아 만든 의식용 도끼. 실제로도 잘 든다.", "A ceremonial axe ground from jadestone; it cuts in earnest too.", dict(atk=11, valour=1, wisdom=1)),
    ("axe_taiji", 2, C("cheonwon"), "음양 도끼", "Yin-Yang Axe", "음양을 새긴 양날 도끼. 무관들이 수련에 쓴다.", "A double axe carved with yin and yang; officers train with it.", dict(atk=11, valour=2)),
    ("bow_blossom", 2, C("amanagi"), "꽃 활", "Blossom Bow", "옻칠에 꽃을 그린 아마나기의 긴 활.", "A long Amanagi bow lacquered and painted with blossoms.", dict(atk=9, spd=4)),
    ("bow_tusk", 2, C("mahadipa"), "상아 활", "Tusk Bow", "상아로 양끝을 댄 마하디파의 합성궁.", "A Mahadipa composite bow tipped with ivory.", dict(atk=10, spd=3)),
    ("crossbow_repeating", 2, C("cheonwon"), "연노", "Repeating Crossbow", "한 번 당겨 열 발을 쏘는 천원의 연발 쇠뇌.", "Cheonwon's repeating crossbow: one draw, ten bolts.", dict(atk=11, spd=-3, command=1)),
    ("mace_lotus", 2, C("mahadipa"), "연꽃 철퇴", "Lotus Mace", "연꽃 봉오리 모양의 철퇴. 사원 수호자의 무기.", "A mace shaped like a lotus bud; the weapon of temple guardians.", dict(atk=11, spd=-3, wisdom=1)),
    ("chakram_steel", 2, C("mahadipa"), "강철 원반날", "Steel War Ring", "던지면 돌아오는 칼날 고리. 마하디파 궁수들이 쓴다.", "A bladed ring that flies out and comes back; Mahadipa's archers use it.", dict(atk=9, spd=6)),
    ("sickle_chain", 2, C("amanagi"), "사슬낫", "Chain Sickle", "낫에 쇠사슬과 추를 단 무기. 다루기 어렵지만 무섭다.", "A sickle on a weighted chain; hard to master, terrible when mastered.", dict(atk=10, spd=5, valour=1)),
    ("staff_moonstone", 2, C("eldmark"), "월장석 지팡이", "Moonstone Staff", "꼭대기에 월장석을 박은 엘드마르크 학자의 지팡이.", "An Eldmark scholar's staff crowned with a moonstone.", dict(atk=5, wisdom=3)),
    ("staff_spirit", 2, None, "신령 지팡이", "Spirit Staff", "무당이 굿판에서 짚는 지팡이. 방울이 저절로 울 때가 있다.", "A shaman's staff for the rite; its bells sometimes ring on their own.", dict(atk=4, wisdom=2, charm=2)),
    ("staff_gilt", 2, C("karamsar"), "금장 홀장", "Gilt Rod", "카람사르 대상단장의 금장 홀장. 사막에서 이것을 보면 길을 비킨다.", "The gilded rod of a Karamsar caravan master; in the desert, men step aside for it.", dict(atk=5, command=2, governance=1)),
    ("fan_war", 2, C("cheonwon"), "전쟁 부채", "War Fan", "쇠살로 짠 군사의 부채. 펴면 지휘하고 접으면 친다.", "A strategist's fan with iron ribs: open it to command, fold it to strike.", dict(atk=5, command=2, wisdom=1)),
    ("talisman_sword", 2, None, "부적 검", "Talisman Sword", "부적을 겹겹이 감은 퇴마사의 검. 귀신도 베인다고 한다.", "An exorcist's sword wrapped in talismans; they say it cuts ghosts.", dict(atk=8, wisdom=2)),
    ("quiver_gilt", 2, C("jargai"), "금장 화살통", "Gilt Quiver", "자르가이 칸의 활잡이가 차는 금장 화살통. 화살이 마르지 않는다.", "The gilded quiver of a Jargai khan's bowmen; it never seems to run dry.", dict(atk=6, spd=5)),
    ("ruyi_jade", 2, C("cheonwon"), "옥 여의", "Jade Ruyi", "뜻대로 되라는 옥 여의. 조정에서 들면 말에 무게가 실린다.", "A jade ruyi, 'as you wish'; held at court, it lends weight to every word.", dict(charm=3, governance=2)),
    ("bell_temple", 2, None, "사원 방울", "Temple Bell", "사원에서 내린 놋방울. 흔들면 마음이 가라앉는다.", "A bronze bell given by a temple; shaken, it stills the heart.", dict(wisdom=2, charm=1, hp=5)),
    # ---- tier 3: trophies only, kept by the great beasts below
    ("sword_moon", 3, None, "달그림자 검", "Moonshadow Sword", "구미호의 굴에서 나온 검. 달빛 아래서만 날이 보인다.", "A sword out of the nine-tailed fox's den; its edge shows only by moonlight.", dict(atk=15, spd=5, charm=2)),
    ("dao_flame", 3, None, "화염 대도", "Flame Broadsword", "마장의 손에서 떨어진 대도. 아직도 손잡이가 뜨겁다.", "The broadsword that fell from the demon general's hand; its grip is still warm.", dict(atk=17, valour=3)),
    ("dao_shadow", 3, None, "그림자 대도", "Shadow Broadsword", "해골 왕의 무덤에서 나온 칼. 해가 져야 무게가 느껴진다.", "A blade from the lich's tomb; only after sundown can you feel its weight.", dict(atk=15, spd=4, valour=2)),
    ("bow_dragon", 3, None, "용뿔 활", "Dragonhorn Bow", "비룡의 뿔로 깎은 활. 활시위가 천둥처럼 운다.", "A bow carved from a wyvern's horn; its string sounds like thunder.", dict(atk=15, spd=6)),
    ("blade_ember", 3, None, "잉걸불 검", "Ember Blade", "불용의 둥지에서 식지 않은 채 나온 검.", "A blade taken from the fire dragon's nest, never quite cooled.", dict(atk=18, valour=3)),
    ("spear_glacier", 3, None, "빙하 창", "Glacier Spear", "설인의 동굴 얼음에 박혀 있던 창. 찔린 상처가 얼어붙는다.", "A spear found frozen in the yeti's cave; wounds it makes freeze shut.", dict(atk=15, dfn=2, valour=2)),
    ("hammer_thunder", 3, None, "벼락 망치", "Thunder Hammer", "뇌조가 떨어뜨린 벼락을 두들겨 만들었다는 망치.", "A hammer said to be beaten from a thunderbolt the thunderbird let fall.", dict(atk=18, spd=-4, valour=3)),
    ("glaive_dragon", 3, None, "해룡 언월도", "Sea Dragon Glaive", "바다용의 비늘을 날에 입힌 언월도.", "A crescent glaive edged with the scales of the sea dragon.", dict(atk=16, dfn=2, command=2)),
    ("staff_sun", 3, None, "태양 지팡이", "Sun Staff", "불새의 깃이 감긴 지팡이. 밤에도 따뜻한 빛이 난다.", "A staff bound with a firebird's feather; it glows warm even at night.", dict(atk=8, wisdom=4, charm=2)),
]

# id, ko, en, ko text, en text, terrains, might, ravage, bounty, fame, days, trophy
BEASTS = [
    ("bear_moon", "반달곰 대왕", "Moon Bear King", "가슴에 흰 반달을 단 집채만 한 곰. 벌통과 소를 가리지 않는다.", "A bear as big as a house with a white crescent on its chest; it takes hives and cattle alike.", ["forest", "hills", "mountain"], 60, 3, 65, 8, 80, None),
    ("fox_ninetail", "구미호", "Nine-Tailed Fox", "사람으로 둔갑해 마을에 섞여 사는 여우. 사라지는 사람이 늘어난다.", "A fox that takes human shape and lives among the villagers; people keep going missing.", ["forest", "hills", "plain"], 70, 2, 90, 12, 90, "core:item/sword_moon"),
    ("bone_drake", "해골 비룡", "Bone Drake", "옛 싸움터에서 뼈만 남은 채 일어난 비룡.", "A drake risen from an old battlefield with nothing left but bone.", ["hills", "steppe", "desert"], 85, 3, 95, 12, 100, None),
    ("kappa_elder", "늙은 물갓파", "Elder Kappa", "강가 마을의 아이와 소를 물속으로 끌어들이는 늙은 물요괴.", "An old river imp that drags children and cattle under the water.", ["river", "coast"], 55, 2, 60, 7, 80, None),
    ("toad_giant", "두꺼비 대왕", "Great Toad", "논 한 마지기를 깔고 앉은 두꺼비. 밤마다 우는 소리에 사람이 잠을 못 이룬다.", "A toad the size of a rice paddy; its croaking keeps the whole valley awake.", ["river", "jungle", "plain"], 50, 3, 55, 6, 70, None),
    ("crab_elder", "늙은 왕게", "Elder Crab", "갯바위만 한 게. 배를 뒤집고 어장을 망친다.", "A crab the size of a reef rock that overturns boats and spoils the fishing grounds.", ["coast"], 60, 2, 65, 7, 80, None),
    ("worm_elder", "늙은 모래 벌레", "Elder Sandworm", "모래 벌레들의 어미. 대상이 통째로 사라진다.", "The mother of the sandworms; whole caravans vanish.", ["desert"], 95, 4, 110, 14, 110, None),
    ("mummy_king", "미라 왕", "Mummy King", "모래에 묻힌 옛 왕이 깨어나 자기 땅을 돌려 달라 한다.", "An ancient king woken under the sand, demanding his lands back.", ["desert"], 80, 2, 100, 12, 100, None),
    ("djinn_sand", "모래 정령", "Sand Djinn", "모래바람 속에 사는 정령. 소원 셋 대신 우물 셋을 마르게 한다.", "A spirit of the sandstorm; instead of three wishes, it dries three wells.", ["desert", "steppe"], 70, 4, 85, 10, 90, None),
    ("drake_sand", "사막 비룡", "Desert Drake", "바위산 그늘에 둥지를 튼 비룡. 낙타를 통째로 채 간다.", "A drake nesting in the shade of the rock hills that carries off whole camels.", ["desert", "hills"], 75, 3, 85, 10, 90, None),
    ("thunderbird", "뇌조", "Thunderbird", "날개를 치면 벼락이 떨어지는 큰 새. 봉우리마다 불이 난다.", "A great bird whose wingbeats bring down lightning; every peak catches fire.", ["mountain", "hills"], 85, 3, 100, 13, 100, "core:item/hammer_thunder"),
    ("firebird", "불새", "Firebird", "깃털마다 불꽃이 이는 새. 지나간 자리의 곡식이 탄다.", "A bird with a flame on every feather; crops burn wherever it passes.", ["plain", "steppe", "jungle"], 80, 5, 95, 12, 90, "core:item/staff_sun"),
    ("golem_moss", "이끼 거인", "Moss Golem", "옛 성터의 돌이 이끼와 함께 일어나 걷는다.", "The stones of an old fort have risen with their moss and walk.", ["forest", "jungle", "hills"], 75, 1, 75, 9, 110, None),
    ("yeti", "설인", "Yeti", "눈 덮인 고개에 사는 털북숭이 거인. 고개를 넘는 이가 돌아오지 않는다.", "A shaggy giant of the snowy passes; those who cross do not come back.", ["mountain"], 70, 2, 80, 10, 90, "core:item/spear_glacier"),
    ("griffin", "그리핀", "Griffin", "사자의 몸에 매의 날개를 단 짐승. 말 떼를 노린다.", "A lion with a hawk's wings that hunts the horse herds.", ["steppe", "hills", "mountain"], 75, 3, 85, 10, 90, None),
    ("wyvern", "비룡", "Wyvern", "독 꼬리를 가진 비룡. 양 떼가 하룻밤에 사라진다.", "A wyvern with a venomous tail; a flock of sheep is gone in a night.", ["hills", "mountain", "forest"], 85, 3, 100, 12, 100, "core:item/bow_dragon"),
    ("treant", "고목 거인", "Treant", "천 년 묵은 나무가 도끼질에 화가 나 걸어 나왔다.", "A thousand-year tree, angered by the axe, has walked out of the wood.", ["forest", "jungle"], 70, 1, 70, 9, 110, None),
    ("dragon_fire", "불용", "Fire Dragon", "화산에서 내려온 용. 성 하나가 하룻밤에 탄다.", "A dragon come down from the volcano; a castle burns in a single night.", ["mountain", "hills", "desert"], 140, 6, 220, 25, 120, "core:item/blade_ember"),
    ("dragon_sea", "해룡", "Sea Dragon", "폭풍을 몰고 오는 바다의 용. 항구마다 배가 묶인다.", "A dragon of the sea that brings the storms; every harbour keeps its ships tied up.", ["coast"], 130, 5, 200, 22, 120, "core:item/glaive_dragon"),
    ("ogre_lord", "식인 거인", "Ogre Lord", "산채를 차린 식인 거인. 고을에 공물을 요구한다.", "A man-eating giant who has built a hill fort and demands tribute of the county.", ["hills", "forest", "mountain"], 90, 4, 110, 13, 100, None),
    ("demon_general", "마장", "Demon General", "지옥문이 열린 자리에서 나온 장수. 홀로 한 군대를 상대한다.", "A general stepped out of a broken hell-gate; alone, it stands against an army.", ["plain", "steppe", "hills"], 150, 5, 240, 28, 120, "core:item/dao_flame"),
    ("kraken", "크라켄", "Kraken", "섬만 한 바다 괴물. 다리 하나가 돛대보다 길다.", "A sea monster the size of an island, each arm longer than a mast.", ["coast"], 120, 4, 180, 20, 110, None),
    ("hound_threeheads", "머리 셋 개", "Three-Headed Hound", "저승 문을 지키다 풀려난 개. 세 머리가 번갈아 잔다.", "A hound loosed from guarding the gate of the dead; its three heads sleep in turns.", ["plain", "hills", "forest"], 85, 3, 95, 12, 90, None),
    ("lich", "해골 왕", "Lich", "죽지 않으려다 죽음보다 나쁜 것이 된 옛 술사. 무덤의 죽은 자를 부린다.", "An old sorcerer who refused to die and became something worse; the dead of the barrows obey it.", ["hills", "forest", "steppe"], 110, 3, 160, 18, 110, "core:item/dao_shadow"),
]

ABILITIES = ("valour", "wisdom", "command", "governance", "charm")


def item(entry):
    name, tier, culture, ko, en, kot, ent, stats = entry
    slot = "weapon"
    if name in ("ruyi_jade", "bell_temple"):
        slot = "trinket"
    value = {1: 40, 2: 160, 3: 900}[tier] + 10 * stats.get("atk", 0)
    data = {
        "id": f"core:item/{name}",
        "names": {"ko": ko, "en": en},
        "description": {"ko": kot, "en": ent},
        "slot": slot,
        "tier": tier,
    }
    if culture:
        data["culture"] = culture
    abilities = {a: stats[a] for a in ABILITIES if stats.get(a)}
    if abilities:
        data["abilities"] = abilities
    if stats.get("hp"):
        data["hpPercent"] = stats["hp"]
    if stats.get("atk"):
        data["attackPercent"] = stats["atk"]
    if stats.get("dfn"):
        data["defense"] = stats["dfn"]
    if stats.get("spd"):
        data["speedPercent"] = stats["spd"]
    data["value"] = value
    if tier >= 3:
        data["unique"] = True
    return data


def beast(entry):
    name, ko, en, kot, ent, terrains, might, ravage, bounty, fame, days, trophy = entry
    data = {
        "id": f"core:monster/{name}",
        "names": {"ko": ko, "en": en},
        "description": {"ko": kot, "en": ent},
        "terrains": terrains,
        "might": might,
        "ravage": ravage,
        "bounty": bounty,
        "fame": fame,
    }
    if trophy:
        data["trophy"] = trophy
    data["days"] = days
    return data


def write(path, data):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8") as f:
        json.dump(data, f, ensure_ascii=False, indent=2)
        f.write("\n")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--content", default="content")
    args = parser.parse_args()
    core = os.path.join(args.content, "core")
    trophies = {b[11] for b in BEASTS if b[11]}
    for entry in WEAPONS:
        if entry[1] >= 3:
            assert f"core:item/{entry[0]}" in trophies, f"tier 3 weapon {entry[0]} must be some beast's trophy"
        write(os.path.join(core, "items", entry[0] + ".json"), item(entry))
    for entry in BEASTS:
        write(os.path.join(core, "monsters", entry[0] + ".json"), beast(entry))
    print(f"armoury: {len(WEAPONS)} weapons, {len(BEASTS)} beasts")


if __name__ == "__main__":
    main()
