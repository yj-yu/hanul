# Folktales told by hearths, ferries and market steps (설화): goblins who wrestle at night, fox spirits and their beads,
# grateful magpies and swallows, dragon kings under the sea, mountain gods by ponds, heavenly weavers, wronged ghosts.
# The motifs are old public folklore shared across the eastern lands; every place, name and ending here is this
# world's own. Category "folktale". A hero learns one by standing in its regions or by hearing it told in a scene
# of the town or the road (the encounters at the bottom, effect kind "lore").
from common import L, ENC, loc, cid

T = [
  ("goblin_wrestling", ("beomgol", "solbeol"), "도깨비 씨름", "Wrestling the goblin",
   "범골 고갯마루에서 도깨비가 나그네에게 씨름을 청한다. 왼다리를 걸어야 이긴다.", "On the Beomgol pass a goblin challenges travellers to wrestle. Hook its left leg to win.",
   "범골 고갯마루에는 달 없는 밤마다 키가 장대만 한 사내가 나와 씨름을 청한다. 지면 새벽까지 업혀 고개를 오르내려야 하고, 이기면 사내는 웃으며 사라진다. 숯장수 덕구는 열 번을 지고 열한 번째에 할머니의 말을 떠올렸다. '도깨비는 다리 하나가 헛다리다. 왼쪽을 걸어라.'\n\n덕구가 왼다리를 걸자 사내는 맥없이 넘어졌다. 날이 밝아 보니 덕구가 끌어안고 있던 것은 피 묻은 낡은 빗자루 하나였다. 범골 사람들은 지금도 헌 빗자루를 함부로 버리지 않고, 태워서 보낸다. 덕구는 그 뒤로 씨름판마다 왼다리 걸기만 썼고, 고개 너머 장에서는 그를 '헛다리 덕구'라 불렀다.",
   "On the Beomgol pass, on moonless nights, a man tall as a pole comes out and asks travellers to wrestle. Lose and you must carry him up and down the pass till dawn; win and he laughs and is gone. Deokgu the charcoal seller lost ten times; on the eleventh he remembered his grandmother: 'A goblin has one false leg. Hook the left.'\n\nWhen Deokgu hooked the left leg the man went down without a fight. At daybreak what Deokgu held in his arms was an old broom stained with blood. Beomgol folk still never throw out a worn broom; they burn it and send it off. Deokgu used nothing but the left hook in every ring after, and the market over the pass called him 'False-leg Deokgu'."),
  ("goblin_club", ("hwayangseong", "nakunseong"), "도깨비 방망이와 혹", "The goblin's club and the lump",
   "노래 잘하는 혹부리 영감은 노래 주머니를 팔고 도깨비 방망이를 얻었다.", "An old man with a lump on his cheek sold his 'song pouch' to goblins for a magic club.",
   "화양성 밖 빈 사당에서 비를 피하던 혹부리 영감이 심심해서 노래를 불렀다. 그러자 도깨비들이 몰려와 물었다. '그 고운 소리는 어디서 나오오?' 영감은 얼떨결에 볼의 혹을 가리켰다. 도깨비들은 혹을 떼어 가고 금은이 나오는 방망이를 두고 갔다.\n\n이 말을 들은 이웃 혹부리가 사당에 가서 목청을 뽑았다. 도깨비들은 화를 냈다. '지난번 노래 주머니는 가짜였다!' 그리고 먼저 떼어 간 혹마저 그의 다른 볼에 붙여 주었다. 천원 장터의 이야기꾼들은 이 대목에서 늘 웃음을 받는다. 그리고 꼭 덧붙인다. '방망이는 두드릴 때 욕심을 빼고 두드려야 한다.'",
   "An old man with a lump on his cheek, sheltering from rain in an empty shrine outside Hwayangseong, sang to pass the time. Goblins crowded in: 'Where does that lovely sound come from?' Flustered, he pointed at his lump. The goblins took it off and left him a club that knocks out gold and silver.\n\nHearing this, a neighbour with a lump went to the shrine and sang his loudest. The goblins were furious: 'That last song pouch was a fake!' and stuck the first lump onto his other cheek. Cheonwon's market storytellers always get a laugh here, and always add: 'Knock the club with the greed knocked out of you first.'"),
  ("magpie_bell", ("baramjae",), "종을 울린 까치", "The magpies who rang the bell",
   "선비가 구렁이에게서 까치 새끼를 구했다. 그날 밤 빈 절의 종이 세 번 울렸다.", "A scholar saved magpie chicks from a serpent. That night the bell of an empty temple rang three times.",
   "바람재를 넘던 선비가 나무 위 까치 둥지를 노리는 구렁이를 화살로 쏘았다. 날이 저물어 산중 외딴집에 묵었는데, 고운 여인이 상을 차려 주었다. 한밤에 선비가 숨이 막혀 깨니, 여인이 구렁이가 되어 그를 감고 있었다. '내 짝을 죽였으니 너도 죽어야 한다. 다만 저 빈 절의 종이 새벽 전에 세 번 울리면 놓아주마.'\n\n종을 칠 사람은 아무도 없었다. 그런데 새벽 직전, 산 위에서 종소리가 세 번 울렸다. 구렁이는 사라졌다. 날이 밝아 선비가 절에 올라가 보니 종 아래 까치 두 마리가 머리가 깨진 채 죽어 있었다. 한뫼 사람들은 까치가 집 앞에서 울면 좋은 손님이 온다고 믿고, 바람재 절의 종은 지금도 까치를 새긴 당목으로 친다.",
   "A scholar crossing Baramjae shot a serpent that was going for a magpie nest. At dusk he lodged at a lonely house in the hills where a lovely woman set his table. At midnight he woke choking: she had become a serpent coiled around him. 'You killed my mate, so you must die. But if the bell of the empty temple rings three times before dawn, I will let you go.'\n\nThere was no one to ring it. Yet just before dawn the bell rang three times on the mountain, and the serpent was gone. In the morning the scholar climbed to the temple and found two magpies dead beneath the bell, their heads broken. Hanmoe folk believe a magpie calling at the door means a good guest is coming, and the Baramjae temple bell is still struck with a beam carved with magpies."),
  ("sun_moon_siblings", ("nunsuri", "huinmoe"), "해와 달이 된 오누이", "The siblings who became sun and moon",
   "떡 하나 주면 안 잡아먹지. 호랑이는 고개마다 어머니를 기다렸다.", "'Give me a rice cake and I won't eat you.' The tiger waited for the mother at every pass.",
   "눈수리 너머 장에 떡을 팔러 간 어머니가 고개 열을 넘어 돌아오는 길이었다. 첫 고개에서 호랑이가 나와 말했다. '떡 하나 주면 안 잡아먹지.' 떡이 다 떨어지자 호랑이는 어머니를 삼키고, 어머니의 옷을 입고 오누이의 집 문을 두드렸다. 문틈으로 내민 손에 털이 숭숭했다.\n\n오누이는 뒷문으로 나와 우물가 버드나무에 올랐다. 호랑이가 도끼로 나무를 찍으며 올라오자 누이가 하늘에 빌었다. '살리시려거든 새 동아줄을, 죽이시려거든 썩은 동아줄을 내려 주소서.' 오누이는 새 줄을 타고 올라가 오빠는 달이, 누이는 해가 되었다. 썩은 줄을 잡은 호랑이는 수수밭에 떨어졌다. 그래서 한뫼의 수숫대는 지금도 붉다. 누이는 밤이 무서워 해가 되었고, 사람들이 쳐다보는 게 부끄러워 눈부시게 빛난다고 한다.",
   "A mother who had gone over Nunsuri to sell rice cakes at market was coming home across ten passes. At the first pass a tiger appeared: 'Give me a rice cake and I won't eat you.' When the cakes ran out it swallowed her, put on her clothes and knocked at her children's door. The hand pushed through the gap was thick with fur.\n\nThe brother and sister slipped out the back and climbed the willow by the well. As the tiger hacked its way up with an axe, the sister prayed: 'If you would save us, send down a new rope; if you would have us die, a rotten one.' They climbed the new rope; the brother became the moon and the sister the sun. The tiger caught the rotten rope and fell into a sorghum field, which is why Hanmoe sorghum stalks are still red. The sister, afraid of the dark, took the sun, and shines so bright because she is shy of being looked at."),
  ("magpie_bridge", ("cheonghahyeon", "yeonghahyeon", "hansuhyeon"), "까막까치 다리", "The bridge of crows and magpies",
   "별강 양쪽의 소 치는 이와 베 짜는 이는 한 해에 하룻밤만 만난다.", "The herder and the weaver on either side of the Star River meet one night a year.",
   "하늘의 별강 동쪽에는 소 치는 목동이, 서쪽에는 하늘 옷감을 짜는 직녀가 살았다. 둘은 혼인한 뒤 너무 좋아 소도 베틀도 버려 두었고, 하늘 임금은 둘을 강 양편으로 갈라놓았다. 강은 너무 넓어 서로 부르는 소리도 닿지 않았다.\n\n이를 딱하게 여긴 땅의 까마귀와 까치들이 한 해에 한 번, 일곱째 달 일곱째 밤에 하늘로 올라가 머리를 맞대어 다리를 놓는다. 그날 내리는 비는 둘이 만나 우는 눈물이고, 다음 날 내리는 비는 헤어져 우는 눈물이다. 청하현 사람들은 그 무렵 까치 머리가 벗겨져 있으면 다리를 놓고 왔다고 말한다. 직녀를 닮으라고 여자아이들은 그날 밤 별에 바느질 솜씨를 빈다.",
   "East of the Star River in the sky lived a herder of oxen, and west of it a weaver who wove the heavens' cloth. Once married they were so happy they let oxen and loom go untended, and the King of Heaven parted them to the two banks. The river was so wide not even their calls could cross.\n\nPitying them, the crows and magpies of the earth fly up once a year, on the seventh night of the seventh month, and lay their heads together to make a bridge. Rain that night is the tears of their meeting; rain the next day, of their parting. In Cheongha county people say a magpie with a bald crown around then has been to make the bridge. Girls ask the stars that night for the weaver's skill with a needle."),
  ("feather_robe", ("birchglade", "dawnspring", "solbeol"), "깃옷을 감춘 나무꾼", "The woodcutter who hid the feather robe",
   "사슴을 숨겨 준 나무꾼은 연못에서 목욕하는 선녀의 깃옷을 감췄다.", "A woodcutter who hid a deer was told to hide a heavenly maiden's feather robe at the pond.",
   "솔바람 큰숲의 나무꾼이 사냥꾼에게 쫓기는 사슴을 나뭇단 속에 숨겨 주었다. 사슴이 말했다. '보름날 새벽샘에 하늘 사람들이 목욕하러 내려옵니다. 깃옷 하나를 감추되, 아이 셋을 낳기 전에는 절대 돌려주지 마십시오.' 나무꾼은 그대로 했고, 하늘로 돌아가지 못한 막내 선녀는 그의 아내가 되었다.\n\n아이 둘을 낳았을 때 아내가 깃옷을 한 번만 보여 달라고 졸랐다. 나무꾼이 꺼내 주자 아내는 아이 하나씩 양팔에 안고 하늘로 날아갔다. 팔이 둘뿐이라 셋이었다면 못 갔을 것이다. 솔바람 사람들은 이 이야기를 들으면 '약속은 끝까지'라고 말하고, 새벽샘에서는 지금도 보름 새벽에 물을 긷지 않는다.",
   "A woodcutter of the Solbaram greatwood hid a deer fleeing a hunter in his bundle of sticks. The deer said: 'On the full moon the people of heaven come down to bathe at Dawnspring. Hide one feather robe, and never give it back before you have three children.' He did so, and the youngest maiden, unable to fly home, became his wife.\n\nWhen they had two children she begged to see the robe just once. He brought it out, and she flew up to heaven with a child in each arm. With only two arms she could not have gone had there been three. Solbaram folk say 'a promise to the end' when they hear it, and no one draws water at Dawnspring on a full-moon dawn."),
  ("rabbit_liver", ("namapalace", "conchisle", "coralpoint"), "간을 두고 온 토끼", "The rabbit who left its liver ashore",
   "병든 용왕에게 토끼 간이 약이라 했다. 자라는 토끼를 바닷속 궁으로 꾀어 왔다.", "A sick dragon king needed a rabbit's liver; the turtle lured a rabbit to the palace under the sea.",
   "해인 조수궁 깊은 곳의 용왕이 병들자, 의원 물고기가 말했다. '뭍의 토끼 간만이 약입니다.' 아무도 나서지 않을 때 늙은 자라가 등껍질을 두드리며 갔다. 자라는 산기슭의 토끼에게 바닷속 궁의 벼슬과 산해진미를 늘어놓았고, 토끼는 자라 등에 올라탔다.\n\n궁에 닿아서야 토끼는 사정을 알았다. 토끼는 눈 하나 깜짝하지 않고 말했다. '아이고, 저는 간을 꺼내 바위에 말려 두고 다니는 짐승입니다. 오늘 아침 산 바위에 널어 두고 왔지요.' 용왕은 자라를 시켜 토끼를 다시 뭍에 데려다주게 했다. 뭍에 내린 토끼는 깡충 뛰며 외쳤다. '간을 빼 놓고 다니는 짐승이 어디 있느냐!' 해인 사람들은 이 이야기를 자기들 이야기라 하면서도, 끝에서는 꼭 토끼 편을 든다.",
   "When the dragon king deep in the Haein Tidecourt fell sick, the physician fish said: 'Only a land rabbit's liver will cure him.' When no one would go, an old turtle thumped its shell and went. It promised a rabbit on the hillside a post at the sea palace and every delicacy of land and sea, and the rabbit climbed on its back.\n\nOnly at the palace did the rabbit learn why. Without a blink it said: 'Oh dear, I am a beast that takes out its liver and dries it on a rock. I spread it on a hill rock just this morning.' The dragon king had the turtle carry it back. Ashore, the rabbit hopped away crying: 'What beast goes about without its liver?' The Haein call this their own story, yet at the end they always side with the rabbit."),
  ("fox_bead", ("foxmarket", "moonlane", "foxquay"), "여우 구슬", "The fox bead",
   "서당 가는 길의 고운 아이가 입맞춤으로 소년의 기운을 빨았다. 구슬을 삼키면 하늘과 땅을 안다.", "A lovely girl on the way to school drew a boy's strength with a kiss. Swallow her bead and you know heaven and earth.",
   "여우비 장터의 서당 소년이 날마다 고갯길에서 고운 아이를 만났다. 아이는 입을 맞추며 입속의 구슬을 소년 입에 넣었다 도로 가져갔고, 소년은 날로 야위었다. 훈장이 말했다. '다음에는 그 구슬을 삼키고, 삼키거든 하늘부터 보아라. 그러면 하늘의 일을 다 알 것이다.'\n\n소년은 구슬을 삼켰다. 아이는 꼬리 아홉 달린 여우가 되어 달아났다. 그런데 소년은 너무 놀라 하늘 대신 땅을 보았다. 그래서 그는 하늘의 이치는 모르고 땅의 일만 훤히 알았다. 그는 훗날 이 땅에서 가장 이름난 풍수가 되었다고 한다. 여우비 상인들은 이 이야기를 하며 웃는다. '그래서 장사꾼은 땅만 보고 사는 거지.' 여우 겨레는 이 이야기를 좋아하지 않는다.",
   "A schoolboy of the Yeoubi markets met a lovely girl on the hill road every day. She kissed him, slipped the bead in her mouth into his and took it back, and he wasted day by day. His teacher said: 'Next time swallow the bead, and when you do, look first at the sky. Then you will know all the matters of heaven.'\n\nThe boy swallowed it and the girl fled as a nine-tailed fox. But in his fright he looked at the ground instead of the sky, so he never knew the ways of heaven, only the matters of the earth, and became, they say, the most famous geomancer in the land. Yeoubi merchants laugh as they tell it: 'That's why traders live looking at the ground.' The fox people do not care for this story."),
  ("tiger_persimmon", ("dolgol", "beomgol"), "호랑이와 곶감", "The tiger and the dried persimmon",
   "우는 아기는 호랑이가 온다 해도 그치지 않았다. 곶감 소리에 울음을 그치자 호랑이는 곶감을 가장 무서운 것으로 알았다.", "A crying baby would not stop for 'the tiger is coming', but hushed at 'a dried persimmon'. The tiger decided persimmons were the most terrible thing alive.",
   "돌골 외딴집 창밖에 호랑이가 와 엿듣고 있었다. 아기가 밤새 울자 어머니가 '호랑이 온다!' 해도 울음은 그치지 않았다. 그런데 '옜다, 곶감!' 하자 아기는 뚝 그쳤다. 호랑이는 등골이 서늘했다. '나보다 무서운 곶감이란 놈이 있구나.'\n\n마침 외양간에 소도둑이 들었다가 어둠 속에서 호랑이를 소로 알고 등에 올라탔다. 호랑이는 곶감이 덮쳤다며 밤새 산을 뛰었고, 도둑은 떨어지면 죽을까 봐 더 꽉 붙들었다. 새벽에 도둑이 나뭇가지를 잡고 떨어지자 호랑이는 다시는 마을에 내려오지 않았다. 한뫼 사람들은 지금도 겨울밤 아이 머리맡에 곶감 한 꼬치를 걸어 둔다.",
   "A tiger came to listen at the window of a lonely house in Dolgol. The baby cried all night; 'The tiger is coming!' did not stop it. But at 'Here, a dried persimmon!' it hushed at once. A chill ran down the tiger's spine: 'There is something called a persimmon more fearsome than me.'\n\nJust then a cattle thief crept into the byre, took the tiger for an ox in the dark and climbed onto its back. The tiger, sure the persimmon had pounced, ran the mountains all night, and the thief clung tighter for fear of falling. At dawn the thief caught a branch and dropped off, and the tiger never came down to a village again. Hanmoe folk still hang a skewer of dried persimmons by a child's pillow on winter nights."),
  ("snail_bride", ("ansupo", "namgyojin"), "우렁 각시", "The snail bride",
   "'이 농사 지어 누구랑 먹고 사나?' '나랑 먹고 살지.' 논에서 주운 우렁이 밥을 지어 놓았다.", "'Who will I share this harvest with?' 'With me.' The snail he picked up in the paddy cooked his rice.",
   "안수포의 홀아비 농사꾼이 논을 매다 한숨을 쉬었다. '이 농사 지어 누구랑 먹고 사나.' 그러자 논물 속에서 대답이 들렸다. '나랑 먹고 살지.' 거기엔 커다란 우렁이 하나뿐이었다. 그는 우렁을 물항아리에 넣어 두었는데, 그날부터 들에서 돌아오면 밥상이 차려져 있었다.\n\n숨어서 지켜보니 항아리에서 고운 여인이 나와 밥을 지었다. 여인은 사흘만 더 기다려 달라 했지만 그는 기다리지 못하고 붙잡았다. 둘은 혼인했고, 여인의 고움이 소문나자 고을 원님이 그녀를 빼앗아 갔다. 농사꾼은 원님 집 담 밑에서 울다 죽어 파랑새가 되었다. 안수포 사람들은 서두르면 일을 그르친다 할 때 '사흘을 못 참는다'고 한다. 다른 고을에서는 둘이 다시 만나는 끝으로 전한다.",
   "A widowed farmer of Ansupo sighed as he weeded his paddy: 'Who will I share this harvest with?' A voice answered from the water: 'With me.' There was only a large snail. He put it in his water jar, and from that day there was a meal laid out whenever he came home from the fields.\n\nWatching in secret, he saw a lovely woman come out of the jar and cook. She asked him to wait just three more days, but he could not wait and caught her. They married; word of her beauty spread, and the county magistrate took her away. The farmer wept under the magistrate's wall until he died and became a bluebird. In Ansupo, 'can't wait three days' means haste spoils things. Other counties tell it with the two meeting again."),
  ("golden_axe", ("kurodake", "dumpeak", "baeksugwan"), "쇠도끼와 산신", "The iron axe and the mountain god",
   "연못에 도끼를 빠뜨린 나무꾼에게 산신이 금도끼와 은도끼를 내밀었다.", "A mountain god held out gold and silver axes to a woodcutter who dropped his in a pond.",
   "백수관 아래 산골 나무꾼이 연못가에서 도끼질을 하다 도끼를 빠뜨렸다. 흰 수염 노인이 물에서 금도끼를 들고 나왔다. '이것이 네 것이냐?' '아닙니다.' 은도끼를 들고 나왔다. '아닙니다.' 마지막으로 녹슨 쇠도끼를 들고 나오자 나무꾼은 '그것입니다' 했다. 산신은 세 자루를 다 주었다.\n\n소문을 들은 욕심쟁이가 일부러 도끼를 빠뜨렸다. 금도끼가 나오자 그는 '제 것입니다!' 외쳤다. 산신은 금도끼도 그의 쇠도끼도 가지고 물로 들어갔다. 그는 도끼 없이 겨울을 났다. 산골의 나무꾼들은 지금도 연못가에서 도끼질을 할 때면 쇠도끼 날을 물에 한 번 담갔다 뺀다. 산신께 이름을 대는 거라고 한다.",
   "A mountain woodcutter below Baeksugwan dropped his axe into a pond while chopping on its bank. A white-bearded old man rose from the water holding a golden axe. 'Is this yours?' 'No.' A silver one. 'No.' Last he raised a rusty iron axe, and the woodcutter said, 'That one.' The mountain god gave him all three.\n\nHearing of it, a greedy man dropped his axe on purpose. When the golden axe came up he cried, 'That's mine!' The god took both the golden axe and his iron one back into the water, and the man wintered without an axe. Mountain woodcutters still dip their iron blade once in the water before chopping by a pond; it is giving the god their name, they say."),
  ("swallow_gourd", ("geonjeongju", "taegyeong"), "제비가 물어 온 박씨", "The gourd seed the swallow brought",
   "다리 부러진 제비를 고쳐 준 동생은 금은 박을, 일부러 다리를 부러뜨린 형은 도깨비 박을 탔다.", "The younger brother who mended a swallow's leg sawed gourds of treasure; the elder who broke one on purpose sawed out goblins.",
   "건정주 큰 기와집의 형은 부모의 재산을 다 차지하고 아우를 내쫓았다. 아우는 움막에 살면서도 처마 밑 제비집에서 떨어져 다리가 부러진 새끼를 실로 감아 고쳐 주었다. 이듬해 봄 제비가 박씨 하나를 물어 왔고, 가을에 열린 박을 타자 쌀과 비단과 목수들이 쏟아져 나와 집을 지었다.\n\n형은 제비 새끼를 잡아 다리를 일부러 부러뜨리고 고쳐 주었다. 그 제비가 물어 온 박에서는 빚쟁이, 장구 치는 도깨비, 똥물이 나와 기와집을 덮었다. 아우는 형을 자기 집에 들였다. 천원 사람들은 이 이야기의 끝, 아우가 형을 들이는 대목을 가장 중히 여긴다. 제비가 처마에 집을 지으면 그 집은 쫓아내지 않는다.",
   "The elder brother of a great tiled house in Geonjeongju took all their parents' wealth and threw his younger brother out. Living in a hut, the younger still bound with thread the broken leg of a swallow chick fallen from the nest under his eaves. Next spring the swallow brought a gourd seed, and when he sawed open the gourds that autumn, rice, silk and carpenters poured out and built him a house.\n\nThe elder caught a chick, broke its leg on purpose and mended it. From the gourds its swallow brought came creditors, drum-beating goblins and night soil that buried his tiled house. The younger brother took him in. Cheonwon holds that ending, the younger taking the elder in, the dearest part. A house where swallows nest under the eaves is never driven out."),
  ("sunken_manor", ("marshpool", "bluepool", "venompool"), "물에 잠긴 부잣집", "The rich house under the pond",
   "시주 그릇에 쇠똥을 담아 준 부자의 집이 하룻밤에 못이 되었다. 뒤돌아본 며느리는 돌이 되었다.", "A miser who filled a monk's bowl with dung saw his house become a pond overnight. The daughter-in-law who looked back turned to stone.",
   "가람 늪지의 부자는 곡식을 산처럼 쌓아 두고도 시주 온 탁발승의 그릇에 쇠똥을 퍼 주었다. 부엌의 며느리가 몰래 쌀 한 바가지를 따라 내어 사죄했다. 승려가 말했다. '오늘 밤 이 집을 떠나되, 무슨 소리가 나도 뒤를 돌아보지 마시오.'\n\n며느리는 아기를 업고 언덕을 오르다 등 뒤에서 천둥 같은 소리를 들었다. 집 생각에 그만 돌아보았고, 그 자리에서 아기를 업은 돌이 되었다. 부잣집 터는 하룻밤에 깊은 못이 되었다. 늪못가에는 지금도 아기 업은 모양의 바위가 있고, 가뭄이 들면 못 바닥에 기와가 비친다고 한다. 가람 겨레는 그 못의 물고기를 먹지 않는다.",
   "A rich man of the Garam marshes, with grain heaped like hills, ladled cow dung into the bowl of a begging monk. His daughter-in-law in the kitchen secretly poured out a gourd of rice and begged pardon. The monk said: 'Leave this house tonight, and whatever you hear, do not look back.'\n\nClimbing the hill with her baby on her back, she heard a sound like thunder behind her. Thinking of the house, she looked back, and became a stone carrying a baby on the spot. The rich house became a deep pond overnight. By Marshpool there is still a rock shaped like a woman with a child on her back, and in drought, they say, roof tiles show on the pond floor. The Garam never eat its fish."),
  ("wronged_ghost", ("hansuhyeon", "bukgwan"), "원님을 기다린 원혼", "The ghost who waited for a magistrate",
   "새 원님이 부임하는 첫날 밤마다 죽어 나갔다. 겁 없는 원님 하나가 그녀의 말을 끝까지 들었다.", "Every new magistrate died on his first night. One fearless magistrate heard her out.",
   "한수현에는 원님이 부임하면 첫날 밤을 넘기지 못한다는 소문이 돌았다. 아무도 오려 하지 않을 때 가난한 선비 하나가 자원했다. 첫날 밤 촛불이 꺼지고 산발한 처녀가 피 묻은 옷으로 들어왔다. 선비는 도망치지 않고 물었다. '무슨 원한이 있어 왔소?'\n\n처녀는 이 고을 관아의 아전에게 욕을 당하고 죽어 대숲에 묻혔다고 했다. 다른 원님들은 그녀를 보고 놀라 죽었을 뿐, 그녀가 죽인 것이 아니었다. 이튿날 선비는 아전을 모두 불러 세웠고, 나비 한 마리가 한 아전의 갓에 앉았다. 대숲을 파자 처녀가 나왔다. 그날부터 한수현의 원님은 오래 살았다. 천원의 관리들은 부임 첫날 밤 촛불을 끄지 않는다. 할 말이 있는 이가 들어오기 쉽게.",
   "Word in Hansu county was that no new magistrate lived past his first night. When no one would come, a poor scholar volunteered. On the first night the candle went out and a maiden with loose hair came in, her clothes bloody. He did not flee. He asked: 'What wrong brings you here?'\n\nShe said a clerk of this very office had violated and killed her and buried her in the bamboo grove. The other magistrates had died of fright on seeing her; she had killed none. Next day the scholar lined up every clerk, and a butterfly settled on one man's hat. They dug in the grove and found her. From that day Hansu's magistrates lived long. Cheonwon officials never put out the candle on their first night in a post, so that anyone with something to say may come in easily."),
  ("sea_palace_box", ("asashima", "iwaminato", "kasumino"), "열지 말라던 칠함", "The lacquer box not to be opened",
   "거북을 살려 준 어부가 바닷속 궁에서 사흘을 놀았다. 돌아오니 삼백 년이 지나 있었다.", "A fisherman who saved a turtle feasted three days in the palace under the sea. When he came home, three hundred years had passed.",
   "아사시마의 젊은 어부가 아이들에게 괴롭힘당하는 거북을 사서 바다에 놓아주었다. 며칠 뒤 그 거북이 그를 등에 태워 바닷속 조수궁으로 데려갔다. 해인의 공주가 그를 맞아 사흘 동안 잔치를 열었다. 어부가 집 생각에 돌아가겠다 하자 공주는 검은 칠함 하나를 주었다. '절대 열지 마십시오.'\n\n뭍에 오르니 마을도 집도 낯설었다. 늙은 어부가 말했다. '그 이름의 사람은 삼백 년 전에 바다에서 돌아오지 않았다지.' 어부는 넋을 잃고 함을 열었다. 흰 연기가 피어오르자 그는 백발 노인이 되었다. 아마나기 사람들은 이 이야기를 하면서 '해인과는 시간을 섞지 말라'고 하고, 해인은 '열지 말라 했는데'라고만 한다.",
   "A young fisherman of Asashima bought a turtle from children tormenting it and set it back in the sea. Days later the turtle carried him on its back to the tide palace beneath the sea. The Haein princess welcomed him and feasted him three days. When he longed for home she gave him a black lacquer box: 'Never open it.'\n\nAshore, the village and his house were strangers to him. An old fisherman said: 'A man of that name went to sea three hundred years ago and never came back.' Lost, he opened the box. White smoke rose and he became a white-haired old man. Amanagi folk say 'don't mix your time with the Haein' when they tell it; the Haein only say, 'She did tell him not to open it.'"),
  ("crane_weaver", ("yukisaki", "kurosaki"), "학이 짠 비단", "The cloth the crane wove",
   "덫에 걸린 학을 풀어 준 가난한 노부부에게 처녀가 찾아왔다. '베 짜는 방을 절대 들여다보지 마세요.'", "A girl came to the poor old couple who freed a crane from a snare. 'Never look into the room where I weave.'",
   "유키사키의 눈 오는 밤, 덫에 걸린 학을 풀어 준 가난한 노부부의 집에 길 잃은 처녀가 찾아왔다. 처녀는 머물며 말했다. '베를 짜 드릴 테니, 짜는 동안 방을 절대 들여다보지 마세요.' 사흘 뒤 나온 비단은 장터에서 집 한 채 값에 팔렸다. 처녀는 날마다 야위었다.\n\n세 번째 비단을 짤 때 할머니가 걱정되어 문틈으로 들여다보았다. 방 안에는 학 한 마리가 제 깃털을 뽑아 베틀에 걸고 있었다. 학은 마지막 비단을 내려놓고 '들키면 떠나야 한답니다' 하며 눈 속으로 날아갔다. 아마나기의 직조공들은 지금도 귀한 비단에는 흰 깃 하나를 짜 넣는다. 그리고 남의 작업장 문틈은 들여다보지 않는다.",
   "On a snowy night in Yukisaki, a lost girl came to the house of a poor old couple who had freed a crane from a snare. She stayed and said: 'I will weave for you, but while I weave, never look into the room.' The cloth she brought out after three days sold at market for the price of a house. She grew thinner each day.\n\nAs she wove the third bolt the old woman, worried, peered through a gap in the door. Inside, a crane was plucking its own feathers and setting them in the loom. It laid down the last bolt, said 'Once seen, I must go', and flew off into the snow. Amanagi weavers still work one white feather into a precious cloth, and never peer through another's workshop door."),
  ("blossom_ash", ("hanahara", "fujigama"), "꽃을 피우는 재", "The ash that makes trees bloom",
   "착한 노인의 개가 묻힌 자리의 나무를 태운 재가 마른 가지에 꽃을 피웠다.", "Ash from the tree over a kind old man's dog made dead branches bloom.",
   "하나하라의 착한 노인은 흰 개 한 마리를 자식처럼 길렀다. 개가 밭에서 짖어 파 보니 엽전이 나왔다. 욕심쟁이 이웃이 개를 빌려 가 억지로 짖게 했고, 사금파리만 나오자 개를 죽였다. 노인은 개를 묻고 그 위에 나무를 심었는데, 나무는 하룻밤에 자랐다. 그 나무로 만든 절구에서는 쌀이 쏟아졌다.\n\n이웃이 절구마저 빼앗아 태워 버렸다. 노인은 그 재를 소중히 쓸어 담았다. 바람에 재가 날려 마른 벚나무에 닿자 겨울인데도 꽃이 만발했다. 마침 지나던 섬주가 이를 보고 상을 내렸다. 하나하라에서는 지금도 봄이 늦으면 노인들이 재 한 줌을 가지에 뿌린다. 들판의 이름이 꽃들인 것도 그 때문이라고 한다.",
   "A kind old man of Hanahara raised a white dog like a child. When the dog barked in the field and he dug, out came coins. A greedy neighbour borrowed the dog, forced it to bark, found only shards and killed it. The old man buried the dog and planted a tree over it, which grew in a night; a mortar made from it poured out rice.\n\nThe neighbour took the mortar too and burned it. The old man swept up the ash with care. When the wind blew it onto a dead cherry tree, the tree burst into blossom in midwinter. An island lord passing by saw it and rewarded him. When spring is late in Hanahara, old folk still scatter a handful of ash on the branches; that, they say, is why the plain is named for flowers."),
  ("snow_woman", ("frostness", "skastone", "kurodake"), "눈 여인과의 약속", "The promise to the snow woman",
   "눈보라 속 산막에서 흰 여인이 늙은 사냥꾼의 숨을 거두고, 젊은 사냥꾼은 살려 주었다. '오늘 일을 말하면 너도 죽는다.'", "In a blizzard hut a white woman took the old hunter's breath and spared the young one. 'Speak of tonight and you die too.'",
   "서리곶 산막에 눈보라를 피해 든 늙은 사냥꾼과 젊은 사냥꾼이 있었다. 한밤에 흰 여인이 들어와 늙은이에게 입김을 불었고, 늙은이는 얼어 죽었다. 여인은 젊은이를 내려다보며 말했다. '너는 젊고 고우니 살려 준다. 오늘 일을 누구에게든 말하면 그날 죽는다.'\n\n이듬해 젊은이는 길에서 만난 살결 흰 처녀와 혼인해 아이 열을 낳았다. 아내는 늙지 않았다. 어느 겨울밤, 등잔 아래 바느질하는 아내를 보다 그는 무심코 그 밤 이야기를 했다. 아내가 일어섰다. '그 여인이 나다. 아이들이 아니었으면 너를 죽였을 것이다.' 그리고 연기처럼 눈 속으로 사라졌다. 서리홀 사람들은 겨울 약속은 봄까지 입 밖에 내지 않는다.",
   "An old hunter and a young one took shelter from a blizzard in a hut on Frostness. At midnight a white woman came in and breathed on the old man, who froze to death. She looked down at the young one: 'You are young and fair, so I spare you. Tell anyone of tonight and you die that day.'\n\nNext year the young man married a pale-skinned girl he met on the road, and they had ten children. His wife never aged. One winter night, watching her sew under the lamp, he idly told the story of that night. His wife rose: 'That woman was me. If not for the children I would kill you.' And she was gone into the snow like smoke. Seorihol folk never speak a winter promise aloud before spring."),
  ("white_serpent", ("laketower", "lakelake", "kitolake"), "호수탑의 흰 뱀", "The white serpent of Lake Tower",
   "천 년 묵은 흰 뱀이 여인이 되어 약방 사내와 혼인했다. 탑의 스님은 그녀를 탑 아래 가두었다.", "A thousand-year white serpent became a woman and married an apothecary. The tower monk sealed her under the pagoda.",
   "안개탑 땅 호수탑 아래에서 천 년을 닦은 흰 뱀이 여인이 되어 내려왔다. 비 오는 날 호숫가 다리에서 우산을 빌려준 약방 사내와 혼인했고, 둘이 연 약방은 병자를 공짜로 고쳐 이름이 났다. 탑의 늙은 스님은 그녀가 사람이 아님을 알고 사내에게 단오에 독한 술을 먹이라 일렀다.\n\n술을 마신 아내는 흰 뱀으로 돌아갔고, 사내는 그 모습에 놀라 죽었다. 아내는 하늘 끝 산에서 영초를 훔쳐 와 그를 살렸다. 스님이 사내를 탑에 가두자 그녀는 호수를 넘쳐 탑을 들이쳤다가 결국 탑 아래 깔렸다. 호수 마을 사람들은 호수가 넘치는 해면 '흰 아씨가 아직 화가 나 있다'고 하고, 탑이 무너지는 날 그녀가 나온다고 믿는다. 그래서 아무도 탑을 고치지 않는다.",
   "Below Lake Tower in the Misttower lands, a white serpent that had cultivated itself a thousand years came down as a woman. She married an apothecary who lent her an umbrella on the lake bridge one rainy day, and the shop they opened grew famous for healing the sick for nothing. The tower's old monk knew she was no human and told the man to give her strong wine at the summer festival.\n\nDrinking it, she turned back into a white serpent, and the man died of fright at the sight. She stole a spirit herb from a mountain at the edge of the sky and brought him back. When the monk shut the man in the tower, she flooded the lake against it and was at last pinned beneath the pagoda. In a year the lake overflows the lake folk say 'the White Lady is still angry', and believe she will come out the day the tower falls, which is why no one ever repairs it."),
  ("foolish_old_man", ("dumhall", "anvilpeak", "stonegate"), "산을 옮긴 어리석은 늙은이", "The foolish old man who moved the mountain",
   "아흔 살 늙은이가 문 앞의 두 산을 삽으로 퍼내기 시작했다. '내가 못 하면 손주가, 손주가 못 하면 그 손주가.'", "A man of ninety began shovelling away the two mountains before his door. 'If not me, my grandson; if not him, his.'",
   "돌메 깊은굴의 아흔 살 늙은 광부는 집 앞을 가로막은 두 산 때문에 장에 가려면 반나절을 돌아야 했다. 그는 식구들과 삽을 들고 산을 퍼서 바다로 나르기 시작했다. 한 번 갔다 오는 데 한 해가 걸렸다. 이웃의 꾀 많은 늙은이가 비웃었다. '살날이 얼마나 남았다고.'\n\n늙은 광부가 답했다. '나는 죽어도 아들이 있고, 아들은 손주를 낳고, 손주는 또 손주를 낳는다. 산은 더 자라지 않는다.' 이 말을 들은 산의 정령이 겁이 나서 하늘에 고했고, 하늘은 힘센 거인 둘을 보내 두 산을 등에 지고 옮겨 주었다. 돌메 겨레의 갱도 입구에는 '산은 더 자라지 않는다'는 글이 새겨져 있다. 돌메는 이 이야기를 우스갯소리로 하지 않는다.",
   "A ninety-year-old miner of the Dolme deephold had to go half a day around two mountains that blocked his door whenever he went to market. With his family he took up shovels and began carrying the mountains to the sea. One round trip took a year. A clever old neighbour mocked him: 'How many days do you have left?'\n\nThe old miner answered: 'When I die I have a son, my son will have grandsons, and they will have grandsons. The mountains grow no bigger.' Hearing this, the mountains' spirit took fright and told heaven, and heaven sent two mighty giants who carried the mountains away on their backs. The Dolme carve 'the mountains grow no bigger' over their shaft mouths, and do not tell this story as a joke."),
  ("painted_dragon", ("misttower", "lanterncity"), "눈을 찍은 용", "The dragon whose eyes were dotted",
   "절벽 절의 벽에 용 넷을 그린 화공은 눈을 그리지 않았다. 눈을 찍으면 날아가 버린다고.", "A painter of four dragons on a cliff temple's wall left out their eyes: dot them and they fly away.",
   "안개탑의 이름난 화공이 절벽 절 벽에 용 네 마리를 그렸다. 비늘 한 장 한 장이 살아 있었는데, 눈만 비어 있었다. 사람들이 까닭을 묻자 화공은 '눈을 찍으면 날아가 버린다'고 했다. 아무도 믿지 않았고, 시주한 상인은 돈 낸 값을 하라며 졸랐다.\n\n화공이 붓을 들어 두 마리의 눈을 찍었다. 그 순간 벽이 갈라지고 천둥이 쳤으며, 두 용이 구름을 타고 날아갔다. 벽에는 눈 없는 두 마리만 남았다. 안개탑 사람들은 일을 마무리 짓는 마지막 한 수를 '눈을 찍는다'고 하고, 화공들은 지금도 그림의 마지막 한 점은 혼자 있을 때 찍는다.",
   "A famous painter of Misttower painted four dragons on the wall of a cliff temple. Every scale was alive; only the eyes were empty. Asked why, the painter said: 'Dot the eyes and they fly away.' No one believed him, and the merchant who paid for it demanded his money's worth.\n\nThe painter lifted his brush and dotted the eyes of two. At once the wall split, thunder cracked and the two dragons rode off on the clouds. Only the two without eyes remained. Misttower folk call the final stroke that completes a work 'dotting the eyes', and painters still lay the last dot of a picture when they are alone."),
  ("moon_hare", ("starlake", "tarapura", "moonlane"), "달에 오른 토끼", "The hare who went to the moon",
   "굶주린 노인에게 원숭이는 과일을, 수달은 물고기를 바쳤다. 가진 것이 없는 토끼는 불 속으로 뛰어들었다.", "To a starving old man the monkey gave fruit and the otter fish. The hare, having nothing, leapt into the fire.",
   "마하디파 타라푸라의 숲에 원숭이와 수달과 승냥이와 토끼가 함께 살며 보름마다 나눔을 지켰다. 어느 보름 굶주린 노인이 찾아왔다. 원숭이는 망고를 따 왔고, 수달은 강에서 고기를 잡아 왔으며, 승냥이는 우유 한 단지를 물어 왔다. 풀만 먹는 토끼에게는 줄 것이 없었다.\n\n토끼는 노인에게 불을 피워 달라 하고는 '제 몸을 드십시오' 하며 불 속으로 뛰어들었다. 불은 털 한 올 태우지 않았다. 노인은 하늘의 늙은 별이었다. 별은 토끼의 마음을 모두가 보도록 산의 즙으로 달에 토끼의 모습을 그렸다. 그래서 달에는 토끼가 있다. 천원에서는 그 토끼가 약을 찧는다 하고, 마하디파에서는 그냥 토끼라고 한다. 여우비 장터 사람들은 떡을 찧는다고 우긴다.",
   "In the woods of Tarapura in Mahadipa a monkey, an otter, a jackal and a hare lived together and kept a giving every full moon. One full moon a starving old man came. The monkey picked mangoes, the otter caught fish in the river, the jackal brought a pot of milk. The hare, who ate only grass, had nothing.\n\nThe hare asked the old man to build a fire and leapt in, saying, 'Eat me.' The fire did not singe a hair. The old man was an old star of the sky, and so all could see the hare's heart, he painted its likeness on the moon with the juice of the mountain. That is why there is a hare on the moon. Cheonwon says it pounds medicine; Mahadipa says it is simply a hare; the Yeoubi markets insist it pounds rice cakes."),
  ("mousedeer_crossing", ("nagagar", "chandrapura", "kalatirtha"), "악어를 센 꼬마 사슴", "The mouse-deer who counted crocodiles",
   "강을 건너고 싶은 꼬마 사슴은 왕이 악어 수를 세어 오라 했다며 악어들을 한 줄로 세웠다.", "Wanting to cross the river, the mouse-deer told the crocodiles the king wanted them counted, and lined them up.",
   "나가가르 숲의 꼬마 사슴은 강 건너 익은 과일이 탐났지만 강에는 악어가 우글거렸다. 꼬마 사슴은 강가에 서서 외쳤다. '나가의 왕께서 잔치에 쓸 고기를 나누시려 강의 악어 수를 세어 오라 하셨소! 한 줄로 서시오!' 악어들은 강 이쪽에서 저쪽까지 줄을 섰다.\n\n꼬마 사슴은 '하나, 둘, 셋' 세며 악어 등을 밟고 건너갔다. 건너편에 닿자 껑충 뛰어내리며 말했다. '고맙소. 잔치는 없소.' 마지막 악어가 물었지만 발굽 하나만 스쳤다. 마하디파 아이들은 꼬마 사슴처럼 작아도 꾀로 산다고 배운다. 그 강의 악어들은 지금도 셈을 싫어한다고 한다.",
   "The mouse-deer of the Nagagar woods longed for the ripe fruit across the river, but the river swarmed with crocodiles. It stood on the bank and called: 'The Naga king, to share meat at a feast, has bid me count the crocodiles of the river! Line up!' The crocodiles lined up from bank to bank.\n\nThe mouse-deer crossed on their backs counting 'one, two, three'. At the far side it leapt off: 'Thank you. There is no feast.' The last crocodile snapped but only grazed a hoof. Mahadipa children learn that like the mouse-deer you can be small and live by wits. The crocodiles of that river, they say, still hate arithmetic."),
  ("horsehead_fiddle", ("sky_lake", "wolf_hill", "black_vale"), "말머리 해금", "The horse-head fiddle",
   "목동의 흰 말을 칸이 빼앗아 죽였다. 꿈에 말이 와서 자기 뼈와 갈기로 악기를 만들라 했다.", "A khan took the herd boy's white horse and killed it. In a dream the horse asked to be made into an instrument from its bones and mane.",
   "하늘호수가의 가난한 목동이 눈 속에서 망아지를 주워 길렀고, 망아지는 초원에서 가장 빠른 흰 말이 되었다. 칸의 경마에서 흰 말이 이기자 칸은 상 대신 말을 빼앗았다. 흰 말은 칸을 떨어뜨리고 목동에게 달아나다 화살을 맞았고, 목동의 게르 앞에서 죽었다.\n\n그날 밤 꿈에 흰 말이 와 말했다. '내 뼈로 대를, 내 갈기로 줄을, 내 머리를 끝에 새겨 악기를 만들어라. 그러면 늘 네 곁에서 달리겠다.' 목동이 만든 악기에서는 말발굽 소리와 말 울음이 났다. 자르가이 사람들은 지금도 악기 끝에 말머리를 새기고, 잔치의 마지막 곡은 늘 그 흰 말의 곡이다.",
   "A poor herd boy by Sky Lake found a foal in the snow and raised it into the fastest white horse on the steppe. When it won the khan's race, the khan took the horse instead of giving a prize. The white horse threw the khan and fled for the boy, was struck by arrows and died before the boy's tent.\n\nThat night the horse came in a dream: 'Make an instrument with my bone for the neck, my mane for the strings and my head carved at the top. Then I will always run beside you.' The instrument he made sounded of hooves and whinnying. Jargai folk still carve a horse's head at the top of the fiddle, and the last tune of every feast is the white horse's."),
  ("brothers_sheaves", ("pyeongyangjin", "hwagungwan"), "밤마다 옮긴 볏단", "The sheaves carried by night",
   "형은 아우가 살림을 막 냈다며, 아우는 형이 식구가 많다며 밤마다 서로의 볏가리에 볏단을 옮겼다.", "The elder thought the younger had just set up house; the younger, that the elder had more mouths. Each night each carried sheaves to the other's stack.",
   "평양진 들판의 의좋은 형제가 가을걷이를 마쳤다. 형은 생각했다. '아우는 막 살림을 냈으니 쌀이 더 필요하겠지.' 그날 밤 형은 제 볏가리에서 볏단을 져다 아우의 볏가리에 쌓았다. 아우는 생각했다. '형님은 식구가 많으니 더 필요하시겠지.' 아우도 밤에 볏단을 형의 볏가리로 날랐다.\n\n아침마다 두 볏가리는 그대로였다. 이상하게 여긴 둘은 사흘째 밤 볏단을 지고 가다 달빛 아래 둑길에서 마주쳤다. 둘은 볏단을 내려놓고 한참을 웃었다. 천원 들판에서는 그 둑길에 지금도 볏단 하나를 묶어 세워 두고, 형제가 다투면 그 길로 같이 걷게 한다.",
   "Two loving brothers of the Pyeongyangjin plain finished the harvest. The elder thought: 'My brother has just set up house; he will need more rice.' That night he carried sheaves from his stack to his brother's. The younger thought: 'My brother has more mouths to feed; he will need more.' He too carried sheaves by night to his brother's stack.\n\nEvery morning both stacks stood the same. Puzzled, on the third night each set out with sheaves on his back and they met on the dyke path under the moon. They put down the sheaves and laughed a long while. On the Cheonwon plain a single bound sheaf still stands on that dyke, and brothers who quarrel are made to walk that path together."),
  ("crane_tavern", ("lanterntower", "changgangjin"), "주막 벽에서 춤춘 학", "The crane that danced on the tavern wall",
   "외상 술값 대신 떠돌이 노인이 주막 벽에 귤껍질로 누런 학을 그렸다. 손뼉을 치면 학이 내려와 춤췄다.", "In place of his tab, a wandering old man drew a yellow crane on the tavern wall with orange peel. Clap, and it came down to dance.",
   "창강진 나루의 주막에 떠돌이 노인이 반년 동안 외상 술을 마셨다. 주모는 한 번도 재촉하지 않았다. 떠나던 날 노인은 귤껍질로 벽에 누런 학 한 마리를 그리고 말했다. '손님들이 손뼉을 치면 학이 내려와 춤을 출 거요.' 정말로 손뼉 소리에 학은 벽에서 내려와 춤을 추었고, 주막은 손님이 넘쳤다.\n\n열 해 뒤 노인이 돌아와 피리를 불자 학이 벽에서 내려왔고, 노인은 학을 타고 구름 속으로 갔다. 주모는 그 돈으로 강가에 높은 누각을 세웠다. 창강진의 주막들은 지금도 외상 손님을 박하게 대하지 않는다. 누가 학을 그리고 갈지 모르니까.",
   "A wandering old man drank on credit for half a year at the ferry tavern of Changgangjin, and the tavern keeper never once pressed him. The day he left, he drew a yellow crane on the wall with orange peel: 'When guests clap, the crane will come down and dance.' At the sound of clapping it truly came down from the wall and danced, and the tavern overflowed with guests.\n\nTen years later the old man returned and played his flute; the crane stepped down from the wall and he rode it into the clouds. With her earnings the keeper built a tall pavilion on the riverbank. Changgangjin's taverns still treat a customer on credit kindly; you never know who will leave a crane behind."),
  ("toad_heaven", ("reedferry", "saroferry", "bigwaterlevee"), "하늘에 소송한 두꺼비", "The toad who took heaven to court",
   "세 해 가뭄에 두꺼비가 게와 호랑이와 벌을 데리고 하늘 궁으로 따지러 갔다.", "After three years of drought a toad led a crab, a tiger and the bees to the palace of heaven to complain.",
   "가람 강가에 세 해 동안 비가 오지 않았다. 두꺼비가 일어섰다. '하늘 임금께 따지러 가자.' 가는 길에 게와 호랑이와 벌 떼가 따라붙었다. 하늘 궁 문지기가 막자 두꺼비는 북을 쳤고, 하늘 임금은 수탉을 보내 쪼게 했다. 그러자 호랑이가 수탉을 물었다. 개를 보내자 벌 떼가 쏘았고, 비를 맡은 신을 보내자 게가 집게로 물었다.\n\n하늘 임금은 두꺼비를 불러 사정을 들었다. 비의 신이 술에 취해 비를 잊었다는 것이었다. 하늘 임금은 비를 내리게 하고 두꺼비에게 약속했다. '다음에 비가 필요하면 이를 갈아라. 그러면 비를 보내마.' 그래서 가람 사람들은 두꺼비가 울면 비가 온다고 하고, 두꺼비를 '하늘 아저씨'라 부르며 해치지 않는다.",
   "For three years no rain fell on the Garam rivers. The toad stood up: 'Let us go and complain to the King of Heaven.' On the way a crab, a tiger and a swarm of bees joined. When the gatekeeper of heaven barred them the toad beat the drum. The King of Heaven sent a rooster to peck it; the tiger seized the rooster. He sent a dog; the bees stung it. He sent the god of rain; the crab pinched him with its claws.\n\nThe King of Heaven called the toad in and heard it out: the god of rain had got drunk and forgotten the rain. He sent the rain and promised the toad: 'Next time you need rain, grind your teeth and I will send it.' So the Garam say rain comes when toads cry, call the toad 'uncle of heaven' and never harm one."),
  ("tears_wall", ("bukgwan", "baeksugwan"), "눈물로 무너진 성벽", "The wall that fell to tears",
   "성벽 부역에 끌려간 남편의 겨울옷을 지고 간 아내가 남편이 이미 벽 속에 묻혔다는 말을 들었다.", "A wife who carried winter clothes to her husband at the wall levy learned he was already buried in the wall.",
   "북관의 긴 성벽을 쌓느라 혼인한 지 사흘 된 신랑이 부역에 끌려갔다. 겨울이 오자 아내는 솜옷을 지어 지고 석 달을 걸어 북관에 닿았다. 그러나 남편은 이미 지쳐 죽어 성벽 속에 함께 묻혔다는 말을 들었다.\n\n아내는 성벽 아래 앉아 사흘 밤낮을 울었다. 사흘째 새벽, 천둥 소리와 함께 성벽 열 길이 무너져 내렸고, 그 속에서 수많은 뼈가 드러났다. 아내는 손가락을 깨물어 피를 뼈에 떨어뜨렸고, 스며드는 뼈를 남편으로 알아 거두었다. 북관의 무너진 구간은 지금도 다시 쌓지 않았다. 북관의 수비병들은 그곳을 '울음목'이라 부르고, 지날 때 투구를 벗는다.",
   "To build the long wall of Bukgwan, a groom married three days was taken for the levy. When winter came his wife sewed quilted clothes and walked three months to Bukgwan with them on her back, only to hear he had died of exhaustion and been buried within the wall.\n\nShe sat under the wall and wept three days and nights. At the third dawn, with a sound like thunder, ten fathoms of the wall came down and a multitude of bones lay bare. She bit her finger and let the blood fall on them, and knew the bones that drank it for her husband's. The fallen stretch at Bukgwan has never been rebuilt. Its garrison calls it the Weeping Neck and takes off their helmets passing it."),
]

