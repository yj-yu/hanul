"""Companion stories told in chapters: the second (and some third) chapter of every hand-written story, and a second
first chapter for every background, each with its own sequel. A chapter is told only after the one it follows was
seen through with the same hero."""
from common import STORIES, loc, cid


# The painted scene each background's stories open on.
SCENE = {"border_guard": "gate_rain", "deserter": "duel_dusk", "fallen_noble": "throne_hall", "herbalist": "snow_hut",
         "hunter": "moon_pass", "old_sellsword": "gathering_fire", "peddler": "lantern_market", "ruined_clerk": "throne_hall",
         "street_performer": "lantern_market", "wandering_scholar": "inn_lamp"}


def S(name, ko, en, tko, ten, ability, difficulty, cost, bg=None, follows=None, loyalty=20, growth=3, fame=3, refusal=30, stress=8):
    d = {"id": f"core:story/{name}", "names": loc(ko, en), "text": loc(tko, ten)}
    if follows: d["follows"] = f"core:story/{follows}"
    if bg: d["backgrounds"] = [cid("background", bg)]
    d["scene"] = SCENE.get(bg or "", "inn_lamp")
    d.update({"ability": ability, "difficulty": difficulty, "cost": cost, "loyalty": loyalty, "growth": growth,
              "fame": fame, "refusal": refusal})
    if stress != 8: d["failStress"] = stress
    STORIES.append(d)


# ---------------------------------------------------------------- second and third chapters of the old stories

S("border_guard_lost_post_2", "무덤 앞의 이름", "Names at the Graves",
  "되찾은 초소의 무덤 가운데 하나에 이름이 없다. 그날 성문을 열어 준 배신자가 묻힌 자리라는 말이 돈다. 누가 그를 거기 묻었는지 알아내고 싶다.",
  "One grave at the retaken post bears no name. They say the traitor who opened the gate that day lies there. They want to know who buried him among the loyal dead.",
  "wisdom", 80, 10, bg="border_guard", follows="border_guard_lost_post")
S("border_guard_lost_post_3", "마지막 봉화", "The Last Beacon",
  "배신자를 묻은 이는 다름 아닌 옛 초소장이었다. 그는 아직 살아서 국경 너머 봉화대를 지킨다. 봉화가 오르기 전에 그를 만나 진실을 듣겠다.",
  "The one who buried the traitor was the old post captain himself, alive and keeping a beacon tower across the border. They mean to reach him before the beacon is lit and hear the truth.",
  "valour", 92, 20, bg="border_guard", follows="border_guard_lost_post_2", loyalty=26, growth=4, fame=6)

S("clerk_false_ledger_2", "장부를 꾸민 손", "The Hand That Forged It",
  "진짜 장부에는 꾸민 자의 필체가 남아 있었다. 그 필체는 지금 고을 원님의 서기로 일하는 옛 동문의 것이다. 관아 앞에서 그와 맞서고 싶다.",
  "The true ledger kept the forger's hand, and the hand belongs to an old classmate who now clerks for the district magistrate. They want to face him before the hall.",
  "charm", 78, 15, bg="ruined_clerk", follows="clerk_false_ledger")
S("clerk_false_ledger_3", "윗선의 도장", "The Seal Above",
  "옛 동문은 무릎을 꿇고 털어놓았다. 거짓 장부에 찍힌 도장은 그보다 훨씬 윗사람의 것이라고. 이제 벗을 누명은 자기 것만이 아니다.",
  "The classmate broke and confessed: the seal on the forged ledger belongs to someone far above him. The name to be cleared is no longer only their own.",
  "governance", 90, 40, bg="ruined_clerk", follows="clerk_false_ledger_2", loyalty=26, growth=4, fame=7)

S("deserter_old_captain_2", "대장의 딸", "The Captain's Daughter",
  "끝을 본 줄 알았던 대장에게 딸이 있었다. 아버지를 꺾은 자를 찾아 길을 나섰다고 한다. 칼을 섞기 전에 그날 군영에서 무슨 일이 있었는지 들려주고 싶다.",
  "The captain they thought finished had a daughter, now on the road to find whoever brought her father down. Before steel meets steel they want to tell her what happened in the camp that day.",
  "charm", 76, 0, bg="deserter", follows="deserter_old_captain")

