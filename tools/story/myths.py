# Myths (신화): the gods, the creation and the conflicting accounts of what happened.
# Nobody in the world knows the truth. Every account has a source (who wrote or sings it, and what they want you to
# believe), and accounts of the same event point at it with account_of, so the codex can line them up side by side.
# Names are original. The faith families named here are the six of the faith layer: Sky-Vein, First Fire, Spirit
# Ways, Wheel, Old Roots and the Unlit.
from common import L

SKY = ["cheonwon", "hanmoe", "jargai"]
FIRE = ["eldmark", "karamsar", "byeotnuri", "hornwind"]
SPIRIT = ["amanagi", "haein_tidecourt", "solbaram_greatwood", "yeoubi_markets", "dueok_fireisles"]
WHEEL = ["mahadipa", "garam_thrones", "misttower"]
ROOTS = ["dolme_deephold", "barga_clans", "moraeiri_pack", "untamed"]

SRC_SKY = ("『천문유기(天文遺記)』. 천원 천문관들이 대를 이어 고쳐 쓴 책이다. 고칠 때마다 황실이 하늘의 뜻을 잇는다는 대목이 조금씩 길어졌다.",
           "The Testament of the Heavens, rewritten by generation after generation of Cheonwon's astronomers. With every rewriting, the passage on the throne inheriting the sky's will grew a little longer.")
SRC_FIRE = ("『첫빛 서(書)』. 엘드마르크 일광 교단의 경전이다. 카람사르의 『불의 말씀』과 거의 같지만 한 낱말이 다르다. 빛과 불의 전쟁 사십 년이 그 한 낱말 때문이었다.",
            "The Book of First Light, scripture of Eldmark's Order. Karamsar's Word of the Flame says almost the same, but for a single word. The forty years of the War of Light and Fire were fought over that word.")
SRC_SPIRIT = ("아마나기 사당지기들의 축문과 해인의 물님 노래. 글로 적힌 적이 없어서, 부르는 사람마다 조금씩 다르다. 사당지기들은 그게 맞는 거라고 한다.",
              "The prayers of the Amanagi shrine-keepers and the tide hymns of the Haein. They were never written down, so every singer sings them a little differently. The shrine-keepers say that is how it should be.")
SRC_WHEEL = ("『굴림경』. 마하디파 수레바퀴 사원의 경전이다. 첫 장이 없다. 사원은 첫 장이 원래 없는 것이라 가르치고, 학자들은 불탔다고 본다.",
             "The Sutra of Turning, scripture of Mahadipa's Wheel Temple. Its first chapter is missing. The temple teaches that there never was one; scholars think it burned.")
SRC_ROOTS = ("돌메 깊은 굴의 벽 새김. 가장 오래된 줄은 사람의 손이 아니라 짐승의 발톱으로 판 것처럼 보인다. 돌메는 그것이 조상의 손이라고 한다.",
             "The carvings on the walls of the Dolme deephalls. The oldest lines look as if they were scratched by claws, not cut by hands. The Dolme say those were their ancestors' hands.")
SRC_UNLIT = ("검은 달 교단의 것이라는 찢긴 쪽지. 누가 썼는지 모른다. 관아는 이것을 가진 사람을 잡아들인다. 그래서 더 많이 돌아다닌다.",
             "A torn leaflet said to come from the Black Moon. Nobody knows who wrote it. The magistrates arrest anyone who carries one, which is why ever more of them go round.")

# ---------------------------------------------------------------- the parting: what all agree on, and the accounts

L("myth_parting", "myth", 0, "갈라짐", "The Parting",
  "하늘과 땅은 한 몸이었다. 무언가가 둘을 갈랐고, 그 틈이 세상이 되었다.",
  "Sky and ground were one body. Something parted them, and the gap became the world.",
  """사당마다 모든 것을 다르게 말하지만, 몇 가지는 모두가 같게 말한다.

처음에는 하늘도 땅도 없었다. 둘은 한 몸이었고, 옛말로 그것을 '온'이라 불렀다. 온은 움직이지 않았다. 숨도 쉬지 않았고, 시간도 흐르지 않았다. 그러다 무언가가 온을 갈랐다. 위로 올라간 반쪽이 한울, 아래에 남은 반쪽이 누리가 되었다. 둘 사이에 벌어진 틈에 바람이 불고, 물이 고이고, 사람이 섰다. 그 틈이 지금의 세상이다.

갈라진 자리는 아물지 않았다. 땅 밑을 흐르는 맥은 그 상처에서 흐르는 것이라고 다들 말한다. 피라고 하는 사람도 있고, 눈물이라고 하는 사람도 있고, 숨이라고 하는 사람도 있다.

누가 갈랐는가. 왜 갈랐는가. 갈라진 것이 잘된 일인가. 이 세 물음에 믿음마다 답이 다르고, 그 답 때문에 사람들은 아직도 칼을 든다. 천추를 세운 것도 그 답 가운데 하나였고, 천추를 깨뜨린 것도 그랬다.
""",
  """Every temple tells everything differently, but on a few things they all agree.

In the beginning there was neither sky nor ground. The two were one body, which the old tongue called On, the Whole. On did not move. It did not breathe, and no time passed in it. Then something parted On. The half that rose became Hanul, the Sky; the half left below became Nuri, the Ground. In the gap that opened between them the wind blew, water pooled and people stood up. That gap is the world.

The wound of the parting never closed. The Maek that runs beneath the land flows from that wound, everyone says. Some call it blood, some tears, some breath.

Who parted them? Why? And was the parting a good thing? Every faith answers those three questions differently, and over those answers people still take up the sword. Raising Heavenspire was one of the answers. So was breaking it.
""", known=True)

L("myth_parting_sky", "myth", 1, "갈라짐: 천맥의 기록", "The Parting, as the Sky-Vein tells it",
  "갈라짐은 상처였다. 한울은 별을 던져 그 상처를 꿰매기 시작했다.",
  "The parting was a wound. Hanul began to stitch it shut by throwing down stars.",
  """비롯은 온의 가장 깊은 곳에서 일어난 불이었다. 비롯이 타오르자 온이 갈라졌다. 한울은 하늘로 밀려 올라가며 울었고, 누리는 아래에 남아 신음했다. 천맥의 사당은 비롯을 '처음의 죄'라 부른다. 악의가 있었는지는 묻지 않는다. 불은 원래 묻지 않고 태운다.

한울은 상처를 꿰매려고 아홉 별을 땅에 던졌다. 별은 바늘이고, 맥은 실이다. 별이 박힌 자리마다 맥이 흘렀고, 그래서 혈이 생겼다. 그러나 한울의 팔이 닿지 않는 곳이 있어서 상처는 끝내 다 꿰매지지 않았다. 마지막 땀을 뜨는 일은 땅 위의 사람에게 맡겨졌다. 그 일을 맡은 자를 천명을 받은 자라 한다.

그러므로 천추는 바늘이었다. 하늘과 땅을 다시 잇는 마지막 땀이었다. 천추가 섰을 때 지진이 멎은 것은 상처가 거의 아물었기 때문이고, 천추가 깨지고 맥짐승이 나온 것은 실이 끊겨 상처가 다시 벌어졌기 때문이다.

천원 사람들은 이 이야기를 어려서부터 듣는다. 그래서 천원 아이들은 별똥별을 보면 손을 모은다. 실이 하나 더 내려온다고 믿기 때문이다.
""",
  """Birot was a fire that rose in the deepest part of On, and when Birot blazed up, On split. Hanul wept as it was driven up into the heights, and Nuri groaned where it was left below. The Sky-Vein temples call Birot "the first wrong". They do not ask whether it meant harm. Fire burns without asking.

To stitch the wound, Hanul threw nine stars down to the ground. The stars are needles and the Maek is the thread. Wherever a star struck, the Maek flowed, and so the wells came to be. But there were places Hanul's arm could not reach, and the wound was never fully closed. The last stitches were left to the people on the ground. Whoever is given that work is called the bearer of the Mandate.

Heavenspire, then, was a needle: the last stitch that would join sky and ground again. The earthquakes stopped when it rose because the wound had nearly healed. When it broke and the vein-beasts came, it was because the thread had snapped and the wound had opened again.

Cheonwon children hear this story from the cradle. That is why they fold their hands when they see a shooting star: they believe another thread is coming down.
""", cultures=SKY, faiths=["skyvein"], source=SRC_SKY, account_of="myth_parting")

L("myth_parting_fire", "myth", 2, "갈라짐: 첫불의 기록", "The Parting, as the First Fire tells it",
  "온은 감옥이었다. 비롯이 그것을 태워 열었고, 세상은 그 불빛 속에서 처음 눈을 떴다.",
  "On was a prison. Birot burned it open, and the world first opened its eyes in that light.",
  """온은 평화가 아니었다. 아무것도 움직이지 않는 곳에는 아무것도 살 수 없다. 온 속에서는 씨앗이 싹트지 못했고, 아이가 태어나지 못했고, 죽은 이도 떠나지 못했다. 『첫빛 서』는 온을 '끝없는 한밤'이라 부른다.

비롯은 그 한밤에 처음 켜진 불이다. 비롯이 타오르자 온이 열렸고, 하늘과 땅 사이에 빛이 들었다. 사람은 그 빛 속에서 처음 눈을 떴다. 그러니 갈라짐은 죄가 아니라 첫 새벽이다. 비롯은 제 몸을 다 태워 그 새벽을 열었다. 지금 우리가 피우는 모든 불은 비롯의 몸에서 떨어진 불티다.

한울은 갈라짐을 원망했다. 다시 온으로 돌아가고 싶어 했다. 『첫빛 서』에 따르면 천추는 하늘이 땅을 다시 움켜쥐려고 내려보낸 사슬이었다. 그러니 천추가 깨진 밤은 두 번째 새벽이다. 교단은 그 밤을 기리는 축일을 두려다가, 천원의 눈치를 보고 그만두었다.

카람사르의 『불의 말씀』은 같은 이야기를 하지만, '비롯이 불을 주었다'를 '비롯이 불을 훔쳤다'로 적는다. 준 것이면 불은 모두의 것이고, 훔친 것이면 그 죄를 진 자만이 불을 지킬 수 있다. 엘드마르크는 앞의 것을, 카람사르는 뒤의 것을 믿는다. 그 한 낱말 때문에 사십 년 동안 성채가 불탔다.
""",
  """On was no peace. Where nothing moves, nothing can live. Inside On no seed could sprout, no child could be born, and the dead could not depart. The Book of First Light calls On "the endless midnight".

Birot was the first fire ever lit in that midnight. When it blazed, On broke open and light came in between sky and ground, and people opened their eyes in that light for the first time. So the parting was no wrong. It was the first dawn, and Birot burned its whole body to bring it. Every fire we kindle today is a spark fallen from Birot's body.

Hanul resented the parting and longed to be On again. According to the Book of First Light, Heavenspire was a chain the sky let down to seize the ground once more. The night it broke was therefore a second dawn. The Order once meant to keep that night as a feast, then thought better of it for fear of Cheonwon.

Karamsar's Word of the Flame tells the same story, but where it says "Birot gave the fire", the Word reads "Birot stole the fire". If it was given, the fire belongs to everyone. If it was stolen, only those who carry the theft may keep it. Eldmark believes the first, Karamsar the second, and over that one word the fortresses burned for forty years.
""", cultures=FIRE, faiths=["firstfire"], source=SRC_FIRE, account_of="myth_parting")