for i, (name, regions, ko, en, sko, sen, tko, ten) in enumerate(T):
    L(name, "folktale", 10 + i * 5, ko, en, sko, sen, tko, ten, regions=regions)

FOLK = {t[0] for t in T}


def lore(name):
    assert name in FOLK, name
    return {"kind": "lore", "lore": cid("lore", name)}


def fx(kind, amount=None, mx=None, **kw):
    d = {"kind": kind}
    if amount is not None: d["amount"] = amount
    if mx is not None: d["max"] = mx
    for k, v in kw.items():
        d[k] = cid(k, v) if k in ("skill", "item", "encounter") else v
    return d


def opt(ko, en, tko, ten, effects=(), check=None, fail=None, nxt=None, failNext=None, requires=None, cost=0):
    o = {"names": loc(ko, en)}
    if requires: o["requires"] = requires
    if cost: o["cost"] = cost
    if check: o["check"] = check
    if effects: o["effects"] = list(effects)
    o["text"] = loc(tko, ten)
    if nxt: o["next"] = nxt
    if fail:
        fko, fen, feff = fail
        if feff: o["failEffects"] = list(feff)
        o["failText"] = loc(fko, fen)
    if failNext: o["failNext"] = failNext
    return o


def scene(sid, tko, ten, *options):
    return {"id": sid, "text": loc(tko, ten), "options": list(options)}