S("fallen_noble_house_seal_2", "인장이 연 금고", "What the Seal Unlocks",
  "되찾은 인장을 찍어야만 열리는 가문의 금고가 옛 저택 지하에 있다. 저택은 지금 새 주인이 산다. 밤에 몰래 들어가야 할지, 정면으로 청해야 할지.",
  "The house vault beneath the old mansion opens only to the recovered seal. A new master lives there now. Do they slip in by night, or ask at the front gate?",
  "wisdom", 74, 20, bg="fallen_noble", follows="fallen_noble_house_seal")
S("fallen_noble_house_seal_3", "금고 속 편지", "The Letter in the Vault",
  "금고에는 은 대신 편지 한 통이 있었다. 가문을 무너뜨린 것은 남이 아니라 집안 사람이었다는 고백이다. 그 사람은 아직 궁정에 있다.",
  "Instead of silver the vault held one letter, a confession that the house fell to one of its own, not to strangers. That kinsman still sits at court.",
  "charm", 88, 60, bg="fallen_noble", follows="fallen_noble_house_seal_2", loyalty=26, growth=4, fame=7)

S("herbalist_sister_2", "누이의 처방", "The Sister's Remedy",
  "찾아낸 누이는 돌림병을 이겨 낸 처방을 알고 있었다. 그런데 그 처방을 비싸게 팔려는 약방이 누이를 붙잡아 두었다. 처방을 세상에 풀어 주고 싶다.",
  "The sister they found knows the remedy that beat the plague, and an apothecary who means to sell it dear keeps her close. They want the remedy given to everyone.",
  "governance", 72, 30, bg="herbalist", follows="herbalist_sister")

S("hunter_white_stag_2", "흰 사슴의 숲지기", "The Stag's Warden",
  "흰 사슴을 쫓던 밤, 숲 속에서 사슴을 지키는 노인을 만났다. 아버지도 그를 만났다고 한다. 활을 꺾을지, 맹세를 지킬지 노인에게 답을 들으러 가겠다.",
  "The night of the hunt they met an old man who guards the white stag, and their father met him too. They will go back to him to learn whether to break the bow or keep the oath.",
  "wisdom", 76, 5, bg="hunter", follows="hunter_white_stag")

S("lost_child_letter_2", "다 자란 아이", "The Child Grown",
  "그 아이는 다 자라서 남의 성을 쓰고 산다. 편지는 받아 주었지만 아직 아버지라 부르지 못한다. 이번 명절에 한 번 더 찾아가고 싶다.",
  "The child has grown and lives under another family's name. The letter was taken, but not the word for parent. They want to visit once more at the festival.",
  "charm", 62, 25, follows="lost_child_letter")

S("old_vendetta_2", "원수의 아들", "The Enemy's Son",
  "원수와 결판을 낸 뒤, 그의 아들이 같은 원한을 품고 마을을 떠났다는 소식이 왔다. 이 원한이 또 한 대를 내려가기 전에 끊고 싶다.",
  "After the reckoning, word came that the enemy's son left home carrying the same grudge. They want to cut the feud before it passes down one more generation.",
  "charm", 78, 0, follows="old_vendetta")
S("old_vendetta_3", "불탄 마을의 종", "The Bell of the Burned Village",
  "원한을 끊고 나니 불탄 마을 터에 다시 종을 걸고 싶어졌다. 아들도 거들겠다고 했다. 종을 부을 쇠와 장인을 구해야 한다.",
  "With the feud ended, they want to hang a bell again where the village burned, and the son offered to help. They need bronze and a founder to cast it.",
  "governance", 70, 50, follows="old_vendetta_2", loyalty=24, fame=6)

S("peddler_debt_2", "빚문서의 진짜 주인", "Who Holds the Note",
  "빚은 갚았는데 사채업자가 빚문서를 내주지 않는다. 문서를 쥔 자는 따로 있고, 그는 장터 상인들 절반의 빚문서를 모아 두었다고 한다.",
  "The debt is paid, yet the lender will not hand back the note. Someone else holds it, and he is said to hold the notes of half the market's traders.",
  "wisdom", 74, 20, bg="peddler", follows="peddler_debt")
S("peddler_debt_3", "빚문서를 태우는 밤", "The Night the Notes Burn",
  "빚문서를 모은 자의 창고를 찾았다. 그날 밤 문서를 모두 태우면 장터가 숨을 쉰다. 다만 그 뒤에 올 앙갚음을 함께 막아 주어야 한다.",
  "They found the warehouse of the man who hoards the notes. Burn them all one night and the market can breathe, but someone must stand with them against what comes after.",
  "valour", 86, 10, bg="peddler", follows="peddler_debt_2", loyalty=26, growth=4, fame=7)