L("myth_parting_spirit", "myth", 3, "갈라짐: 정령의 노래", "The Parting, as the Spirit Ways sing it",
  "하늘과 땅은 다툰 연인이다. 비는 편지이고, 정령은 둘 사이에 남은 아이들이다.",
  "Sky and ground are lovers who quarrelled. Rain is their letters, and the spirits are the children left between them.",
  """정령의 노래에는 죄인도 사슬도 없다. 하늘과 땅은 너무 가까이 붙어 있어서 서로의 얼굴을 볼 수 없었다. 하늘이 먼저 말했다. "네 얼굴을 보고 싶다." 땅이 말했다. "그러면 떨어져야 한다." 둘은 떨어지기로 했고, 떨어지는 날 크게 다투었다. 누가 먼저 멀어졌는지를 두고.

지금도 다툼은 끝나지 않았다. 비는 하늘이 보내는 편지이고, 안개는 땅이 보내는 답장이다. 천둥은 하늘이 화를 내는 소리이고, 지진은 땅이 돌아눕는 소리다. 그러다 봄이 오면 둘은 화해하고, 그 해는 풍년이 든다.

둘 사이에 태어난 아이들이 정령이다. 칼 한 자루, 돛 한 폭, 등불 하나, 돌 하나에도 아이가 산다. 아이들은 부모가 다시 만나기를 바라지 않는다. 부모가 다시 한 몸이 되면 아이들이 설 자리가 없어지기 때문이다. 그래서 해인은 천추가 섰을 때 조용히 슬퍼했다. 노래는 그 삼백 년을 '아이들이 숨죽인 때'라고 부른다.

비롯은 이 노래에서 하늘도 땅도 아니고, 둘이 처음 떨어질 때 일어난 불꽃이다. 연인이 손을 놓을 때 튀는 불꽃이라고, 아마나기의 늙은 사당지기는 말한다.
""",
  """There is no criminal and no chain in the songs of the spirits. Sky and ground were pressed so close that neither could see the other's face. The sky spoke first: "I want to see your face." The ground said, "Then we must part." They agreed to part, and on the day they did, they quarrelled bitterly over which of them had drawn away first.

The quarrel has not ended. Rain is the sky's letter, and mist is the ground's reply. Thunder is the sky losing its temper, and an earthquake is the ground turning over in bed. Then spring comes, the two make up, and that year the harvest is good.

The children born between them are the spirits. A child lives in every blade, every sail, every lantern and every stone. The children do not wish their parents to be one again, for if the two became one body, there would be nowhere left for the children to stand. That is why the Haein grieved quietly when Heavenspire rose. The songs call those three hundred years "the time the children held their breath".

In these songs Birot is neither sky nor ground. It is the spark struck when the two first drew apart, "the spark that flies when lovers let go of each other's hands", as an old Amanagi shrine-keeper puts it.
""", cultures=SPIRIT, faiths=["spiritways"], source=SRC_SPIRIT, account_of="myth_parting")

L("myth_parting_wheel", "myth", 4, "갈라짐: 바퀴의 기록", "The Parting, as the Wheel tells it",
  "세상은 여러 번 갈라졌고 여러 번 다시 붙었다. 이번이 처음이 아니다.",
  "The world has parted and rejoined many times. This is not the first.",
  """『굴림경』은 묻는다. 갈라지기 전에 온이 있었다면, 온 전에는 무엇이 있었는가. 그리고 답한다. 갈라진 세상이 있었다.

바퀴의 가르침에서 세상은 바퀴처럼 돈다. 온이 갈라지고, 갈라진 틈에서 세상이 자라고, 세상이 늙으면 하늘과 땅이 다시 붙어 온이 되고, 그 온이 다시 갈라진다. 한 바퀴가 도는 데 걸리는 시간은 아무도 모른다. 사원의 셈으로는 지금 세상 전에도 세상이 여럿 있었다. 밤하늘의 별은 그 앞 세상들이 타고 남은 재라고 한다.

그러므로 천추는 죄도 사슬도 아니었다. 하늘과 땅이 다시 붙으려는 때가 왔다는 표시였다. 사원은 천추가 섰을 때 그것이 바퀴의 끝이 가까워졌다는 뜻이라고 조용히 적었다. 그리고 천추가 깨졌을 때 이렇게 적었다. "바퀴가 제때보다 일찍 돌았다. 누군가 손을 댔다."

바퀴를 믿는 사람들은 서두르지 않는다. 이번 세상에서 진 빚은 다음 세상에서 갚으면 된다. 그러나 누가 바퀴에 손을 댔는지는 몹시 알고 싶어 한다. 바퀴를 손으로 돌릴 수 있다면, 그것은 바퀴가 아니기 때문이다.
""",
  """The Sutra of Turning asks: if On was there before the parting, what was there before On? And it answers: a parted world.

In the teaching of the Wheel the world turns like a wheel. On parts, a world grows in the gap, and when the world grows old, sky and ground press together into On again, and that On parts again in turn. Nobody knows how long one turn takes. By the temple's reckoning there were many worlds before this one, and the stars of the night sky are the ashes those earlier worlds left behind.

Heavenspire, then, was neither wrong nor chain. It was a sign that the time had come for sky and ground to come together again. When it rose, the temple quietly wrote that the end of the turn was near. When it broke, the temple wrote: "The wheel has turned before its time. Someone laid a hand on it."

Those who keep the Wheel are in no hurry. A debt run up in this world can be paid in the next. But they badly want to know who laid a hand on the wheel. For a wheel that can be turned by hand is no wheel at all.
""", cultures=WHEEL, faiths=["wheel"], source=SRC_WHEEL, account_of="myth_parting")

L("myth_parting_roots", "myth", 5, "갈라짐: 옛길의 새김", "The Parting, as the Old Roots carve it",
  "위에는 하늘이 없었다. 조상들은 어둠 속에서 위로 파 올라왔다.",
  "There was no sky above. The ancestors dug their way up out of the dark.",
  """돌메의 벽 새김에는 비롯도, 별도, 하늘의 눈물도 없다. 처음에는 땅만 있었다. 땅속에는 맏이들이 살았다. 맏이들은 위로 파 올라갔다. 오래, 아주 오래. 어느 날 맨 앞의 맏이가 흙을 뚫고 나갔더니, 위에 아무것도 없었다. 그 아무것도 없음이 하늘이다. 맏이는 너무 놀라 그 자리에 굳었고, 그것이 첫 산이 되었다.

그러니 하늘은 갈라져 나간 반쪽이 아니라 그냥 빈 곳이다. 비는 빈 곳에서 떨어지는 것이 아니라 땅이 내쉰 숨이 식어서 돌아오는 것이다. 맥은 땅속에 남은 맏이들의 숨이다. 돌메가 '맥은 빌려 쓰는 것'이라고 벽에 일곱 번 새긴 것은 그 때문이다. 남의 숨을 빌려 쓰는 사람은 함부로 쓰지 않는다.

바르가와 모래이리도 비슷한 이야기를 한다. 바르가는 죽은 이를 눈무덤에 묻어 맏이들 곁에 돌려보낸다. 모래이리는 달이 맏이들이 처음 본 빛이라서 어미라 부른다.

이 새김에 따르면 천추는 맏이 하나의 가슴에 박은 쇠못이었다. 깨진 밤 대륙이 흔들린 것은 못이 빠지며 맏이가 숨을 몰아쉬었기 때문이다. 돌메 노인들은 맥짐승을 보면 쫓지 않고 길을 비킨다. 오래 숨을 참던 이가 처음 내쉰 숨이라고 여기기 때문이다.
""",
  """In the Dolme wall carvings there is no Birot, no stars and no tears of the sky. In the beginning there was only ground, and in the ground lived the Eldest. The Eldest dug upwards for a long, long time. One day the first of them broke through the soil and found nothing above. That nothing is the sky. The Eldest was so astonished it turned to stone on the spot, and became the first mountain.

So the sky is no half that split away. It is simply the empty place. Rain does not fall out of the empty place; it is the ground's own breath, cooled and coming home. The Maek is the breath of the Eldest still below. That is why the Dolme carved "the Maek is only borrowed" seven times over on their walls. Whoever lives on another's breath does not spend it lightly.

The Barga and the Moraeiri tell something like it. The Barga bury their dead in snow barrows to send them back beside the Eldest. The Moraeiri call the moon their mother because it was the first light the Eldest ever saw.

By these carvings, Heavenspire was an iron nail driven through the chest of one of the Eldest. The continent shook on the night it broke because the nail came out and the Eldest gasped for breath. Old Dolme do not chase vein-beasts. They step aside for them, taking each one for the first breath of someone who had held it far too long.
""", cultures=ROOTS, faiths=["oldroots"], people="dolme", source=SRC_ROOTS, account_of="myth_parting")