def encounter(name, ko, en, venues, scenes, weight=3, requires=None):
    d = {"id": f"core:encounter/{name}", "names": loc(ko, en), "venues": list(venues), "weight": weight}
    if requires: d["requires"] = requires
    d["scenes"] = list(scenes)
    ENC.append(d)


def check(difficulty, ability=None, skill=None):
    d = {"difficulty": difficulty}
    if ability: d["ability"] = ability
    if skill: d["skill"] = cid("skill", skill)
    return d


# ---- storytellers: each tells one tale of the hearer's choosing, so the codex fills as the hero lives in towns.

def storyteller(name, ko, en, venues, tko, ten, tales, requires=None):
    options = []
    for tale, oko, oen, rko, ren in tales:
        options.append(opt(oko, oen, rko, ren, [lore(tale), fx("stress", -6, -3)]))
    options.append(opt("그냥 지나친다", "Walk on", "등 뒤로 웃음소리가 들린다.", "Laughter follows you down the street."))
    encounter(name, ko, en, venues, [scene("start", tko, ten, *options)], weight=4, requires=requires)


storyteller("folk_teller_tavern", "주막의 이야기꾼", "The tavern storyteller", ["tavern"],
            "화롯가에 둘러앉은 손님들 사이로 늙은 이야기꾼이 곰방대를 턴다. \"자, 오늘은 무얼 들려줄꼬?\"",
            "Among guests gathered round the brazier an old storyteller taps out a pipe. \"Now, what shall I tell tonight?\"",
            [("goblin_club", "도깨비 이야기를 청한다", "Ask for a goblin tale", "\"혹 하나 떼러 갔다 혹 하나 붙여 온 영감 이야기를 아시오?\" 주막이 웃음바다가 된다.", "\"Ever hear of the old man who went to lose a lump and came back with two?\" The tavern roars."),
             ("tiger_persimmon", "호랑이 이야기를 청한다", "Ask for a tiger tale", "\"호랑이보다 무서운 게 뭔 줄 아시오? 곶감이오.\" 아이들이 곶감을 찾아 부엌으로 달려간다.", "\"Know what's scarier than a tiger? A dried persimmon.\" The children run to the kitchen for one."),
             ("crane_tavern", "이 주막의 내력을 묻는다", "Ask where taverns got their kindness", "\"외상 손님을 박하게 대하지 마시오. 학을 그리고 갈지 모르니.\" 주모가 흐뭇하게 웃는다.", "\"Never be hard on a customer drinking on credit; he might leave a crane behind.\" The keeper smiles."),
             ("snow_woman", "무서운 이야기를 청한다", "Ask for a frightening one", "화로 불이 낮게 흔들린다. 눈보라 속 흰 여인 이야기가 끝나자 아무도 먼저 입을 떼지 않는다.", "The brazier flickers low. When the tale of the white woman in the blizzard ends, no one speaks first.")])