S("performer_rival_troupe_2", "극단의 마지막 대본", "The Troupe's Last Script",
  "되찾은 극단의 짐 속에서 스승이 끝내 올리지 못한 대본을 찾았다. 마지막 장이 비어 있다. 함께 끝을 지어 큰 장터에서 올리고 싶다.",
  "In the recovered troupe's trunks they found the play their teacher never staged. The last act is blank. They want to finish it together and stage it at the great fair.",
  "wisdom", 72, 25, bg="street_performer", follows="performer_rival_troupe")

S("scholar_burned_library_2", "불을 놓은 자", "Who Lit the Fire",
  "다시 엮은 책장 사이에서 불이 난 날의 일기가 나왔다. 서고에 불을 놓은 것은 사고가 아니었다. 책 한 권을 없애려던 자가 있었다.",
  "Among the rebound pages was a diary of the day of the fire. It was no accident: someone wanted one book gone.",
  "wisdom", 80, 20, bg="wandering_scholar", follows="scholar_burned_library")
S("scholar_burned_library_3", "없애려던 한 권", "The One Book",
  "없애려던 책은 어느 왕가의 족보 사본이었다. 거기 적힌 이름 하나가 지금의 왕좌를 흔들 수 있다. 세상에 내놓을지, 다시 묻어 둘지.",
  "The book they wanted burned was a copy of a royal line's genealogy, and one name in it could shake a throne today. Bring it to light, or bury it again?",
  "charm", 90, 30, bg="wandering_scholar", follows="scholar_burned_library_2", loyalty=26, growth=4, fame=8)

S("sellsword_unpaid_company_2", "용병단의 깃발", "The Company's Banner",
  "품삯은 받아 냈지만 흩어진 동료들이 마음에 걸린다. 옛 깃발을 다시 세우면 몇이나 돌아올까. 첫 모임 자리를 함께 지켜 주었으면 한다.",
  "The wages are won, but the scattered comrades weigh on them. Raise the old banner again and how many would come back? They want you there at the first muster.",
  "command", 78, 30, bg="old_sellsword", follows="sellsword_unpaid_company")

# ---------------------------------------------------------------- a second past for every background

S("border_guard_frozen_pass", "얼어붙은 고개", "The Frozen Pass",
  "눈보라 치던 겨울, 고개에서 길 잃은 피난민 행렬을 들여보내지 않았다. 명령이었다. 그 행렬이 어디로 갔는지 이제라도 알고 싶다.",
  "One blizzard winter they turned a column of lost refugees away from the pass. Orders. They still want to learn where that column went.",
  "wisdom", 68, 10, bg="border_guard")
S("border_guard_frozen_pass_2", "고개 너머의 마을", "The Village Past the Pass",
  "피난민들은 고개 너머 골짜기에 마을을 세우고 살아남았다. 그런데 그 골짜기를 영주가 탐낸다. 이번에는 문을 닫지 않겠다.",
  "The refugees survived and built a village in the valley beyond the pass, and now a lord covets that valley. This time they will not close the gate.",
  "command", 82, 20, bg="border_guard", follows="border_guard_frozen_pass", loyalty=24, fame=6)

S("deserter_burned_orders", "태운 명령서", "The Burned Orders",
  "군영을 떠난 것은 마을을 불태우라는 명령서를 받은 밤이었다. 그 명령서를 태웠지만, 다른 누군가가 대신 그 명령을 따랐다고 한다.",
  "They deserted the night the order came to burn a village. They burned the order instead, but someone else is said to have carried it out.",
  "wisdom", 72, 0, bg="deserter")
S("deserter_burned_orders_2", "살아남은 마을 사람들", "Those Who Lived",
  "불탄 마을의 생존자들이 남쪽 장터에 모여 산다. 그 명령을 막지 못한 군영의 사람으로서 그들 앞에 서고 싶다. 무슨 말을 들어도 좋다.",
  "The survivors of the burned village live together by a southern market. As one of the camp that failed to stop it, they want to stand before them, whatever is said.",
  "charm", 76, 30, bg="deserter", follows="deserter_burned_orders", loyalty=26)