L("myth_parting_unlit", "myth", 6, "갈라짐: 그늘의 쪽지", "The Parting, as the Unlit whisper it",
  "온보다 먼저 어둠이 있었다. 온은 그 어둠에서 잘라낸 덩어리였을 뿐이다.",
  "Before On there was the dark. On was only a lump cut out of it.",
  """쪽지는 이렇게 시작한다. "모든 사당이 온에서 이야기를 시작한다. 거짓말이다. 온보다 먼저 그믐이 있었다."

그믐은 빛이 없는 곳, 무엇도 태어나지 않은 곳이다. 쪽지에 따르면 그믐은 신들 가운데 맏이이고, 태어나기를 거절한 유일한 신이다. 온은 그믐의 한가운데에서 잘라낸 덩어리였다. 그 덩어리가 갈라진 것은 죄도 새벽도 다툼도 아니다. 덩어리가 처음부터 금 간 채로 잘렸기 때문이다.

쪽지의 가장 무서운 대목은 다음이다. 온은 다시 한 몸이 되고 싶어 한다. 다시 한 몸이 되면 그 틈에 사는 모든 것, 사람과 짐승과 풀과 정령이 짓눌려 사라진다. 한울은 사람들을 사랑하지 않는다. 다만 다시 하나가 되고 싶을 뿐이다. 천추가 선 삼백 년 동안 하늘은 매해 한 치씩 내려앉고 있었다고 쪽지는 말한다. 그래서 누군가 천추를 놓았다.

쪽지는 '깨뜨렸다'고 쓰지 않는다. '놓았다'고 쓴다. 천추각의 조각들이 깨진 것이 아니라 풀려난 것처럼 매끈했다는 이야기를 아는 사람이라면, 이 한 낱말에서 오래 멈출 것이다.
""",
  """The leaflet begins: "Every temple starts its story with On. That is a lie. Before On there was Geumeum."

Geumeum is the place without light, where nothing has ever been born. By the leaflet's account Geumeum is the eldest of the gods, and the only god that refused to be born. On was a lump cut from the very heart of Geumeum. Its parting was neither a wrong nor a dawn nor a quarrel. The lump had been cut with a crack already in it.

The most frightening passage comes next. On longs to be one body again. If it becomes one, everything that lives in the gap, people and beasts, grass and spirits, will be crushed out of being. Hanul does not love people. It only wants to be whole again. All through the three hundred years of Heavenspire, the leaflet says, the sky sank a hand's breadth lower every year. And so someone let Heavenspire go.

The leaflet does not say "broke". It says "let go". Anyone who has heard that the shards in the Heavenspire Hall were smooth, as if released rather than broken, will stop at that word for a long while.
""", regions=["black_vale", "kurosaki"], faiths=["unlit"], source=SRC_UNLIT, account_of="myth_parting")

# ---------------------------------------------------------------- the gods

L("myth_gods", "myth", 10, "신들의 이름", "The names of the gods",
  "갈라짐 뒤에 태어난 신들. 어느 사당도 같은 수를 세지 않는다.",
  "The gods born after the parting. No two temples count them alike.",
  """갈라짐 뒤, 하늘과 땅 사이의 틈에서 신들이 태어났다. 몇이 태어났는지는 아무도 모른다. 천원의 사당은 열둘을 세고, 한뫼의 무당은 수를 세지 않으며, 마하디파의 사원은 신마다 얼굴이 천 개라 셀 수 없다고 한다. 돌메는 신이라는 말 대신 맏이라는 말을 쓴다. 검은 달은 신이 하나뿐이고 나머지는 그 신이 꾼 꿈이라고 한다.

그래도 이름은 대체로 같다. 하늘 한울, 땅 누리, 첫불 비롯, 빛 없는 그믐. 바다의 물마루, 바람을 지키는 바람지기, 산의 뫼어미, 푸른 것의 잎새. 시간을 굴리는 수레, 맹세를 묶는 벼리, 길 위의 길손, 꿈과 죽은 이의 달그릇, 들판의 볕.

신들은 서로 사이가 좋지 않다. 한울 편에 선 신이 있고 누리 편에 선 신이 있다. 비롯을 미워하는 신이 있고 비롯에게 빚진 신이 있다. 계절이 바뀌는 것은 그 편이 해마다 조금씩 바뀌기 때문이라고 늙은 무당들은 말한다.

어느 사당의 신을 섬기든, 장터 사람들은 한 가지를 안다. 큰일을 앞두고는 모든 신에게 조금씩 빌어 두는 것이 낫다.
""",
  """After the parting, gods were born in the gap between sky and ground. How many, nobody knows. Cheonwon's temples count twelve. Hanmoe's shamans do not count them at all. Mahadipa's temple says every god has a thousand faces and cannot be counted. The Dolme do not say "god"; they say "the Eldest". The Black Moon says there is only one god, and the rest are its dreams.

Still, the names mostly agree. Hanul the Sky, Nuri the Ground, Birot the First Fire and Geumeum the Unlit. Mulmaru of the sea, Baramjigi who keeps the winds, Moe-eomi of the mountains and Ipsae of all green things. Sure who turns time, Byeori who binds oaths, Gilson of the roads, Dalgeureut of dreams and the dead, and Byeot of the open fields.

The gods do not get along. Some stand with Hanul and some with Nuri. Some hate Birot and some owe it a debt. The seasons change, old shamans say, because those sides shift a little every year.

Whichever temple's gods you keep, the market folk know one thing: before anything important, it is wise to pray a little to all of them.
""", known=True)