storyteller("folk_teller_market", "장터의 전기수", "The market reciter", ["market"],
            "장터 모퉁이 거적 위에서 전기수가 부채를 펼친다. 구경꾼이 둘러서고, 그는 가장 재미난 대목에서 꼭 멈춘다.",
            "On a straw mat at the market corner a reciter opens his fan. A crowd gathers, and he always stops at the best part.",
            [("swallow_gourd", "박 타는 대목을 청한다", "Ask for the gourd-sawing", "\"슬근슬근 톱질이야!\" 박 속에서 쌀이 쏟아지는 대목에 구경꾼들이 엽전을 던진다.", "\"Saw it, saw it, back and forth!\" When the rice pours from the gourd, the crowd throws coins."),
             ("rabbit_liver", "토끼와 자라를 청한다", "Ask for the rabbit and the turtle", "\"간을 빼 놓고 다니는 짐승이 어디 있느냐!\" 토끼 흉내에 장꾼들이 배를 잡는다.", "\"What beast goes about without its liver?\" His rabbit voice has the traders holding their bellies."),
             ("fox_bead", "여우 구슬 이야기를 청한다", "Ask for the fox bead", "\"그래서 장사꾼은 땅만 보고 사는 거요!\" 장꾼들이 웃으며 저마다 발치를 내려다본다.", "\"That's why traders live looking at the ground!\" Laughing, the traders all glance at their feet."),
             ("brothers_sheaves", "의좋은 형제를 청한다", "Ask for the loving brothers", "달빛 아래 둑길에서 형제가 마주치는 대목에서 어느 늙은 장꾼이 코를 훌쩍인다.", "When the brothers meet on the moonlit dyke, an old trader sniffs.")])