S("fallen_noble_betrothed", "깨어진 혼약", "The Broken Betrothal",
  "가문이 무너지던 날 혼약도 깨어졌다. 정혼자는 지금 다른 가문의 안주인이 되었다. 원망은 없다. 다만 그날 맡겨 둔 어머니의 비녀를 돌려받고 싶다.",
  "The betrothal broke the day the house fell, and the betrothed now runs another house. There is no grudge. They only want back their mother's hairpin, left in trust that day.",
  "charm", 64, 10, bg="fallen_noble")
S("fallen_noble_betrothed_2", "비녀에 새긴 글", "Words on the Hairpin",
  "돌려받은 비녀 안쪽에 글이 새겨져 있었다. 어머니가 숨긴 땅문서가 있는 곳이다. 그 땅에는 지금 가난한 소작인들이 산다.",
  "Inside the returned hairpin are carved words: where their mother hid a deed to land, land where poor tenants now live.",
  "governance", 78, 20, bg="fallen_noble", follows="fallen_noble_betrothed", loyalty=24, fame=5)

S("herbalist_poison_garden", "독초 밭", "The Poison Garden",
  "스승은 약초와 함께 독초도 길렀다. 스승이 죽은 뒤 그 밭의 씨앗이 사라졌다. 누군가 그 씨로 사람을 해치기 전에 찾아야 한다.",
  "Their teacher grew poisons beside the herbs. After the teacher died, the seeds of that bed vanished. They must be found before someone uses them on people.",
  "wisdom", 72, 10, bg="herbalist")
S("herbalist_poison_garden_2", "해독제", "The Antidote",
  "씨앗을 가져간 자는 이미 우물 하나에 독을 풀었다. 스승의 기록에는 해독제가 있지만 산꼭대기 이끼가 있어야 한다. 사흘 안에.",
  "The thief has already poisoned one well. The teacher's notes hold an antidote, but it needs a moss from the mountain top, within three days.",
  "valour", 80, 15, bg="herbalist", follows="herbalist_poison_garden", loyalty=24, fame=6, stress=12)

S("hunter_mountain_lord", "산군의 빚", "A Debt to the Mountain Lord",
  "어릴 적 범에게 쫓기다 산신당에 숨어 살아남았다. 그날 살려 주면 언젠가 갚겠다고 빌었다. 요즘 꿈에 그 범이 자꾸 나온다.",
  "As a child, chased by a tiger, they hid in a mountain shrine and lived, praying they would one day repay it. The tiger keeps coming to them in dreams.",
  "valour", 70, 10, bg="hunter")
S("hunter_mountain_lord_2", "늙은 범", "The Old Tiger",
  "산신당 뒤 굴에서 늙고 다친 범을 찾았다. 사냥꾼들이 몰려오고 있다. 빚을 갚을 때가 왔다.",
  "In a cave behind the shrine they found the tiger, old and wounded, and hunters are closing in. The time to repay has come.",
  "command", 80, 0, bg="hunter", follows="hunter_mountain_lord", loyalty=24, fame=5)

S("sellsword_wrong_side", "잘못 선 편", "The Wrong Side",
  "젊을 때 은 몇 냥에 고을 하나를 짓밟는 편에 섰다. 그 고을 사람 하나가 지금 이 근방 서당 훈장이라고 한다. 얼굴을 보고 사죄하고 싶다.",
  "Young and for a few coins, they fought on the side that trampled a town. One of that town's folk now teaches at a schoolhouse near here. They want to apologise to their face.",
  "charm", 66, 15, bg="old_sellsword")
S("sellsword_wrong_side_2", "훈장의 부탁", "The Teacher's Request",
  "훈장은 사죄 대신 부탁을 했다. 그때 짓밟힌 고을이 또 도적 떼에 시달린다. 이번에는 옳은 편에 서 달라고.",
  "Instead of forgiveness the teacher made a request: the trampled town suffers bandits again. Stand on the right side this time.",
  "command", 82, 10, bg="old_sellsword", follows="sellsword_wrong_side", loyalty=26, growth=4, fame=6)

S("peddler_lost_caravan", "돌아오지 않은 행렬", "The Caravan That Never Came",
  "형과 함께 꾸린 상단이 사막을 건너다 사라졌다. 형만 돌아오지 않았다. 그 행렬의 마지막 짐 꾸러미가 어느 장터에 나왔다고 한다.",
  "The caravan they ran with their brother vanished crossing the sands, and only the brother never returned. The caravan's last bundle has turned up at some market.",
  "wisdom", 70, 30, bg="peddler")