GODS = [
 ("hanul", 11, "한울", "Hanul, the Sky", "위로 올라간 반쪽. 멀고, 넓고, 무엇을 원하는지 아무도 모른다.",
  "The half that rose. Far, wide, and nobody knows what it wants.",
  """한울은 갈라짐 때 위로 밀려 올라간 반쪽이다. 세상에서 가장 많이 불리는 이름이지만, 한울에게 얼굴이 있다고 믿는 사람은 드물다. 사당은 한울의 상을 만들지 않는다. 대신 지붕에 구멍을 낸다.

천맥은 한울을 아버지라 부르고, 정령의 노래는 연인이라 부르며, 검은 달은 굶주린 입이라 부른다. 자르가이의 하늘무당들은 한울을 부르지 않는다. 부르지 않아도 늘 위에 있으니 부를 필요가 없다고 한다.

천명은 한울이 주는 것이라 한다. 그러나 한울이 그것을 누구에게 주었는지 직접 말한 적은 한 번도 없다. 언제나 누군가가 대신 말했다.
""",
  """Hanul is the half driven upwards at the parting. It is the most spoken name in the world, yet few believe Hanul has a face. The temples make no statue of it; they cut a hole in the roof instead.

The Sky-Vein calls Hanul father, the spirit songs call it a lover, and the Black Moon calls it a hungry mouth. The sky-shamans of Jargai never call on Hanul at all. It is always overhead, they say, so why call?

The Mandate, it is said, is Hanul's to give. Yet Hanul has never once said in its own voice to whom it gave it. Someone else has always said it instead.
""", dict(known=True)),
 ("nuri", 12, "누리", "Nuri, the Ground", "아래에 남은 반쪽. 모든 것을 받아들이고, 모든 것을 기억한다.",
  "The half that stayed below. It takes everything in and remembers everything.",
  """누리는 갈라짐 때 아래에 남은 반쪽이다. 사람은 누리 위에 서서 한울을 올려다본다. 그래서 누리를 섬기는 일은 늘 한울을 섬기는 일보다 낮고 조용하다. 밭머리에 막걸리 한 잔을 붓는 것, 우물을 덮기 전에 고개를 숙이는 것.

누리는 받아들인다. 빗물도, 씨앗도, 죽은 이도. 그리고 잊지 않는다. 땅을 오래 판 사람들은 흙의 켜마다 그 땅에서 있었던 일이 적혀 있다고 말한다. 큰 싸움이 있었던 들판의 흙은 붉고, 오래 평화로웠던 마을의 흙은 검다.

천맥에서 누리는 한울이 돌아오기를 기다리는 어머니다. 옛길에서 누리는 신이 아니라 집이다. 첫불은 누리를 거의 말하지 않는다. 누리는 불이 가장 마지막에 닿는 곳이기 때문이다.
""",
  """Nuri is the half left below at the parting. People stand on Nuri and look up at Hanul, and so the keeping of Nuri is always lower and quieter than the keeping of Hanul: a cup of rice wine poured at the edge of a field, a bowed head before a well is covered.

Nuri takes things in: rain, seed, the dead. And it does not forget. Those who have dug the ground a long time say every layer of soil records what happened on that land. The soil of a great battlefield is red; the soil of a village long at peace is black.

In the Sky-Vein, Nuri is a mother waiting for Hanul to come back. In the Old Roots, Nuri is not a god but a home. The First Fire hardly speaks of Nuri, for the ground is the last place a fire reaches.
""", dict(known=True)),
 ("birot", 13, "비롯", "Birot, the First Fire", "온을 가른 불. 누구에게는 죄인, 누구에게는 해방자.",
  "The fire that parted On: a criminal to some, a liberator to others.",
  """비롯이라는 이름은 '처음'이라는 뜻이다. 비롯이 무엇이었는지에 대해서는 이 세상의 어느 신보다 말이 많다. 천맥에게는 처음의 죄, 첫불에게는 제 몸을 태운 구원자, 정령에게는 연인이 손을 놓을 때 튄 불꽃, 바퀴에게는 바퀴가 돌 때마다 다시 켜지는 불씨다.

다들 동의하는 것은 하나다. 비롯은 지금 없다. 제 몸을 다 태웠다고도 하고, 한울이 땅 밑 깊이 묶어 두었다고도 한다. 땅 밑에 묶였다면 맥이 따뜻한 것은 비롯의 몸이 아직 타고 있기 때문이다. 대장장이들은 이 이야기를 좋아한다. 풀무에 바람을 넣을 때 비롯의 이름을 부른다.

불을 피우는 법을 아이에게 가르칠 때, 엘드마르크 사람은 "불은 받은 것"이라 하고, 카람사르 사람은 "불은 훔친 것이니 지켜라"라고 한다. 같은 불씨인데 아이들은 다르게 자란다.
""",
  """The name Birot means "the beginning". More is said about what Birot was than about any other god. To the Sky-Vein it is the first wrong. To the First Fire it is the saviour who burned its own body. To the Spirit Ways it is the spark struck as lovers let go, and to the Wheel it is the ember that catches again at every turn.

All agree on one thing: Birot is not here now. Some say it burned itself away entirely; others say Hanul bound it deep beneath the ground. If it is bound below, the Maek is warm because Birot's body is still burning. Smiths love this story, and call Birot's name as they work the bellows.

When they teach a child to light a fire, Eldmark folk say, "Fire is a gift." Karamsar folk say, "Fire was stolen, so guard it." It is the same spark, and the children grow up differently.
""", dict(faiths=["firstfire"], cultures=FIRE)),
 ("geumeum", 14, "그믐", "Geumeum, the Unlit", "태어나기를 거절한 신. 검은 달이 뜨는 밤에만 이름을 부른다.",
  "The god that refused to be born. Its name is spoken only under the black moon.",
  """그믐은 달이 없는 밤의 이름이다. 대부분의 사당은 그믐을 신으로 세지 않는다. 신이 아니라 신이 없는 곳이라고 한다. 빛이 닿지 않는 곳, 태어나지 않은 것이 머무는 곳.

그러나 장터의 늙은이들은 그믐밤에 등불을 하나 덜 켠다. 그믐이 지나가다 너무 밝은 집은 들여다본다는 말이 있기 때문이다. 아이들은 그믐밤에 이름을 크게 부르지 않는다. 불린 이름은 그믐이 가져간다고 한다.

검은 달 교단에서 그믐은 맏이이고 유일한 신이다. 교단은 그믐을 섬기지 않는다. 그믐은 섬김을 받지 않는다. 다만 그믐이 거절한 것, 곧 다시 하나가 되는 것을 그들도 거절한다. 천추가 깨진 밤에 달이 검게 떴다는 것을 기억하는 사람이라면, 그 거절이 무엇을 뜻하는지 짐작할 수 있다.
""",
  """Geumeum is the name of the moonless night. Most temples do not count Geumeum among the gods. It is not a god, they say, but the place where there are none: where light does not reach, and where what was never born waits.

Yet the old folk of the markets light one lamp fewer on moonless nights, for they say Geumeum, passing by, peers into a house that is too bright. Children do not call names aloud on a moonless night. A name called, they say, is a name Geumeum takes away.

In the Black Moon, Geumeum is the eldest and the only god. The cult does not worship it; Geumeum accepts no worship. They only refuse what Geumeum refused: becoming one again. Whoever remembers that the moon rose black on the night Heavenspire broke can guess what that refusal means.
""", dict(faiths=["unlit"], regions=["black_vale"])),
 ("mulmaru", 15, "물마루", "Mulmaru, the Tide-Crest", "갈라짐 때 고인 물. 하늘도 땅도 아닌 것들의 신.",
  "The water that pooled at the parting: god of all that is neither sky nor ground.",
  """물마루는 물결이 가장 높이 솟은 자리라는 뜻이다. 갈라짐 때 하늘과 땅 사이로 흘러내린 것이 고여 바다가 되었고, 그 바다의 마음이 물마루다. 하늘을 비추지만 하늘이 아니고, 땅을 덮지만 땅이 아니다.

해인은 물마루를 '물님'이라 부르며 밀물과 썰물마다 노래한다. 뱃사람들은 배에 오르기 전에 물마루에게 동전 한 닢을 던진다. 돌아오지 못한 사람은 물마루가 데려간 것이고, 데려간 사람은 물마루의 궁에서 산다고 한다.

천추가 깨진 밤, 해인의 노래는 바다가 밤새 뒤로 물러났다고 전한다. 물마루가 숨을 들이쉬었다고. 무엇을 보았기에 그랬는지는 노래도 말하지 않는다.
""",
  """Mulmaru means the crest where a wave stands highest. At the parting, what flowed down between sky and ground pooled into the sea, and the heart of that sea is Mulmaru. It mirrors the sky but is not the sky; it covers the ground but is not the ground.

The Haein call Mulmaru "the Tide-Lord" and sing to it at every flood and ebb. Sailors toss it a coin before they board. Those who never come home were taken by Mulmaru, and those it takes live on in its palace, so they say.

On the night Heavenspire broke, the Haein songs say, the sea drew back all night long, as if Mulmaru had caught its breath. What it saw to make it do so, not even the songs will say.
""", dict(faiths=["spiritways"], cultures=["haein_tidecourt", "amanagi", "black_sails"], people="haein")),
 ("baramjigi", 16, "바람지기", "Baramjigi, the Wind-Keeper", "하늘과 땅 사이를 오가는 심부름꾼. 소문의 신이기도 하다.",
  "The messenger between sky and ground, and god of rumour besides.",
  """바람지기는 하늘과 땅이 다툰 뒤에도 둘 사이를 오간 유일한 신이다. 하늘의 말을 땅에, 땅의 말을 하늘에 전한다. 그런데 전할 때마다 조금씩 말을 바꾼다. 그래서 하늘과 땅은 아직도 화해하지 못했다고 정령의 노래는 말한다.

바람지기는 소문의 신이다. 장터에서 말이 빨리 퍼지면 '바람지기가 지나갔다'고 한다. 사신은 길을 떠나기 전에 바람지기에게 빈다. 말을 바꾸지 말아 달라고. 첩자는 같은 신에게 반대로 빈다.

자르가이에게 바람지기는 가장 가까운 신이다. 초원의 바람은 하늘이 말을 거는 방식이라고 그들은 믿는다. 그들의 하늘무당은 바람의 냄새로 사흘 뒤의 날씨와 열흘 뒤의 전쟁을 읽는다.
""",
  """Baramjigi is the only god that kept going between sky and ground after their quarrel, carrying the sky's words to the ground and the ground's to the sky. But it changes the words a little each time. That, say the spirit songs, is why sky and ground have still not made up.

Baramjigi is the god of rumour. When word spreads fast in a market, folk say the Wind-Keeper has passed through. Envoys pray to it before they set out, asking it not to change their words. Spies pray to the same god for the opposite.

To the Jargai, Baramjigi is the nearest god. The steppe wind, they believe, is how the sky speaks to them. Their sky-shamans read the weather three days off, and the wars ten days off, in the smell of the wind.
""", dict(faiths=["skyvein", "spiritways"], cultures=["jargai", "hanmoe", "yeoubi_markets"])),
 ("moeeomi", 17, "뫼어미", "Moe-eomi, the Mountain Mother", "하늘을 받치려고 일어선 신. 산은 그 어깨다.",
  "The god who stood up to hold the sky aloft. The mountains are her shoulders.",
  """한울이 멀어지자 누리는 무서워졌다. 하늘이 다시 무너져 내릴까 봐. 그때 누리의 딸 하나가 일어서서 두 팔로 하늘을 받쳤다. 그가 뫼어미다. 산은 뫼어미의 어깨이고, 봉우리는 그 손끝이다.

한뫼의 무당들은 산마다 뫼어미의 다른 이름을 부른다. 산에서 길을 잃으면 뫼어미가 하늘을 받치느라 바빠서 사람을 못 본 것이니, 크게 소리를 내라고 가르친다. 산신굿에서 무당이 두 팔을 들고 오래 서 있는 것은 뫼어미를 흉내 내는 것이다.

천맥의 사당은 뫼어미를 하늘에 맞선 신으로 보지 않으려고 애쓴다. 하늘을 받친 것이 하늘을 밀어낸 것과 어떻게 다른지, 천원의 학자들은 지금도 다툰다.
""",
  """When Hanul drew away, Nuri grew afraid that the sky might come crashing down again. Then one of Nuri's daughters stood up and held the sky aloft with both arms. She is Moe-eomi. The mountains are her shoulders and the peaks are her fingertips.

Hanmoe's shamans call her by a different name on every mountain. If you are lost on a mountain, they teach, she is too busy holding up the sky to see you, so call out loud. When a shaman stands a long while with both arms raised at a mountain rite, she is imitating Moe-eomi.

The Sky-Vein temples take pains not to see her as a god who stood against the sky. How holding the sky up differs from holding it off, Cheonwon's scholars still argue.
""", dict(faiths=["skyvein", "oldroots"], cultures=["hanmoe", "dolme_deephold", "barga_clans"])),
 ("ipsae", 18, "잎새", "Ipsae, the Green", "틈에서 처음 자란 것. 모든 푸른 것의 신.",
  "The first thing to grow in the gap: god of all green things.",
  """잎새는 갈라진 틈에 처음 돋아난 풀잎이다. 잎새는 한울도 누리도 편들지 않았다. 다만 둘 사이로 자랐다. 뿌리는 땅으로, 잎은 하늘로. 그래서 잎새는 하늘과 땅이 아직 함께하는 유일한 곳이라고 솔바람은 노래한다.

솔바람의 '숲노래'는 잎새의 노래다. 큰숲 전체가 잎새가 부르는 한 곡이고, 나무 한 그루가 쓰러지면 그 곡에서 한 마디가 빠진다고 한다. 그래서 솔바람은 나무를 벨 때 노래를 먼저 불러 빠진 마디를 채운다.

농사꾼들에게 잎새는 너무 가까워서 신이라기보다 이웃이다. 봄에 첫 싹이 오르면 밭머리에 물 한 그릇을 놓는다. 잎새가 목마르지 않게.
""",
  """Ipsae is the first blade of grass that sprouted in the gap. Ipsae took neither Hanul's side nor Nuri's. It simply grew between them, roots into the ground and leaves towards the sky. That is why the Solbaram sing that Ipsae is the one place where sky and ground are still together.

The Greenwood Song of the Solbaram is Ipsae's song. The whole Greatwood is one tune Ipsae sings, and when a tree falls a bar drops out of it. So the Solbaram sing before they fell a tree, to fill the missing bar.

To farmers, Ipsae is so close it is less a god than a neighbour. When the first shoots come up in spring they set a bowl of water at the edge of the field, so Ipsae will not go thirsty.
""", dict(faiths=["spiritways"], cultures=["solbaram_greatwood", "seorihol"], people="solbaram")),
 ("sure", 19, "수레", "Sure, the Turner", "시간을 굴리는 신. 바퀴를 믿는 이들의 으뜸.",
  "The god who turns time, chief of those who keep the Wheel.",
  """온 속에서는 시간이 흐르지 않았다. 갈라짐 뒤에 처음 굴러가기 시작한 것이 시간이고, 그것을 굴리는 신이 수레다. 수레는 앞으로만 간다. 뒤를 돌아보지 않는다. 그래서 수레에게는 아무리 빌어도 지난 일을 되돌릴 수 없다.

바퀴를 믿는 이들에게 수레는 으뜸가는 신이다. 마하디파의 사원 꼭대기에서 바람 없이 도는 청동 바퀴는 수레의 바퀴를 본뜬 것이다. 가람의 왕들은 큰 강이 바다로 갔다가 하늘로 올라 다시 산에서 흘러내리는 것을 수레가 강을 굴리는 것이라 믿는다.

천원의 달력은 수레의 이름으로 시작한다. 그런데 천추가 깨진 해에 천원의 천문관들은 달력을 새로 써야 했다. 난세 원년. 시간이 그 밤에 한 번 끊겼다가 다시 이어졌다고 믿는 사람이 적지 않다.
""",
  """No time passed inside On. The first thing that began to roll after the parting was time, and the god who rolls it is Sure. Sure only goes forward and never looks back, so however you pray to it, it will not undo what is done.

For those who keep the Wheel, Sure is the chief of the gods. The bronze wheel that turns without wind at the top of Mahadipa's temple is modelled on Sure's. The Garam kings believe that when the great river runs to the sea, rises into the sky and comes down the mountains again, it is Sure rolling the river round.

Cheonwon's calendar opens with Sure's name. Yet in the year Heavenspire broke, Cheonwon's astronomers had to begin the calendar anew: year one of Strife. More than a few believe time itself broke that night, and was joined again.
""", dict(faiths=["wheel"], cultures=WHEEL, people="garam")),
 ("byeori", 20, "벼리", "Byeori, the Headrope", "맹세와 법을 묶는 신. 그물의 벼리처럼, 당기면 모든 코가 따라온다.",
  "God of oaths and law: like the headrope of a net, pull it and every mesh follows.",
  """벼리는 그물의 맨 윗줄이다. 벼리를 당기면 그물의 모든 코가 따라 올라온다. 신들이 처음 서로 다투었을 때, 다툼이 끝없이 번지지 않도록 그들 사이에 줄을 맨 신이 벼리다. 그날부터 맹세는 벼리에게 한다.

천원에서 벼리는 천명의 신이다. 임금과 신하, 어버이와 자식, 모든 자리가 벼리의 그물코라고 천원의 학자들은 가르친다. 백성천명을 말하는 이단은 같은 신을 다르게 읽는다. 벼리를 당기는 손이 꼭 임금의 손이어야 하느냐고.

맹세를 깬 사람에게 벼리는 화를 내지 않는다. 그물코 하나가 풀리면 그물 전체가 조금씩 느슨해질 뿐이다. 맹세를 깬 집안이 몇 대가 지나 무너지는 것은 그 느슨함 때문이라고 늙은 사관들은 적는다.
""",
  """Byeori is the headrope, the top line of a net: pull it and every mesh comes up behind it. When the gods first quarrelled, Byeori tied a cord between them so the quarrel would not spread without end. Since that day, oaths are sworn to Byeori.

In Cheonwon, Byeori is the god of the Mandate. King and minister, parent and child, every rank is a mesh of Byeori's net, Cheonwon's scholars teach. The heretics of the People's Mandate read the same god differently: must the hand that pulls the headrope be the king's?

Byeori does not rage at an oath-breaker. When one mesh comes loose, the whole net slackens a little, that is all. Old chroniclers write that this slackening is why a house that broke its oath falls a few generations later.
""", dict(faiths=["skyvein"], cultures=["cheonwon", "eldmark"])),
 ("gilson", 21, "길손", "Gilson, the Wayfarer", "길 위의 신. 장난꾼이고, 거짓말쟁이이고, 나그네의 친구다.",
  "God of the road: a trickster, a liar, and the traveller's friend.",
  """길손은 어느 쪽에도 집이 없는 신이다. 하늘에도 땅에도 바다에도 머물지 않고 늘 그 사이를 걸어 다닌다. 길손은 거짓말을 한다. 신들에게도 사람들에게도. 그러나 길손의 거짓말 덕분에 일이 풀린 적이 진짜 말 덕분에 풀린 적보다 많다고 장사꾼들은 말한다.

이야기 하나. 그믐이 해를 삼키려 할 때 길손이 그믐에게 내기를 걸었다. 자기가 하늘 끝까지 걸어갔다 올 테니, 그동안 해를 삼키지 말라고. 그믐은 내기를 받았다. 길손은 아직 돌아오지 않았다. 그래서 그믐은 아직 해를 삼키지 못하고 기다린다. 해마다 낮이 가장 짧은 날, 사람들이 길에 등불을 내다 거는 것은 길손이 돌아오는 길을 밝히는 척하며, 실은 더 멀리 가라고 길을 늘여 주는 것이다.

여우비는 길손을 조상처럼 모신다. 장터의 등불마다 사는 장난스러운 정령들이 길손의 아이들이라고 한다.
""",
  """Gilson is a god with no home on any side. It stays neither in the sky nor on the ground nor in the sea, but always walks the space between. Gilson lies, to gods and to people alike. Yet merchants say more knots have been untied by Gilson's lies than by anyone's truths.

One tale: when Geumeum was about to swallow the sun, Gilson offered it a wager. It would walk to the end of the sky and back, and until then Geumeum must not swallow the sun. Geumeum took the bet. Gilson has not come back yet, so Geumeum still waits, unable to swallow the sun. On the shortest day of each year, when people hang lanterns out along the roads, they pretend to light Gilson's way home. In truth they are stretching the road, so it walks a little farther.

The Yeoubi honour Gilson like an ancestor. The mischievous spirits living in every lantern of their markets are Gilson's children, they say.
""", dict(faiths=["spiritways"], cultures=["yeoubi_markets", "black_sails", "untamed"], people="yeoubi")),
 ("dalgeureut", 22, "달그릇", "Dalgeureut, the Moon Bowl", "꿈과 죽은 이를 담는 그릇. 차고 비우기를 되풀이한다.",
  "The bowl that holds dreams and the dead, filling and emptying again and again.",
  """달은 그릇이다. 밤마다 사람들의 꿈을 조금씩 받아 담고, 다 차면 비운다. 달그릇이 가득 찬 밤이 보름이고, 다 비운 밤이 그믐이다. 비운 꿈은 어디로 가는가. 죽은 이에게 간다고 한다. 죽은 이들은 산 사람의 꿈을 먹고 산다.

그래서 꿈에 죽은 이가 나오면 달그릇이 꿈을 잘못 쏟은 것이다. 사람들은 그날 아침 물을 한 그릇 떠 놓고, 달그릇에게 다시 담아 달라고 빈다. 모래이리가 보름마다 함께 우는 것은 달그릇이 가득 찬 밤에 흩어진 무리를 부르기 위해서다. 그날은 죽은 이도 산 이도 그 소리를 들을 수 있다.

검은 달은 달그릇이 아니다. 비운 달은 다시 차지만, 검은 달은 무언가로 가득 차 있는데 빛나지 않는다. 천추가 깨진 밤 그릇에 무엇이 담겨 있었는지, 꿈을 꾼 사람들은 그 뒤로 아무도 기억하지 못한다.
""",
  """The moon is a bowl. Each night it takes in a little of everyone's dreams, and when it is full it pours them out. The night the Moon Bowl is full is the full moon; the night it has emptied is the dark of the moon. Where do the poured-out dreams go? To the dead, it is said. The dead live on the dreams of the living.

So when the dead appear in your dreams, the Moon Bowl has spilt some dreams the wrong way. That morning people set out a bowl of water and ask it to gather them back. The Moraeiri howl together at every full moon to call their scattered pack home on the night the bowl brims, and on that night the dead and the living alike can hear the sound.

The black moon is not the Moon Bowl. An emptied moon fills again; the black moon is full of something, yet does not shine. Of everyone who dreamed on the night Heavenspire broke, not one has been able to remember what that bowl held.
""", dict(faiths=["oldroots", "spiritways"], cultures=["moraeiri_pack", "amanagi"], people="moraeiri")),
 ("byeot", 23, "볕", "Byeot, the Sunlight", "들판을 데우는 신. 해 그 자체가 아니라 해가 닿은 자리다.",
  "God who warms the fields: not the sun itself, but the places it touches.",
  """볕은 해가 아니다. 해는 너무 멀고 너무 뜨거워서 아무도 섬길 수 없다. 볕은 해가 땅에 닿은 자리, 겨울 아침 처마 밑의 따뜻한 한 뼘이다. 농사꾼과 늙은이와 고양이가 볕을 가장 잘 안다.

볕누리 왕국은 이름부터 볕의 땅이다. 그 왕은 '새벽의 섭정'으로서 아침마다 첫 볕을 맞는다. 볕누리 사람들은 볕을 비롯의 마지막 불티라고 믿는다. 비롯이 제 몸을 다 태웠을 때, 남은 온기가 해에 옮겨 붙었다는 것이다. 그래서 그들은 첫불의 믿음을 따른다.

천원의 오래된 농서에는 볕의 이름이 흔하지만, 천원의 사당에서는 거의 불리지 않는다. 비롯과 가까운 신을 높이 모시기가 어색하기 때문이라고, 볕누리 사람들은 조금 비꼬아 말한다.
""",
  """Byeot is not the sun. The sun is too far and too hot for anyone to worship. Byeot is the place where the sun touches the ground: the warm hand's breadth under the eaves on a winter morning. Farmers, the old and cats know Byeot best.

The kingdom of Byeotnuri takes its very name from it: the land of sunlight. Its king, as Regent of the Dawn, greets the first light every morning. Byeotnuri folk believe Byeot is the last spark of Birot. When Birot had burned its whole body away, the warmth that was left caught on the sun. That is why they keep the faith of the First Fire.

Byeot's name is common in Cheonwon's old farming manuals, yet it is hardly ever spoken in Cheonwon's temples. It is awkward, Byeotnuri folk say with a little scorn, to raise up a god so close to Birot.
""", dict(faiths=["firstfire"], cultures=["byeotnuri", "cheonwon"])),
]
for name, order, ko, en, sko, sen, tko, ten, kw in GODS:
    L(f"god_{name}", "myth", order, ko, en, sko, sen, tko, ten, **kw)