storyteller("folk_teller_harbour", "부두의 늙은 뱃사람", "The old sailor on the quay", ["harbour"],
            "그물을 깁던 늙은 뱃사람이 바다를 가리킨다. \"저 물 밑에 무엇이 사는지 아나?\"",
            "An old sailor mending nets points at the sea. \"Know what lives under that water?\"",
            [("sea_palace_box", "바닷속 궁 이야기를 청한다", "Ask about the palace under the sea", "\"사흘 놀았는데 삼백 년이 갔다네. 해인이 주는 함은 열지 말게.\"", "\"Three days of feasting, three hundred years gone. Never open a box the Haein give you.\""),
             ("rabbit_liver", "용왕 이야기를 청한다", "Ask about the dragon king", "\"용왕님도 토끼한테 속았지. 바다에선 머리 좋은 놈이 살아남는다네.\"", "\"Even the dragon king was fooled by a rabbit. At sea the clever ones live.\""),
             ("mousedeer_crossing", "악어 이야기를 청한다", "Ask about crocodiles", "\"남쪽 강에선 꼬마 사슴이 악어 등을 밟고 건넜다지.\" 그는 손가락으로 하나, 둘 셈을 한다.", "\"In the southern rivers a mouse-deer crossed on crocodiles' backs.\" He counts one, two on his fingers."),
             ("magpie_bridge", "별 이야기를 청한다", "Ask about the stars", "\"칠월 칠석 밤엔 까치가 다 하늘에 가 있다네. 그날 비는 반가운 눈물이고.\"", "\"On the seventh night of the seventh month every magpie is up in the sky. That night's rain is happy tears.\"")])