S("peddler_lost_caravan_2", "모래 아래의 우물", "The Well Under the Sand",
  "짐 꾸러미를 판 자는 모래 아래 묻힌 옛 우물 곁에서 그것을 주웠다고 했다. 형이 거기서 기다렸을지도 모른다. 사막으로 다시 가야 한다.",
  "The seller found the bundle beside an old well buried under the sand. Perhaps the brother waited there. They must go back into the desert.",
  "valour", 82, 40, bg="peddler", follows="peddler_lost_caravan", loyalty=24, fame=6, stress=12)

S("clerk_tax_famine", "흉년의 세금", "The Famine Tax",
  "흉년에도 세금을 걷으라는 명을 따라 장부를 맞췄다. 그 장부 때문에 굶은 마을이 있다. 그 마을에 쌀을 실어 보내고 싶다.",
  "In a famine year they balanced the books as ordered and collected the tax anyway. A village starved by those books. They want to send it rice.",
  "governance", 62, 60, bg="ruined_clerk")
S("clerk_tax_famine_2", "곳간 열쇠", "The Granary Key",
  "쌀을 보내다 알았다. 그해 걷은 세곡이 관아 곳간에 그대로 썩고 있다. 곳간 열쇠를 쥔 자를 설득하든, 장부로 몰아붙이든 해야 한다.",
  "Sending the rice, they learned that year's tax grain still rots in the magistrate's granary. Whoever holds the key must be talked round, or cornered with the books.",
  "charm", 78, 20, bg="ruined_clerk", follows="clerk_tax_famine", loyalty=24, fame=6)

S("performer_mask_maker", "탈 깎는 노인", "The Mask Carver",
  "어릴 적 쓰던 탈을 깎아 준 노인이 눈이 멀었다는 소식이다. 노인의 마지막 탈놀이를 한 번 더 무대에 올려 주고 싶다.",
  "The old man who carved the masks of their childhood has gone blind. They want to stage his masked play one last time.",
  "charm", 60, 20, bg="street_performer")
S("performer_mask_maker_2", "열두 번째 탈", "The Twelfth Mask",
  "노인은 탈놀이에 쓰던 열두 탈 가운데 하나를 끝내 깎지 못했다고 했다. 그 탈의 나무는 신목 숲에만 난다. 노인이 떠나기 전에.",
  "The old man said one of the play's twelve masks was never carved; its wood grows only in a sacred grove. Before he passes.",
  "valour", 74, 10, bg="street_performer", follows="performer_mask_maker", loyalty=24, fame=5)

S("scholar_exam_cheat", "과거장의 대리 답안", "The Proxy Answer",
  "가난할 때 은을 받고 남의 과거 답안을 대신 써 주었다. 그 사람은 지금 높은 벼슬에 있다. 그가 백성을 해친다는 말이 들려 잠을 못 잔다.",
  "Poor once, they wrote another man's examination for silver. He now holds high office, and word that he harms the people keeps them up at night.",
  "wisdom", 74, 10, bg="wandering_scholar")
S("scholar_exam_cheat_2", "두 번째 시험", "The Second Examination",
  "그를 끌어내릴 길은 하나다. 다시 시험을 치르게 하는 것. 상소문을 함께 써서 조정에 올려 주었으면 한다. 자신의 죄도 함께 적어서.",
  "There is one way to bring him down: make him sit the examination again. They want help writing the memorial to court, with their own crime set down beside his.",
  "governance", 86, 30, bg="wandering_scholar", follows="scholar_exam_cheat", loyalty=28, growth=4, fame=8)

S("drowned_ferry", "가라앉은 나룻배", "The Sunken Ferry",
  "어릴 적 함께 탄 나룻배가 뒤집혔고 혼자만 살아남았다. 강가 사람들은 아직도 그 배의 사공을 탓한다. 사공의 누명을 벗겨 주고 싶다.",
  "As a child they alone survived a ferry that overturned, and the riverfolk still blame its ferryman. They want his name cleared.",
  "wisdom", 66, 10)
S("drowned_ferry_2", "강 밑의 줄", "The Rope Below the River",
  "배를 뒤집은 것은 강 밑에 몰래 친 줄이었다. 나루를 독차지하려던 자의 짓이다. 그자는 지금 강 위에서 가장 큰 배를 부린다.",
  "A rope strung secretly under the water overturned the ferry, the work of a man who wanted the crossing for himself. He now runs the biggest boats on the river.",
  "command", 80, 20, follows="drowned_ferry", loyalty=24, fame=6)