L("myth_scraped_name", "myth", 30, "지워진 이름", "The scraped name",
  "옛 사당의 신 목록마다 한 자리가 긁혀 있다. 누가, 왜 지웠는가.",
  "In every old temple's roll of gods, one place has been scraped away. Who did it, and why?",
  """긴 침묵 이전에 지어진 사당은 몇 남지 않았다. 남은 사당의 돌기둥에는 신들의 이름이 새겨져 있는데, 어느 사당이든 한 자리가 긁혀 있다. 끌로 판 자국이 아니라, 오랜 세월 손톱으로 긁은 것처럼 얕고 고르다.

학자들은 세 가지로 본다. 하나는 비롯의 옛 이름이라는 것. 처음의 죄를 미워한 이들이 지웠다고. 둘은 그믐의 이름이라는 것. 불리면 안 되는 이름이라서. 셋은 온의 이름이라는 것. 갈라지기 전의 그 한 몸에게도 이름이 있었고, 그 이름을 부르면 다시 하나가 될까 두려워 지웠다고.

만국회합의 맹세문 끝에 인장이 하나 모자라는 것을 아는 사람이라면, 빈자리를 남기는 버릇이 이 세상에서 꽤 오래되었다는 것을 알 것이다. 무엇을 기억하지 않으려고 자리를 비워 두는가. 비워 둔 자리는 오히려 가장 오래 기억된다.
""",
  """Few temples built before the Long Silence still stand. Their stone pillars bear the names of the gods, and in every one of them a single place has been scraped away. The marks are not chisel cuts. They are shallow and even, as though scratched with fingernails over a great many years.

Scholars hold three views. One, that it was Birot's old name, scraped off by those who hated the first wrong. Two, that it was Geumeum's, a name that must never be spoken. Three, that it was the name of On itself: that the one body before the parting had a name too, and someone scraped it off for fear that saying it might make the world one again.

Anyone who knows that the oath of the Council of Nations has one seal fewer than it had rulers will know that the habit of leaving a place empty is a very old one in this world. What are we trying not to remember, leaving a place empty? An empty place is the thing remembered longest.
""", regions=["taegyeong", "tarapura", "kasumino"])