storyteller("folk_teller_temple", "절 마당의 노스님", "The old monk in the temple yard", ["temple", "school"],
            "마당을 쓸던 노스님이 빗자루를 세우고 앉으라 한다. \"이야기 하나 들어 보겠나? 공짜일세.\"",
            "An old monk sweeping the yard props up his broom and bids you sit. \"Care to hear a story? It's free.\"",
            [("moon_hare", "달의 토끼를 묻는다", "Ask about the hare in the moon", "\"줄 것이 없는 이가 가장 많이 주었지.\" 노스님이 달을 올려다본다.", "\"The one with nothing to give gave the most.\" The old monk looks up at the moon."),
             ("sunken_manor", "부잣집 못 이야기를 묻는다", "Ask about the sunken house", "\"쇠똥 한 바가지가 집 한 채를 삼켰네. 뒤돌아보지 말라는 말은 지켰어야 했고.\"", "\"A ladle of dung swallowed a whole house. And she should have kept to not looking back.\""),
             ("white_serpent", "탑 아래 흰 뱀을 묻는다", "Ask about the serpent under the pagoda", "\"스님이 옳았는지는 모르겠네.\" 노스님은 처음으로 웃지 않는다.", "\"Whether the monk was right, I cannot say.\" For the first time the old monk does not smile."),
             ("goblin_wrestling", "도깨비 씨름을 묻는다", "Ask about wrestling goblins", "\"헌 빗자루는 태워서 보내게. 쓰던 물건엔 마음이 붙는 법이야.\"", "\"Burn a worn broom and send it off. Things you use take on a heart.\"")])

# ---- scenes where the tale happens to the hero.

encounter("goblin_wrestle", "고갯마루의 키 큰 사내", "The tall man on the pass", ["road", "wilds"], [
    scene("start", "달 없는 밤 고갯마루, 장대만 한 사내가 길을 막고 웃는다. \"씨름 한 판 하세. 지면 새벽까지 나를 업고 가게.\"",
          "On the pass on a moonless night, a man tall as a pole blocks the road, grinning. \"One bout of wrestling. Lose, and you carry me till dawn.\"",
          opt("힘으로 맞붙는다", "Grapple him head-on", "사내가 휘청이며 넘어진다. 품에 안긴 것은 낡은 빗자루, 그 자루에 엽전 꾸러미가 매달려 있다.",
              "He staggers and falls. What you hold is an old broom, with a string of coins tied to its handle.",
              [fx("silver", 20, 50), fx("fame", 2), lore("goblin_wrestling")], check(60, "valour"),
              ("밤새 사내를 업고 고개를 오르내렸다. 새벽에 보니 등에 진 것은 빗자루였다.", "All night you carried him up and down the pass. At dawn it was a broom on your back.", [fx("stress", 10), fx("busy", 6)])),
          opt("왼다리를 건다", "Hook the left leg", "사내가 맥없이 넘어진다. \"누가 가르쳐 줬나!\" 웃음소리와 함께 그는 사라지고 발치에 도깨비 방망이 같은 몽둥이가 남는다.",
              "He goes down without a fight. \"Who told you that!\" He vanishes laughing, leaving a cudgel like a goblin's club at your feet.",
              [fx("silver", 30, 80), fx("stress", -6), lore("goblin_wrestling")], check(45, "wisdom"),
              ("오른다리를 걸었다. 헛다리는 왼쪽이었다.", "You hooked the right. The false leg was the left.", [fx("stress", 8)])),
          opt("술 한 병을 건네고 비켜 간다", "Hand him a bottle and slip by", "사내는 술병을 받고 흐뭇하게 길을 비킨다. \"인심 좋은 나그네로군. 다음 장에서 운이 좋을 걸세.\"",
              "He takes the bottle and steps aside, pleased. \"A generous traveller. You'll have luck at the next market.\"",
              [fx("stress", -4), lore("goblin_wrestling")], cost=8)),
], requires={"hourFrom": 20, "hourTo": 4, "terrains": ["hills", "mountain", "forest"]})