# ---------------------------------------------------------------- the first people, told five ways

L("myth_first_people", "myth", 31, "사람의 처음", "How people began",
  "흙, 불티, 정령, 앞 세상의 넋, 뿌리. 사람이 어디서 왔는지 다섯 가지로 말한다.",
  "Clay, sparks, spirits, souls of an earlier world, roots: five tellings of where people came from.",
  """천맥은 말한다. 한울이 별을 던질 때 별에 묻어 있던 하늘의 먼지가 누리의 흙과 섞여 사람이 되었다. 그래서 사람은 땅에 살면서 하늘을 그리워한다. 위를 올려다보는 짐승은 사람뿐이다.

첫불은 말한다. 비롯이 탈 때 튄 불티가 진흙에 떨어져 사람이 되었다. 사람 몸이 따뜻한 것은 그 불티 때문이고, 죽으면 식는 것은 불티가 비롯에게 돌아가기 때문이다.

정령의 노래는 말한다. 사람도 정령이었다. 하늘과 땅의 아이들 가운데 몸을 갖고 싶어 한 아이들이 사람이 되었다. 그래서 사람은 죽으면 다시 정령이 되어 좋아하던 물건에 깃든다. 오래 쓴 칼에 정령이 사는 것은 그 때문이다.

바퀴는 말한다. 사람은 처음 생긴 것이 아니다. 앞 세상에서 살던 넋들이 이번 세상에서 다시 몸을 얻었을 뿐이다. 낯선 곳이 낯익게 느껴지는 것은 앞 세상에서 가 본 곳이기 때문이다.

옛길은 말한다. 사람은 맏이들의 뿌리 끝에서 돋은 싹이다. 그래서 사람은 죽으면 땅에 묻혀야 한다. 뿌리로 돌아가야 하니까.

다섯 이야기는 서로를 틀렸다고 한다. 그러나 장례를 치를 때 대부분의 집안은 다섯 가지를 조금씩 다 한다. 하늘에 빌고, 불을 끄고, 칼을 닦고, 이름을 다음 아이에게 물려주고, 땅에 묻는다.
""",
  """The Sky-Vein says: when Hanul threw down the stars, the dust of the sky clinging to them mixed with Nuri's clay, and that became people. So people live on the ground and long for the sky. No other creature looks up.

The First Fire says: sparks flew as Birot burned, fell into the mud and became people. Our bodies are warm because of that spark, and grow cold in death because the spark goes home to Birot.

The spirit songs say: people were spirits too. Among the children of sky and ground, those who longed for a body became people. So when people die they become spirits again and settle into the things they loved. That is why spirits live in old, much-used swords.

The Wheel says: people did not begin at all. Souls who lived in an earlier world have simply found bodies again in this one. A strange place feels familiar because you went there in a world before.

The Old Roots say: people are shoots sprouted from the root-tips of the Eldest. So the dead must be buried in the ground. They have to go back to the roots.

Each of the five calls the others wrong. Yet when they bury their dead, most households do a little of all five: they pray to the sky, put out the fire, wipe the sword clean, pass the name on to the next child, and lay the body in the earth.
""", known=True)

# ---------------------------------------------------------------- the night Heavenspire broke, as different sources tell it

L("breaking_annals", "myth", 40, "깨진 밤: 천원 실록", "The breaking, in the Cheonwon annals",
  "실록은 '역적의 술수'라 적는다. 그 밤의 쪽은 세 장이 비어 있다.",
  "The annals blame \"the arts of traitors\". Three pages for that night are blank.",
  """천원 실록 난세 원년 봄의 기록은 짧다. "검은 달이 떴다. 역적의 술수로 천추가 상하였다. 황상께서 크게 슬퍼하셨다." 역적이 누구인지는 적혀 있지 않다. 그리고 그 바로 다음 세 장이 비어 있다. 찢긴 것이 아니라 처음부터 비워 둔 것이다.

실록은 그 뒤로 십 년 동안 역적을 여러 번 바꾼다. 처음에는 검은 달 교단, 다음에는 카람사르의 첩자, 그다음에는 세 가문 가운데 실록을 쓰지 않은 두 가문. 실록을 쓰는 가문이 바뀔 때마다 역적도 바뀌었다.

천원의 늙은 사관 하나는 물러나며 이렇게 말했다고 한다. "빈 세 장이 실록에서 가장 정직한 쪽이다."
""",
  """The Cheonwon annals for the spring of the first year of Strife are brief: "The black moon rose. By the arts of traitors, Heavenspire was harmed. His Majesty grieved greatly." Who the traitors were is not written. And the three pages straight after are blank. Not torn out: left empty from the first.

Over the next ten years the annals change their traitors several times: first the Black Moon, then Karamsar's spies, then whichever two of the three great houses were not the ones writing the annals. Every time the house holding the brush changed, so did the traitors.

One old Cheonwon chronicler, on retiring, is said to have remarked: "Those three blank pages are the most honest in the annals."
""", cultures=["cheonwon"], faiths=["skyvein"], account_of="night_scattered",
  source=("『천원 실록』. 천원 황실 사관이 쓰는 나라의 공식 기록. 난세 뒤로는 세 가문 가운데 태경을 쥔 가문이 사관을 둔다.",
          "The Cheonwon Annals, the realm's official record kept by the imperial chroniclers. Since the Strife, whichever of the three houses holds Taegyeong appoints the chroniclers."))

L("breaking_sermon", "myth", 41, "깨진 밤: 두 번째 새벽", "The breaking, as the second dawn",
  "첫불의 설교자들은 그 밤을 사슬이 끊긴 밤이라 부른다.",
  "The preachers of the First Fire call it the night the chain was cut.",
  """로엔가르드 대성당의 젊은 설교자들은 금지된 설교를 한다. "그 밤 하늘이 땅을 쥐고 있던 사슬이 끊어졌다. 검은 달은 비롯의 눈꺼풀이었다. 처음의 불이 다시 눈을 떴다."

교단의 원로들은 이 설교를 싫어한다. 천원과 맺은 오랜 약속 때문이기도 하고, 이 설교가 옳다면 천추를 다시 세우려는 일은 신을 거스르는 일이 되기 때문이다. 그런데 교단은 별조각을 모아 동방 원정을 떠나자고 한다. 사슬을 끊은 쪽이 사슬 조각을 모으는 이유를 원로들은 설명하지 못한다.

카람사르의 불 사제들은 같은 밤을 두고 정반대로 설교한다. "도둑맞은 불이 도둑에게 돌아간 밤"이라고. 누가 도둑인지는 늘 설교하는 쪽의 반대편이다.
""",
  """The young preachers of Loengard Cathedral give a forbidden sermon: "That night the chain by which the sky held the ground was cut. The black moon was Birot's eyelid. The First Fire opened its eyes again."

The elders of the Order dislike this sermon, partly because of the old pact with Cheonwon, and partly because if it is true, raising Heavenspire again would be going against god. Yet the Order still calls for an eastern crusade to gather the shards. Why the side that cut the chain should gather up its links, the elders cannot explain.

Karamsar's fire-priests preach the very opposite about the same night: "the night the stolen fire went back to the thief". Who the thief is always depends on who is preaching.
""", cultures=["eldmark", "karamsar"], faiths=["firstfire"], account_of="night_scattered",
  source=("로엔가르드 대성당 뒷골목에서 베껴 돌리는 설교문. 교단은 이것을 공식 가르침이라 인정하지 않는다.",
          "A sermon copied and passed round the back lanes of Loengard Cathedral. The Order does not own it as its teaching."))