encounter("swallow_chick", "처마 밑의 제비 새끼", "The swallow chick under the eaves", ["market", "alley", "yard"], [
    scene("start", "처마 밑 제비집에서 새끼 한 마리가 떨어져 다리가 꺾였다. 어미 제비가 머리 위를 맴돌며 운다.",
          "A chick has fallen from the swallows' nest under the eaves and broken its leg. The mother circles overhead, crying.",
          opt("실로 다리를 감아 둥지에 올려 준다", "Splint its leg with thread and put it back", "새끼가 둥지에서 짹짹거린다. 집주인 할머니가 '복 받겠소' 하며 떡 한 덩이를 쥐여 준다.",
              "The chick chirps in its nest. The old woman of the house says 'Blessings on you' and presses a rice cake into your hand.",
              [fx("stress", -8), fx("fame", 1), lore("swallow_gourd")], check(40, skill="medicine"),
              ("다리를 감으려다 새끼가 버둥거려 놓쳤다. 다행히 할머니가 받아 둥지에 올렸다.", "It struggled out of your hands as you bound it; luckily the old woman caught it and set it back.", [lore("swallow_gourd")])),
          opt("할머니에게 맡기고 간다", "Leave it to the old woman", "\"제비 다리 고쳐 주면 박씨 물어 온다더라.\" 할머니가 실을 꺼내며 옛이야기를 늘어놓는다.",
              "\"Mend a swallow's leg and it brings you a gourd seed, they say.\" She fetches thread and tells the old tale.",
              [lore("swallow_gourd")])),
], weight=3, requires={"seasons": ["spring", "summer"]})

encounter("pond_axe", "연못가의 흰 수염 노인", "The white-bearded man by the pond", ["wilds"], [
    scene("start", "연못가에서 쉬는데 물속에서 흰 수염 노인이 금도끼를 들고 나온다. \"방금 빠뜨린 것이 이것이냐?\" 당신은 아무것도 빠뜨리지 않았다.",
          "Resting by a pond, you see a white-bearded old man rise from the water holding a golden axe. \"Is this what you just dropped?\" You dropped nothing.",
          opt("\"아무것도 빠뜨리지 않았습니다\"", "\"I dropped nothing\"", "노인이 껄껄 웃는다. \"요즘 보기 드문 사람이로군.\" 그가 물로 돌아간 자리에 반짝이는 은덩이가 떠오른다.",
              "The old man laughs heartily. \"A rare one these days.\" Where he sinks back, a gleaming lump of silver floats up.",
              [fx("silver", 40, 90), fx("fame", 2), lore("golden_axe")]),
          opt("\"제 것입니다!\"", "\"That's mine!\"", "노인이 미심쩍은 눈으로 보다가 금도끼를 건넨다. 들어 보니 도금한 납이다. 그래도 팔면 한 끼 값은 된다.", "The old man eyes you doubtfully, then hands it over. It turns out to be gilded lead; still worth a meal.", [fx("silver", 5, 15), lore("golden_axe")], check(80, "charm"),
              ("노인은 혀를 차며 금도끼를 들고 물로 들어간다. 정신을 차려 보니 허리춤 주머니가 가볍다.", "The old man clucks his tongue and sinks with the axe. You find your belt purse lighter.", [fx("silver", -30, -10), fx("stress", 6), lore("golden_axe")])),
          opt("절을 올리고 산신께 길을 묻는다", "Bow and ask the mountain god the way", "노인은 고개를 끄덕이며 지팡이로 산 너머를 가리킨다. 그쪽에 사람이 잘 모르는 옛터가 있다고.",
              "The old man nods and points his staff beyond the mountain: an old site few people know lies that way.",
              [fx("reveal", 1), lore("golden_axe")], requires={"traits": ["pious", "kind", "wanderer"]})),
], weight=3, requires={"terrains": ["mountain", "hills", "forest"]})

encounter("fox_kiss", "고갯길의 고운 아이", "The lovely girl on the hill road", ["road", "alley"], [
    scene("start", "해 질 녘 고갯길에서 고운 아이가 따라붙는다. 눈웃음을 치며 다가와 입을 맞추려 한다. 입속에서 무언가 구슬처럼 빛난다.",
          "At dusk on the hill road a lovely girl falls in step with you, smiling with her eyes, leaning in for a kiss. Something glows like a bead in her mouth.",
          opt("구슬을 삼키고 하늘을 본다", "Swallow the bead and look at the sky", "구슬이 목을 넘어가자 머릿속이 환해진다. 아이는 꼬리 아홉 여우가 되어 달아난다.",
              "As the bead goes down, your mind brightens. The girl flees as a nine-tailed fox.",
              [fx("ability", 2, ability="wisdom"), lore("fox_bead")], check(65, "valour"),
              ("놀라 땅을 보고 말았다. 그래도 발밑 길 하나는 환히 보인다.", "In your fright you looked down. Still, the road at your feet is suddenly clear to you.", [fx("chart", 2), lore("fox_bead")])),
          opt("뿌리치고 달아난다", "Shake her off and run", "뒤에서 여우 웃음소리가 들린다. 한참 달리고 나서야 숨을 돌린다.",
              "A fox's laugh rings behind you. Only after a long run do you catch your breath.",
              [fx("stress", 4), lore("fox_bead")]),
          opt("\"여우님, 장사나 같이 하시지요\"", "\"Lady fox, how about we do business?\"", "아이가 깔깔 웃으며 꼬리를 하나 드러낸다. \"여우비 장터에 오거든 내 이름을 대.\" 그녀는 귀한 물건 하나를 던져 주고 사라진다.",
              "She laughs and shows a single tail. \"Come to the Yeoubi markets and say my name.\" She tosses you something precious and vanishes.",
              [fx("silver", 30, 60), fx("skill", 2, skill="trade"), lore("fox_bead")], check(55, "charm"),
              ("아이가 시큰둥하게 꼬리를 흔들고 사라진다. 주머니가 조금 가볍다.", "She flicks a tail, unimpressed, and is gone. Your purse feels lighter.", [fx("silver", -15, -5)]))),
], weight=3, requires={"hourFrom": 17, "hourTo": 23})

encounter("crane_snare", "덫에 걸린 학", "The crane in the snare", ["wilds", "road"], [
    scene("start", "눈 덮인 들에서 학 한 마리가 덫에 걸려 퍼덕인다. 덫 주인인 사냥꾼이 곧 올 것이다.",
          "In a snowy field a crane flaps, caught in a snare. The hunter who set it will be back soon.",
          opt("덫을 풀어 준다", "Free it", "학이 세 번 머리 위를 돌고 날아간다. 그날 밤 주막 문간에 흰 깃 하나를 짜 넣은 비단 한 필이 놓여 있다.",
              "The crane circles three times overhead and flies off. That night a bolt of silk woven with one white feather lies at the inn door.",
              [fx("silver", 30, 70), fx("stress", -6), lore("crane_weaver")]),
          opt("사냥꾼에게 값을 치르고 풀어 준다", "Pay the hunter and set it free", "사냥꾼이 엽전을 받으며 말한다. \"학을 풀어 준 집엔 베 짜는 처녀가 온다지요.\" 학이 하늘 높이 운다.",
              "Taking the coins, the hunter says: \"A weaving girl comes to the house that frees a crane, they say.\" The crane cries high in the sky.",
              [fx("fame", 2), fx("stress", -8), lore("crane_weaver")], cost=15)),
], weight=2, requires={"seasons": ["winter"]})

encounter("magistrate_ghost", "관아의 첫날 밤", "First night at the magistrate's office", ["office"], [
    scene("start", "관아에서 밤을 지내는데 촛불이 저절로 꺼진다. 피 묻은 옷의 처녀가 문가에 서 있다. 아전들이 왜 이 방을 비워 두었는지 알 것 같다.",
          "Spending the night at the magistrate's office, the candle goes out by itself. A maiden in bloodied clothes stands at the door. You see why the clerks left this room empty.",
          opt("\"무슨 원한이 있어 왔소?\"", "\"What wrong brings you here?\"", "처녀가 대숲과 한 아전의 이름을 말하고 사라진다. 이튿날 그 말대로 되자 고을이 들썩인다.",
              "She names the bamboo grove and a clerk, and vanishes. Next day it is as she said, and the county is in uproar.",
              [fx("fame", 4), fx("relation_ruler", 6), fx("order", 2), lore("wronged_ghost")], check(55, "valour"),
              ("말을 걸려 했지만 목소리가 나오지 않았다. 새벽까지 떨며 앉아 있었다.", "You tried to speak but no voice came. You sat shaking until dawn.", [fx("stress", 14), lore("wronged_ghost")])),
          opt("촛불을 다시 켜고 경을 왼다", "Relight the candle and chant a sutra", "처녀가 고개를 숙이고 물러난다. 아침에 대숲에 가 보니 무덤 하나가 새로 솟아 있다.",
              "She bows her head and withdraws. In the morning you find a fresh mound in the bamboo grove.",
              [fx("skill", 2, skill="faith"), fx("stress", -4), lore("wronged_ghost")], requires={"skill": "core:skill/faith", "skillLevel": 2}),
          opt("방을 뛰쳐나간다", "Bolt from the room", "아전들이 혀를 찬다. \"그분도 첫날 밤을 못 넘기셨지.\" 그들이 옛이야기를 들려준다.",
              "The clerks cluck their tongues. \"He didn't last the first night either.\" They tell you the old story.",
              [fx("stress", 8), lore("wronged_ghost")])),
], weight=2, requires={"hourFrom": 21, "hourTo": 3})

encounter("dry_persimmon", "외딴집 창밖", "Outside the lonely house", ["wilds", "road"], [
    scene("start", "산길 외딴집에 묵는다. 밤새 아기가 울고, 창밖 어둠 속에서 무언가 커다란 것이 숨을 고른다.",
          "You lodge at a lonely house on the mountain road. A baby cries all night, and in the dark outside the window something large is breathing.",
          opt("곶감을 꺼내 아기에게 준다", "Give the baby a dried persimmon", "아기가 울음을 뚝 그친다. 창밖의 숨소리가 허겁지겁 멀어진다. 아기 엄마가 웃으며 옛이야기를 들려준다.",
              "The baby hushes at once. The breathing outside scrambles away. The mother laughs and tells you the old tale.",
              [fx("stress", -6), lore("tiger_persimmon")]),
          opt("활을 들고 나가 본다", "Take your bow and go out", "범 한 마리가 수수밭으로 달아난다. 마을 사람들이 그 범을 쫓아낸 이를 칭송한다.",
              "A tiger bolts into the sorghum. The villagers praise whoever drove it off.",
              [fx("fame", 3), fx("skill", 2, skill="hunting"), lore("tiger_persimmon")], check(60, "valour"),
              ("어둠 속에서 범의 눈과 마주쳤다. 범이 먼저 돌아섰지만 다리가 후들거린다.", "You met the tiger's eyes in the dark. It turned first, but your legs are shaking.", [fx("stress", 12), lore("tiger_persimmon")]))),
], weight=2, requires={"terrains": ["mountain", "hills", "forest"], "hourFrom": 20, "hourTo": 4})

encounter("magpie_morning", "아침 까치", "The morning magpie", ["market", "yard", "temple"], [
    scene("start", "아침부터 까치가 문 앞에서 요란하게 운다. 지나가던 노인이 말한다. \"반가운 손님이 오겠구먼. 까치는 은혜를 아는 새라오.\"",
          "A magpie calls loudly at the door all morning. A passing old man says: \"A welcome guest is coming. The magpie is a bird that knows gratitude.\"",
          opt("까치 이야기를 청한다", "Ask for the magpie story", "노인은 바람재 빈 절의 종 이야기를 들려준다. 이야기가 끝나자 까치가 날아간다.",
              "He tells of the bell of the empty temple at Baramjae. When he finishes, the magpie flies off.",
              [fx("stress", -4), lore("magpie_bell")]),
          opt("까치밥으로 곡식을 뿌려 준다", "Scatter grain for the magpie", "까치가 곡식을 쪼고 지붕에 앉는다. 그날 오후, 길에서 반가운 소식을 듣는다.",
              "It pecks the grain and perches on the roof. That afternoon you hear welcome news on the road.",
              [fx("rumor"), fx("stress", -6), lore("magpie_bell")], cost=2)),
], weight=3)

encounter("star_festival_night", "칠석 밤의 비", "Rain on the Seventh Night", ["market", "yard", "tavern"], [
    scene("start", "칠월 칠석 밤, 처녀들이 마당에 바늘과 실을 늘어놓고 별에 빈다. 가는 비가 내리기 시작한다. \"두 분이 만나셨나 보다!\"",
          "On the seventh night of the seventh month, girls lay out needles and thread in the yard and pray to the stars. A fine rain begins. \"They must have met!\"",
          opt("함께 별에 빈다", "Pray to the stars with them", "누군가 까막까치 다리 이야기를 들려준다. 빗소리가 정답다.",
              "Someone tells of the bridge of crows and magpies. The rain sounds friendly.",
              [fx("stress", -10), lore("magpie_bridge")]),
          opt("짝과 함께 비를 맞으며 걷는다", "Walk in the rain with your love", "한 해 한 번이 아니라 날마다 만날 수 있음이 새삼 고맙다.",
              "Being able to meet not once a year but every day feels newly precious.",
              [fx("stress", -14), lore("magpie_bridge")], requires={"married": True})),
], weight=4, requires={"seasons": ["summer"], "hourFrom": 18, "hourTo": 23})

encounter("turtle_children", "아이들과 거북", "The children and the turtle", ["harbour"], [
    scene("start", "갯가에서 아이들이 막대기로 거북을 뒤집어 놓고 놀린다. 거북의 눈이 이상하게 사람 같다.",
          "On the shore, children have flipped a turtle with sticks and are tormenting it. Its eyes look oddly human.",
          opt("엽전을 주고 거북을 사서 놓아준다", "Buy the turtle and set it free", "거북이 물로 들어가다 한 번 돌아본다. 그날 밤 꿈에 바닷속 궁의 등불이 보인다. 아침에 모래 위에 진주 한 알이 놓여 있다.",
              "Going into the water, the turtle looks back once. That night you dream of lanterns in a palace beneath the sea; in the morning a pearl lies on the sand.",
              [fx("silver", 25, 60), fx("stress", -6), lore("sea_palace_box")], cost=5),
          opt("아이들을 꾸짖어 쫓는다", "Scold the children away", "아이들이 달아나고 거북은 천천히 바다로 간다. 늙은 어부가 다가와 \"거북을 살려 주면 용궁에 간다지\" 하며 옛이야기를 한다.",
              "The children scatter and the turtle crawls slowly to sea. An old fisherman comes over: \"Save a turtle and you go to the dragon palace, they say,\" and tells the tale.",
              [fx("stress", -3), lore("sea_palace_box")])),
], weight=3, requires={"port": True})

encounter("sheaf_dyke", "둑길의 볏단", "The sheaf on the dyke", ["road", "wilds"], [
    scene("start", "들판 둑길 한가운데 볏단 하나가 묶여 서 있다. 형제로 보이는 두 사내가 서로 등을 돌린 채 그 앞에 서 있다. 마을 어른이 둘을 이 길로 보냈다고 한다.",
          "A single bound sheaf stands in the middle of the dyke path. Two men who look like brothers stand before it, backs turned to each other. A village elder sent them along this path, they say.",
          opt("볏단의 내력을 들려주며 화해시킨다", "Tell them the sheaf's story and reconcile them", "형제가 한참을 말없이 서 있다가 동시에 웃음을 터뜨린다. 형제가 고마움의 표시로 쌀 한 말을 내민다.",
              "The brothers stand a long while in silence, then burst out laughing together. They offer you a measure of rice in thanks.",
              [fx("fame", 2), fx("silver", 10, 25), lore("brothers_sheaves")], check(50, "charm"),
              ("형제는 당신 말을 듣는 척도 하지 않는다. 지나던 어른이 대신 볏단 이야기를 들려준다.", "The brothers don't even pretend to listen. A passing elder tells the sheaf's story instead.", [lore("brothers_sheaves")])),
          opt("못 본 척 지나간다", "Pretend you didn't see", "뒤에서 형제의 다투는 소리가 잦아든다. 볏단 하나가 할 일을 하는 모양이다.",
              "Behind you the brothers' quarrel dies down. The sheaf seems to be doing its work.",
              [lore("brothers_sheaves")])),
], weight=2, requires={"terrains": ["plain", "river"], "seasons": ["autumn"]})

encounter("stone_mother", "아기 업은 바위", "The rock carrying a child", ["wilds", "road", "temple"], [
    scene("start", "못가에 아기를 업은 여인 모양의 바위가 서 있다. 바위 앞에 누군가 쌀 한 줌과 짚신 한 켤레를 놓아두었다.",
          "By a pond stands a rock shaped like a woman with a child on her back. Someone has left a handful of rice and a pair of straw sandals before it.",
          opt("쌀 한 줌을 보태고 절한다", "Add a handful of rice and bow", "바람이 못 위를 지나가자 물 밑으로 기와지붕이 비치는 것 같다. 늙은 나무꾼이 그 집 이야기를 들려준다.",
              "As the wind crosses the pond, a tiled roof seems to show beneath the water. An old woodcutter tells you about that house.",
              [fx("stress", -6), fx("skill", 1, skill="faith"), lore("sunken_manor")], cost=1),
          opt("못에서 물고기를 잡는다", "Fish the pond", "낚싯줄이 기와 조각에 걸려 끊어진다. 근처 사람들이 기겁하며 그 못에서는 아무것도 잡지 않는다고 일러 준다.",
              "Your line snags on a roof tile and snaps. Folk nearby, aghast, tell you nothing is ever taken from that pond.",
              [fx("stress", 6), lore("sunken_manor")])),
], weight=2, requires={"terrains": ["river", "plain", "steppe", "hills"]})

encounter("white_horse_tune", "잔치의 마지막 곡", "The last tune of the feast", ["tavern", "yard"], [
    scene("start", "잔치가 끝날 무렵 늙은 악사가 말머리를 새긴 해금을 꺼낸다. 첫 음에 말발굽 소리가 나고, 사람들이 하나둘 조용해진다.",
          "As the feast winds down, an old musician brings out a fiddle carved with a horse's head. Its first note sounds of hooves, and people fall quiet one by one.",
          opt("곡의 내력을 묻는다", "Ask where the tune comes from", "악사는 하늘호수가의 흰 말 이야기를 들려준다. 곡이 끝나자 누군가 운다.",
              "He tells of the white horse by Sky Lake. When the tune ends, someone is weeping.",
              [fx("stress", -8), lore("horsehead_fiddle")]),
          opt("함께 노래를 부른다", "Sing along", "목소리가 해금과 어울린다. 잔치 사람들이 당신 이름을 묻는다.",
              "Your voice blends with the fiddle. The feasters ask your name.",
              [fx("fame", 2), fx("skill", 2, skill="performance"), lore("horsehead_fiddle")], check(50, skill="performance"),
              ("목소리가 갈라졌다. 악사가 너그럽게 웃으며 곡의 내력을 들려준다.", "Your voice cracked. The musician smiles kindly and tells you the tune's story.", [lore("horsehead_fiddle")]))),
], weight=3, requires={"terrains": ["steppe", "hills", "river"]})

encounter("eyeless_dragons", "눈 없는 용 그림", "The eyeless dragons", ["temple", "market"], [
    scene("start", "절벽 절의 벽에 용 두 마리가 그려져 있다. 눈이 비어 있다. 옆에는 갈라진 벽 자국과 빈자리 둘. 젊은 화공이 붓을 들고 망설인다.",
          "Two dragons are painted on the wall of a cliff temple, their eyes empty. Beside them, a crack in the wall and two empty spaces. A young painter hesitates, brush in hand.",
          opt("\"마지막 한 점은 혼자 있을 때 찍는다더군\"", "\"They say the last dot is laid alone\"", "화공이 놀라 당신을 본다. \"그 이야기를 아십니까?\" 그는 붓을 거두고 고맙다며 작은 그림 한 장을 건넨다.",
              "The painter stares at you. \"You know that story?\" He lowers the brush and thanks you with a small painting.",
              [fx("stress", -4), fx("fame", 1), lore("painted_dragon")]),
          opt("눈을 찍으라고 부추긴다", "Urge him to dot the eyes", "화공이 붓을 대자 천둥이 울린다. 아무 일도 없었지만, 둘 다 한참 하늘을 쳐다보았다. 스님이 옛이야기를 들려준다.",
              "As his brush touches, thunder rolls. Nothing happens, but you both stare at the sky a long while. A monk tells you the old tale.",
              [fx("stress", 4), lore("painted_dragon")])),
], weight=2, requires={"cultures": ["core:culture/misttower", "core:culture/cheonwon", "core:culture/amanagi"]})