L("breaking_logs", "myth", 42, "깨진 밤: 별의 학당 관측 일지", "The breaking, in the Star Academy's logs",
  "천추의 울림은 사십 년 전부터 낮아지고 있었다. 그 일지는 봉인되었다.",
  "Heavenspire's hum had been falling for forty years. The logs were sealed.",
  """미르자반 별의 학당은 삼백 년 동안 천추의 울림을 재 왔다. 우물 바닥에 귀를 대면 멀리 태경의 축이 우는 소리가 들렸고, 학당은 그 높낮이를 날마다 적었다.

일지에 따르면 울림은 난세 전 사십 년쯤부터 조금씩 낮아졌다. 해마다 머리카락 한 올 굵기만큼. 깨지기 전 마지막 해에는 거의 들리지 않았다. 학당은 이것을 천원에 세 번 알렸다. 세 번 다 답이 없었다. 깨진 밤 뒤에 천원의 사신이 와서 일지를 봉인해 갔다.

봉인되기 전에 베낀 사본이 학당 어딘가에 남아 있다고 학생들은 수군댄다. 그 사본에 따르면 천추는 누가 깨뜨리기 전에 이미 죽어 가고 있었다. 그렇다면 깨진 밤에 일어난 일은 죽음인가, 아니면 누군가 죽어 가는 것을 놓아준 것인가.
""",
  """For three hundred years Mirzavan's Star Academy measured the hum of Heavenspire. Put an ear to the bottom of the well and you could hear the far-off axle in Taegyeong singing, and the Academy wrote down its pitch every day.

By the logs, the hum began to fall about forty years before Strife, by a hair's breadth each year. In the last year before the breaking it could barely be heard. The Academy told Cheonwon three times and never had an answer. After the night of the breaking, an envoy from Cheonwon came and carried the logs away under seal.

Students whisper that a copy made before the sealing survives somewhere in the Academy. By that copy, Heavenspire was dying before anyone broke it. If so, was what happened that night a death, or did someone let go of something already dying?
""", cultures=["misttower", "karamsar"], regions=["mirzavan"], faiths=["wheel"], account_of="night_scattered",
  source=("별의 학당 관측 일지의 사본이라는 것. 진짜인지 아무도 확인하지 못했다. 학당은 사본이 있다는 것조차 부인한다.",
          "What is said to be a copy of the Star Academy's observation logs. Nobody has confirmed it is genuine; the Academy denies a copy even exists."))

L("breaking_tide", "myth", 43, "깨진 밤: 물님 노래", "The breaking, in the tide hymns",
  "그 밤 바다는 밤새 뒤로 물러났다. 갯벌에서 무언가가 걸어 나왔다.",
  "That night the sea drew back until morning, and something walked out across the flats.",
  """해인의 노래 가운데 그 밤을 부르는 대목은 하나뿐이다.

"달이 눈을 감았네. 물님이 숨을 들이쉬었네. 바다가 뒤로, 뒤로, 갯벌이 하늘만큼 넓었네. 갯벌 끝에서 누가 걸어왔네. 발자국은 뭍으로 가고, 돌아오지 않았네."

해인은 그 대목을 부를 때 목소리를 낮춘다. 누가 걸어왔는지 물으면 노래하는 사람마다 다르게 답한다. 물님의 궁에 살던 죽은 이라고도 하고, 오래 잠들었던 맏이라고도 하고, 그냥 길손이라고도 한다. 다만 모두가 같은 것을 하나 말한다. 그 발자국은 태경 쪽으로 나 있었다.
""",
  """Among the Haein hymns there is only one verse about that night:

"The moon shut its eye. The Tide-Lord caught its breath. Back went the sea, and back, and the flats lay wide as the sky. Out of the end of the flats someone came walking. The footprints went inland, and never came back."

The Haein lower their voices when they sing it. Ask who came walking and every singer answers differently: one of the dead from the Tide-Lord's palace, one of the Eldest long asleep, or simply Gilson. But all of them say one thing alike: the footprints led towards Taegyeong.
""", people="haein", faiths=["spiritways"], account_of="night_scattered", source=SRC_SPIRIT)

L("breaking_wheel", "myth", 44, "깨진 밤: 바퀴가 일찍 돌았다", "The breaking: the wheel turned early",
  "『굴림경』의 여백에 한 줄이 더해졌다. '누군가 손을 댔다.'",
  "A line was added in the margin of the Sutra: \"Someone laid a hand on it.\"",
  """타라푸라 수레바퀴 사원의 청동 바퀴는 바람 없이 돈다. 그 바퀴가 그 밤 한 번 멈췄다가, 거꾸로 반 바퀴를 돌고, 다시 제 방향으로 돌기 시작했다고 사원은 적었다.

사원의 늙은 스승들은 이것을 바퀴의 끝이 앞당겨졌다는 뜻으로 읽는다. 하늘과 땅이 다시 붙는 날이 제때보다 먼저 오고 있다는 것이다. 그렇다면 천추를 다시 세우는 일은 그날을 더 앞당기는 일인가, 늦추는 일인가. 사원 안에서도 답이 갈린다.

사원은 한 가지를 확신한다. 바퀴는 손으로 돌릴 수 없다. 그런데 누군가 돌렸다. 사원은 지금 그 손을 찾고 있다. 찾으면 섬길지, 벌할지는 정하지 않았다.
""",
  """The bronze wheel of the Wheel Temple at Tarapura turns without wind. That night, the temple wrote, it stopped once, turned half a turn backwards, and then began to turn the right way again.

The temple's old masters read this to mean that the end of the turn has been brought forward: the day sky and ground press together again is coming before its time. In which case, would raising Heavenspire again bring that day nearer, or hold it off? Even inside the temple, the answers are split.

The temple is sure of one thing: a wheel cannot be turned by hand. Yet someone turned it. The temple is looking for that hand now. Whether to worship it or punish it once found, it has not decided.
""", cultures=WHEEL, faiths=["wheel"], regions=["tarapura"], account_of="night_scattered", source=SRC_WHEEL)

# ---------------------------------------------------------------- the star-iron of Heavenspire: whose body was it?

L("star_iron_needle", "myth", 50, "별쇠: 한울의 바늘", "The star-iron: Hanul's needle",
  "천맥은 별쇠를 한울이 마지막 땀을 뜨라고 내려보낸 바늘이라 한다.",
  "The Sky-Vein holds the star-iron was the needle Hanul sent down for the last stitch.",
  """『천문유기』는 기 현이 캐낸 쇳덩이를 '하늘이 내린 바늘'이라 부른다. 아홉 별은 상처를 꿰맨 바늘이었고, 그 가운데 하나가 끝내 땅에 박힌 채 남아 있다가 천명을 받을 사람을 기다렸다는 것이다. 기 현이 그 쇠를 찾은 것은 우연이 아니라 하늘이 그를 고른 증거라고, 천원의 사관들은 적는다.

그래서 천원에서 별쇠는 신성하다. 별쇠로 만든 것은 무엇이든 황실의 것이다. 대장장이가 별쇠 조각을 몰래 녹이면 목이 달아났다. 천추가 깨진 뒤에 별조각을 쥔 나라들을 천원이 '바늘 도둑'이라 부르는 것도 이 때문이다.
""",
  """The Testament of the Heavens calls the lump of iron Gi Hyeon dug up "the needle the sky let down". The nine stars were needles that stitched the wound, and one of them stayed lodged in the ground, waiting for the one who would be given the Mandate. That Gi Hyeon found it was no accident, Cheonwon's chroniclers write, but proof the sky had chosen him.

So in Cheonwon star-iron is holy. Anything made of it belongs to the throne, and a smith caught melting a scrap of it in secret lost his head. It is also why Cheonwon calls the realms that took up the shards after the breaking "needle thieves".
""", cultures=SKY, faiths=["skyvein"], account_of="founding", source=SRC_SKY)

L("star_iron_bone", "myth", 51, "별쇠: 비롯의 뼈", "The star-iron: Birot's bone",
  "첫불의 이단 설교자들은 별쇠가 제 몸을 태운 비롯의 남은 뼈라고 한다.",
  "Heretic preachers of the First Fire say the star-iron was what was left of Birot's bones.",
  """첫불 교단이 공식으로 가르치지 않는 이야기가 있다. 비롯이 제 몸을 다 태웠을 때 타지 않고 남은 것이 있었다. 뼈였다. 뼈는 너무 뜨거워서 땅에 떨어진 뒤에도 천 년 동안 식지 않았고, 식은 다음에는 세상에서 가장 단단한 쇠가 되었다.

이 이야기가 옳다면 천추는 해방자의 뼈로 만든 사슬이었다. 하늘을 다시 땅에 묶으려고 비롯의 뼈를 벼린 것이다. 이단 설교자들은 이것을 '가장 큰 모독'이라 부르며, 천추가 깨진 것은 뼈가 스스로 사슬이기를 거부했기 때문이라고 한다.

교단은 이 이야기를 금했다. 그러나 엘드마르크의 대장장이 길드는 지금도 별쇠를 다루기 전에 불 앞에서 고개를 숙인다. 무엇에게 숙이는지는 묻지 않는 것이 예의다.
""",
  """There is a tale the Order of the First Fire does not teach. When Birot had burned its whole body away, something was left unburned: bone. It was so hot that it lay a thousand years on the ground without cooling, and when at last it cooled it had become the hardest iron in the world.

If that is true, Heavenspire was a chain forged from the liberator's own bones, made to bind the sky to the ground again. The heretic preachers call this "the greatest blasphemy", and say Heavenspire broke because the bone itself refused to be a chain.

The Order has forbidden the tale. Yet the smiths' guild of Eldmark still bows before the fire before it works star-iron. To what, it is polite not to ask.
""", cultures=FIRE, faiths=["firstfire"], account_of="founding", source=SRC_FIRE)

L("star_iron_tooth", "myth", 52, "별쇠: 맏이의 이빨", "The star-iron: an Eldest's tooth",
  "돌메는 별쇠가 하늘에서 떨어진 것이 아니라 땅속에서 파낸 것이라 한다.",
  "The Dolme say the star-iron did not fall from the sky; it was dug out of the ground.",
  """돌메의 새김은 짧다. "기 현은 하늘을 올려다보지 않았다. 땅을 팠다." 돌메에 따르면 별쇠는 떨어진 별이 아니라 깊이 잠든 맏이의 이빨이다. 맏이들이 위로 파 올라오던 시절에 빠진 이빨이 흙 속에 남아 쇠처럼 굳었다.

천원의 기록도 기 현이 쇳덩이를 '캐냈다'고 적는다. 하늘에서 떨어진 것을 왜 캐야 했는가. 돌메 노인들은 이 대목을 짚으며 웃는다. 그리고 천추가 깨진 밤 대륙이 흔들린 것은, 이빨을 빼앗긴 맏이가 그 자리를 혀로 더듬었기 때문이라고 한다.

돌메가 맥짐승에게 길을 비키는 것과 같은 까닭으로, 돌메는 별조각을 탐내지 않는다. 남의 이빨을 목에 걸고 다니는 겨레는 없다.
""",
  """The Dolme carving is brief: "Gi Hyeon did not look up at the sky. He dug." By the Dolme account the star-iron was no fallen star but the tooth of an Eldest sunk deep in sleep, lost back when the Eldest dug their way upwards, and left in the soil to harden like iron.

Cheonwon's own records say Gi Hyeon "dug up" the lump of iron. Why dig for something that fell from the sky? Old Dolme point at that line and laugh. And the continent shook on the night Heavenspire broke, they say, because an Eldest robbed of a tooth was feeling the gap with its tongue.

For the same reason they step aside for vein-beasts, the Dolme do not covet the shards. No people goes about with someone else's tooth on a string round its neck.
""", cultures=ROOTS, people="dolme", faiths=["oldroots"], account_of="founding", source=SRC_ROOTS)

L("star_iron_dark", "myth", 53, "별쇠: 쇠가 아닌 것", "The star-iron: not iron at all",
  "그늘의 쪽지는 별쇠가 빛을 붙잡아 두는 그믐의 한 조각이었다고 한다.",
  "The Unlit leaflet says the star-iron was a sliver of Geumeum that holds light fast.",
  """쪽지는 묻는다. 별쇠는 왜 어둠 속에서 빛나지 않는가. 맥정은 숨 쉬듯 빛나는데, 별쇠는 맥을 수천 해 품고도 검다. 쪽지의 답은 이렇다. 별쇠는 쇠가 아니다. 그믐의 한 조각이다. 빛을 내보내지 않고 붙잡아 두는 어둠이다.

그러므로 천추는 대륙의 맥을 한 줄로 묶은 것이 아니라, 대륙의 맥을 삼키고 있었다. 지진이 멎은 것은 땅이 잠잠해져서가 아니라 땅이 숨을 빼앗겨서였다. 삼백 년 동안 하늘이 한 치씩 내려앉은 것은 그 어둠이 무거워졌기 때문이다.

쪽지의 이 대목은 앞뒤가 맞지 않는다고 학자들은 말한다. 그믐을 섬긴다는 교단이 그믐의 조각을 놓아 버렸다는 것이니까. 쪽지는 그 물음에도 답한다. "우리는 그믐을 섬기지 않는다. 그믐이 거절한 것을 함께 거절할 뿐이다. 하나가 되는 것, 그것이 그믐의 조각이라 해도."
""",
  """The leaflet asks: why does star-iron not glow in the dark? Veinstone glows as if breathing, yet star-iron stays black though it has held the Maek for thousands of years. Its answer: star-iron is not iron. It is a sliver of Geumeum, a dark that does not let light out but holds it fast.

Heavenspire, then, did not bind the continent's Maek into one line. It was swallowing it. The earthquakes stopped not because the ground grew calm but because the ground had its breath taken. For three hundred years the sky sank a hand's breadth lower each year because that dark was growing heavy.

Scholars say this passage does not hold together: a cult said to serve Geumeum let go of a piece of Geumeum. The leaflet answers that too. "We do not serve Geumeum. We only refuse, with it, what it refused: becoming one. Even when the one is a piece of Geumeum."
""", regions=["black_vale"], faiths=["unlit"], account_of="founding", source=SRC_UNLIT)

# ---------------------------------------------------------------- death and the seasons

L("myth_first_death", "myth", 32, "첫 죽음", "The first death",
  "처음에는 아무도 죽지 않았다. 누가 죽음을 들여왔는지, 믿음마다 범인이 다르다.",
  "At first nobody died. Every faith names a different culprit for bringing death in.",
  """처음 사람들은 죽지 않았다. 늙지도 않았다. 그런데 세상이 좁아졌다. 하늘과 땅 사이의 틈은 넓지 않았고, 사람은 자꾸 늘었다. 그때 처음으로 누군가가 죽었다. 그가 누구였는지는 아무도 기억하지 못하고, 누가 그를 데려갔는지는 믿음마다 다르게 말한다.

천맥은 벼리가 데려갔다고 한다. 그물이 너무 무거워져서 코 하나를 풀었다고. 그래서 천원의 장례에서는 그물을 한 코 끊는다. 첫불은 비롯의 불티가 제 집으로 돌아가고 싶어 했다고 한다. 정령의 노래는 사람이 스스로 원했다고 한다. 다시 정령이 되어 좋아하던 물건에 깃들고 싶어서. 바퀴는 죽음이 처음부터 있었고 사람들이 잊고 있었을 뿐이라 한다. 옛길은 맏이들이 외로워서 불렀다고 한다.

검은 달의 쪽지만은 다르게 말한다. 첫 죽음은 그믐이 준 선물이라고. 죽음이 없으면 틈은 가득 차고, 가득 찬 틈은 다시 온이 된다. 죽는 자가 있어야 세상이 하나로 닫히지 않는다.

어느 이야기를 믿든 장례에서 하는 말은 같다. "먼저 가서 자리를 봐 두게."
""",
  """At first people did not die, nor did they grow old. But the world grew crowded. The gap between sky and ground was never wide, and people kept increasing. Then, for the first time, someone died. Nobody remembers who it was, and every faith tells a different tale of who took them.

The Sky-Vein says Byeori took them: the net had grown too heavy, so it untied one mesh. That is why a Cheonwon funeral cuts one mesh of a net. The First Fire says Birot's spark longed to go home. The spirit songs say people wished it themselves, to become spirits again and settle into the things they loved. The Wheel says death was always there and people had simply forgotten it. The Old Roots say the Eldest were lonely and called them down.

Only the Black Moon's leaflet tells it otherwise. The first death was Geumeum's gift. Without death the gap fills up, and a gap filled up becomes On again. Someone must die, or the world closes into one.

Whichever tale they believe, the words said at a funeral are the same: "Go on ahead and keep a place for us."
""", known=True)

L("myth_seasons", "myth", 33, "신들의 편 가르기", "How the gods took sides",
  "계절이 바뀌는 것은 신들이 해마다 하늘 편과 땅 편을 바꾸기 때문이라 한다.",
  "The seasons turn, they say, because every year the gods change sides between sky and ground.",
  """갈라짐 뒤에 신들은 편을 갈랐다. 바람지기와 볕은 하늘 편에, 뫼어미와 잎새는 땅 편에, 물마루는 어느 편도 들지 않고 둘 사이에 누웠다. 수레는 심판을 맡았고, 벼리는 두 편 사이에 줄을 맸으며, 길손은 양쪽을 오가며 거짓말을 했다.

봄에는 잎새가 하늘 쪽으로 넘어가 싹이 하늘을 향해 오른다. 여름에는 볕이 땅으로 내려와 들판을 데운다. 가을에는 바람지기가 땅의 열매를 하늘로 날려 보내려다 떨어뜨리고, 겨울에는 모두가 제자리로 돌아가 서로를 노려본다. 그래서 겨울이 춥다.

전쟁이 겨울에 멎고 봄에 다시 일어나는 것도 이 때문이라고 늙은 병사들은 말한다. 신들이 서로 노려보는 동안에는 사람도 숨을 죽인다. 신들이 편을 바꾸기 시작하면 사람도 깃발을 든다.
""",
  """After the parting the gods took sides. Baramjigi and Byeot stood with the sky, Moe-eomi and Ipsae with the ground, and Mulmaru took no side but lay down between them. Sure kept the score, Byeori tied a cord between the two sides, and Gilson went back and forth telling lies to both.

In spring Ipsae crosses over to the sky's side, and the shoots climb skywards. In summer Byeot comes down to the ground and warms the fields. In autumn Baramjigi tries to blow the ground's fruit up into the sky and drops it, and in winter everyone goes back to their places and glares at one another. That is why winter is cold.

That, say old soldiers, is also why wars stop in winter and start again in spring. While the gods glare at one another, people hold their breath too. When the gods begin to change sides, people take up their banners.
""", known=True)
