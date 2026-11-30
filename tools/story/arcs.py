# The second story cycle: arcs that answer how the player lives.
#  - rise: the hero's own climb from the road to a throne. Each step waits for the post the hero has reached
#    (drifter, captain/chief, courtier/general, governor, ruler), and the crown at the end remembers what was
#    promised on the way up.
#  - nemesis: the one who beat the hero, or whom the hero swore to beat, named by {rival}; it plays only while
#    that person lives.
#  - one dynasty arc per realm, beside the great quarrel each already has: the house's own succession, debts and
#    ghosts, answered by the ruler.
#  - one tale for each of the eight peoples, met by a hero who walks into their lands.
from common import B, C

# ================================================================ the rise

C("rise", "tale", "hero", "입지전", "The rise",
  "길 위의 이름 없는 사람에서 왕좌까지. 오르는 길에 한 약속을 왕관이 기억한다.",
  "From a nameless traveller to a throne. The crown remembers every promise made on the climb.")

B("rs1_road_name", "hero", 1, "길 위의 이름", "A name on the road",
  """{region}의 장터에서 아이들이 {hero}의 이름을 부르며 칼싸움 놀이를 한다. 떠돌이에게 이름이 생긴다는 것은 길이 하나 열린다는 뜻이다. 그리고 길은 언제나 둘 이상으로 갈라진다. 주막 주인이 묻는다. "앞으로 어디로 갈 참이오?\"""",
  """In the market of {region}, children play at swords shouting {hero}'s name. When a wanderer gets a name, a road opens, and roads always fork. The innkeeper asks: "Where will you go from here?\"""",
  chain="rise", gain=4, posts=["drifter", "companion"], minDay=10,
  options=[("사람을 모은다", "Gather people",
            "{hero}는 장터의 떠돌이들에게 밥을 샀다. 다음 날 아침, 일곱 사람이 문 앞에서 기다리고 있었다.",
            "{hero} bought the market's drifters a meal. Next morning seven of them were waiting at the door.", {"fame": 3}),
           ("주군을 찾는다", "Seek a lord to serve",
            "{hero}는 추천장을 써 줄 사람을 찾아 관아 문을 두드렸다. 이름 있는 떠돌이는 문지기도 쉽게 내치지 못한다.",
            "{hero} knocked at the magistrate's gate looking for someone to write a letter of recommendation. Even a gatekeeper hesitates to turn away a wanderer with a name.", {"stress": -3}),
           ("아무 데도 매이지 않는다", "Stay bound to no one",
            "{hero}는 웃으며 다음 고을로 떠났다. 이름은 길 위에서도 자란다.",
            "{hero} laughed and left for the next county. A name grows on the road too.", {"stress": -6})],
  ai=2, wait=10)

B("rs2_first_banner", "hero", 2, "첫 깃발", "The first banner",
  """{hero}의 무리에게 깃발이 필요해졌다. 깃발에 무엇을 그리느냐는 무리가 무엇을 위해 싸우느냐다. 대장장이 출신 하나가 쇠를 그리자 하고, 글을 아는 하나는 글자를 넣자 하며, 가장 어린 하나는 아무것도 그리지 말자고 한다.""",
  """{hero}'s band needs a banner, and what goes on it is what the band fights for. A former smith wants iron on it, the one who can read wants words, and the youngest wants nothing drawn at all.""",
  chain="rise", after=["rs1_road_name"], posts=["captain", "chief"], fame=40,
  options=[("굶주린 자의 밥그릇", "A hungry man's rice bowl",
            "깃발에 빈 밥그릇이 그려졌다. 그 깃발이 지나가는 마을마다 문이 열렸다.",
            "An empty rice bowl went on the banner. Every village it passed opened its doors.", {"fame": 5, "silver": -20}),
           ("이긴 싸움의 수", "A tally of victories",
            "깃발 가장자리에 이긴 싸움마다 칼자국을 하나씩 새기기로 했다. 사람들은 그 칼자국을 세며 모여들었다.",
            "They agreed to cut a notch in the banner's edge for every fight won. Men counted the notches and came.", {"fame": 8, "stress": 4}),
           ("아무것도 없는 흰 천", "Plain white cloth",
            "흰 깃발은 어느 편도 아니었다. 그래서 어느 편이든 {hero}를 살 수 있었다.",
            "A white banner belonged to no side, so any side could buy {hero}.", {"silver": 30})],
  ai=1, wait=10)

B("rs3_kneel", "hero", 3, "무릎을 꿇는 날", "The day of kneeling",
  """{court}의 대전에서 {hero}가 처음으로 무릎을 꿇는다. {ruler}가 내려다보며 묻는다. "그대는 무엇을 위해 내 깃발 아래 서는가?" 대전의 신하들이 숨을 죽인다. 이 대답은 오래 기억될 것이다.""",
  """In the great hall of {court}, {hero} kneels for the first time. {ruler} looks down and asks: "For what do you stand under my banner?" The ministers hold their breath. This answer will be remembered a long time.""",
  chain="rise", after=["rs1_road_name"], posts=["courtier", "general"], fame=55,
  options=[("\"주군을 위해서입니다\"", "\"For you, my lord\"",
            "{ruler}가 고개를 끄덕였다. 대전의 늙은 장수 하나가 {hero}를 오래 바라보았다. 충신은 귀하고, 충신의 끝은 대개 쓸쓸하다.",
            "{ruler} nodded. An old general in the hall watched {hero} a long while. Loyal servants are rare, and their ends are usually lonely.", {"fame": 4}),
           ("\"백성을 위해서입니다\"", "\"For the people\"",
            "몇몇 신하가 얼굴을 찌푸렸다. {ruler}는 웃었지만 눈은 웃지 않았다. 그날 밤 젊은 관리 셋이 {hero}의 숙소를 찾아왔다.",
            "Some ministers frowned. {ruler} smiled, but not with the eyes. That night three young officials came to {hero}'s lodging.", {"fame": 6, "stress": 5}),
           ("\"제 이름을 위해서입니다\"", "\"For my own name\"",
            "대전이 웅성거렸다. {ruler}는 오히려 크게 웃었다. \"정직한 자로군. 정직한 야심가는 거짓 충신보다 쓸모 있다.\"",
            "The hall murmured. {ruler} laughed aloud instead: \"An honest one. An honest schemer is worth more than a false loyalist.\"", {"fame": 8, "stress": 3})],
  ai=0, wait=8)

B("rs4_loyal_test", "hero", 3, "빼앗긴 공", "Credit taken",
  """{hero}가 피 흘려 얻은 승리가 조정의 보고서에서는 {ruler}의 처남의 공으로 바뀌어 있었다. 주군을 위해서라고 대답했던 날이 떠오른다. 지금 말하면 조정이 시끄러워지고, 말하지 않으면 병사들이 실망한다.""",
  """The victory {hero} bled for appears in the court's report as the work of {ruler}'s brother-in-law. {hero} remembers answering 'for you, my lord'. Speak now and the court is in uproar; stay silent and the soldiers lose heart.""",
  chain="rise", after=["rs3_kneel"], chose=[("rs3_kneel", 0)], fame=80, minDay=60,
  options=[("침묵하고 병사들에게 상을 나눈다", "Keep silent and reward the soldiers yourself",
            "{hero}는 제 은으로 병사들에게 상을 내렸다. 공은 잃었지만 병사들은 {hero}의 이름을 잊지 않았다.",
            "{hero} paid the soldiers' rewards from a private purse. The credit was lost, but the soldiers never forgot {hero}'s name.", {"silver": -50, "fame": 6}),
           ("{ruler}에게 직접 아뢴다", "Tell {ruler} directly",
            "{ruler}는 보고서를 고쳤다. 처남은 {hero}를 원수로 삼았다. 바른말은 늘 값을 치른다.",
            "{ruler} corrected the report. The brother-in-law made {hero} an enemy. Plain words always come at a price.", {"fame": 10, "stress": 8})],
  ai=0, wait=10)

B("rs4_people_cabal", "hero", 3, "젊은 관리들의 밤", "The night of the young officials",
  """백성을 위해서라고 대답했던 날 찾아왔던 젊은 관리 셋이 다시 왔다. 그들은 세금 장부 사본을 펼친다. {court}의 세금 절반이 백성에게 닿기 전에 사라진다. "장군께서 앞장서 주시면 조정이 바뀝니다.\"""",
  """The three young officials who came the night {hero} answered 'for the people' are back. They spread out copies of the tax ledgers: half of {court}'s taxes vanish before reaching anyone. "If you lead us, the court will change.\"""",
  chain="rise", after=["rs3_kneel"], chose=[("rs3_kneel", 1)], fame=80, minDay=60,
  options=[("장부를 들고 대전에 나선다", "Take the ledgers to the great hall",
            "탐관 셋이 파직되었다. 장터에서는 {hero}의 이름으로 노래가 불렸고, 조정에서는 {hero}를 경계하는 눈이 늘었다.",
            "Three corrupt officials were dismissed. The markets sang songs with {hero}'s name in them, and more eyes at court watched {hero} warily.", {"fame": 12, "stress": 6}),
           ("때를 기다리라 이른다", "Tell them to wait for the right time",
            "관리들은 실망한 얼굴로 돌아갔다. 장부 사본은 {hero}의 궤짝 밑바닥에 남았다. 언젠가 쓸 날이 올 것이다.",
            "The officials left disappointed. The copied ledgers stayed at the bottom of {hero}'s chest. A day to use them will come.", {"stress": -2})],
  ai=1, wait=10)

B("rs4_ambition_offer", "hero", 3, "은밀한 제안", "A quiet offer",
  """제 이름을 위해서라고 대답했던 {hero}에게 이웃 나라의 밀사가 찾아온다. 밀사는 비단 보자기를 풀어 인장 하나를 보여 준다. "우리 주군께서는 정직한 야심가를 좋아하십니다. 성 셋과 장군의 인장입니다.\"""",
  """To {hero}, who answered 'for my own name', comes an envoy from a neighbouring court. The envoy unwraps a silk cloth and shows a seal: "My lord likes honest schemers. Three castles, and a general's seal.\"""",
  chain="rise", after=["rs3_kneel"], chose=[("rs3_kneel", 2)], fame=80, minDay=60,
  options=[("인장을 받는다", "Take the seal",
            "{hero}는 인장을 품에 넣었다. 아직 쓰지는 않는다. 쓸 수 있는 칼과 쓰는 칼은 다르다.",
            "{hero} tucked the seal away, unused for now. A blade you could draw is not the same as one you draw.", {"silver": 60, "stress": 8}),
           ("밀사를 {ruler}에게 넘긴다", "Hand the envoy to {ruler}",
            "{ruler}는 밀사의 목을 베고 {hero}에게 술을 내렸다. \"정직한 야심가로군.\" 이번에는 웃음에 눈도 함께 웃었다.",
            "{ruler} beheaded the envoy and poured {hero} a cup. \"An honest schemer indeed.\" This time the eyes smiled too.", {"fame": 10})],
  ai=1, wait=8)

B("rs5_first_county", "hero", 4, "첫 고을", "The first county",
  """{hero}가 처음으로 고을 하나를 맡았다. {region}의 관아 마당에 송사를 들고 온 백성들이 줄을 섰다. 첫 송사는 물길 다툼이다. 윗마을은 대대로 물을 먼저 썼고, 아랫마을은 올해 가뭄에 아이 둘을 잃었다.""",
  """{hero} has charge of a county for the first time. In the yard of {region}'s office, people with lawsuits stand in line. The first is a quarrel over water: the upper village has drawn first for generations, and the lower one lost two children in this year's drought.""",
  chain="rise", after=["rs1_road_name"], posts=["governor"], fame=60,
  options=[("옛 법대로 윗마을의 손을 든다", "Uphold the old custom for the upper village",
            "윗마을은 {hero}를 칭송했다. 아랫마을에서는 그 해 겨울 세 집이 고을을 떠났다.",
            "The upper village praised {hero}. That winter three families left the lower village.", {"silver": 20, "stress": 4}),
           ("물을 나누는 날을 정한다", "Set days for sharing the water",
            "누구도 다 만족하지 않았다. 그래서 고을은 조용했다. 좋은 판결은 대개 양쪽이 조금씩 투덜대는 판결이다.",
            "No one was fully satisfied, so the county stayed quiet. A good ruling usually leaves both sides grumbling a little.", {"fame": 6, "stress": -3}),
           ("새 물길을 판다", "Dig a new channel",
            "{hero}는 관아의 은으로 일꾼을 사 새 물길을 냈다. 두 마을이 함께 판 물길에는 {hero}의 이름이 붙었다.",
            "{hero} hired diggers with the office's silver and cut a new channel. The channel the two villages dug together was named after {hero}.", {"fame": 10, "silver": -40})],
  ai=1, wait=10)

B("rs6_crown_loyal", "hero", 5, "충신의 왕관", "The loyal servant's crown",
  """주군을 위해서라고 대답했던 {hero}가 이제 왕좌에 앉았다. 옛 주군의 초상이 아직 대전에 걸려 있다. 신하들이 초상을 내릴지 묻는다. 새 왕은 옛 왕의 그림자 아래 다스릴 수 없다고 한다.""",
  """{hero}, who once answered 'for you, my lord', now sits the throne. The old lord's portrait still hangs in the great hall. The ministers ask whether to take it down: a new king, they say, cannot rule in an old king's shadow.""",
  chain="rise", after=["rs3_kneel"], chose=[("rs3_kneel", 0)], posts=["ruler"],
  options=[("초상을 그대로 둔다", "Leave the portrait",
            "초상은 남았다. 옛 신하들은 {hero}를 의심하지 않았고, 새 신하들은 {hero}가 무엇을 지키는 사람인지 알았다.",
            "The portrait stayed. The old ministers never doubted {hero}, and the new ones understood what {hero} kept faith with.", {"fame": 8, "stress": -4}),
           ("초상을 사당으로 옮긴다", "Move the portrait to the shrine",
            "초상은 사당으로 갔고 대전은 넓어졌다. {hero}는 제삿날마다 홀로 사당에 들렀다.",
            "The portrait went to the shrine and the hall felt wider. On every memorial day {hero} visited the shrine alone.", {"fame": 4})],
  ai=0, wait=10)

B("rs6_crown_people", "hero", 5, "백성의 왕관", "The people's crown",
  """백성을 위해서라고 대답했던 {hero}가 왕좌에 앉았다. 즉위식 날, 궁 밖에 백성들이 모여 세금을 줄여 달라 청한다. 그런데 국고는 비어 있고, 국경 너머에서는 군대가 움직인다.""",
  """{hero}, who once answered 'for the people', takes the throne. On coronation day, people gather outside the palace asking for lower taxes. But the treasury is empty, and beyond the border armies are moving.""",
  chain="rise", after=["rs3_kneel"], chose=[("rs3_kneel", 1)], posts=["ruler"],
  options=[("약속대로 세금을 줄인다", "Cut the taxes as promised",
            "궁 밖에서 환호가 터졌다. 그날 밤 재정을 맡은 신하가 사직서를 올렸다. 약속을 지키는 왕은 장부와 싸워야 한다.",
            "Cheers broke out beyond the walls. That night the minister of revenue resigned. A king who keeps promises must fight the ledgers.", {"fame": 12, "stress": 8}),
           ("전쟁이 끝나면 줄이겠다고 한다", "Promise cuts once the war is over",
            "백성들은 흩어졌다. 몇은 고개를 끄덕였고, 몇은 침을 뱉었다. 장터에서는 '왕이 되면 다 똑같다'는 노래가 돌았다.",
            "The crowd dispersed; some nodded, some spat. In the markets a song went round: 'Crowned, they're all the same.'", {"silver": 40, "stress": 4})],
  ai=1, wait=8)

B("rs6_crown_name", "hero", 5, "이름의 왕관", "The crown of a name",
  """제 이름을 위해서라고 대답했던 {hero}가 왕좌에 앉았다. 이름은 이제 천하에 닿았다. 사관이 실록에 남길 즉위의 말을 청한다. 한 글자 한 글자가 백 년 뒤에도 읽힐 것이다.""",
  """{hero}, who once answered 'for my own name', takes the throne. The name now reaches every corner of the world. The court historian asks for the words of accession to set in the annals; every character will still be read in a hundred years.""",
  chain="rise", after=["rs3_kneel"], chose=[("rs3_kneel", 2)], posts=["ruler"],
  options=[("\"나는 내 이름을 위해 여기 왔다\"", "\"I came here for my name\"",
            "사관의 붓이 잠시 멈추었다가 그대로 적었다. 백 년 뒤의 사람들은 이 왕을 가장 정직한 왕이라 불렀다.",
            "The historian's brush paused, then wrote it down. A hundred years later people called this the most honest of kings.", {"fame": 15, "stress": -4}),
           ("\"하늘이 나를 불렀다\"", "\"Heaven called me\"",
            "사관은 아무 말 없이 적었다. 실록에는 하늘의 부름이 남았고, 장터의 노래에는 그날의 대전이 남았다.",
            "The historian wrote it without a word. The annals kept heaven's call; the market songs kept the day in the hall.", {"fame": 8})],
  ai=1, wait=8)

B("rs7_old_inn", "hero", 5, "옛 주막으로", "Back to the old inn",
  """왕이 된 {hero}가 미복을 하고 처음 이름이 났던 장터의 주막을 찾는다. 주인은 늙었고, 장터 아이들은 이제 {hero}의 이름이 아니라 {hero}의 군대 이름을 부르며 논다. 주인이 {hero}를 알아보고 묻는다. "그때 어디로 간다 했었지요?\"""",
  """Now a king, {hero} goes in plain clothes to the market inn where the name was first spoken. The innkeeper has grown old, and the market children now play shouting the name of {hero}'s army, not {hero}'s own. The innkeeper recognises {hero}: "Where was it you said you were going, back then?\"""",
  chain="rise", after=["rs1_road_name"], posts=["ruler"], fame=120, minDay=200,
  options=[("\"여기까지 오려고 했지요\"", "\"I meant to come this far\"",
            "주인은 웃으며 그때처럼 국밥을 말아 주었다. 값은 그때와 같았다.",
            "The innkeeper laughed and served soup and rice as before. The price was the same as back then.", {"stress": -12}),
           ("\"아직 가는 중입니다\"", "\"I am still on the way\"",
            "주인은 고개를 끄덕이고 술 한 병을 싸 주었다. \"길 위의 사람한테는 이게 필요하지.\"",
            "The innkeeper nodded and wrapped up a bottle: \"Someone still on the road needs this.\"", {"fame": 5, "stress": -6})],
  ai=0, wait=10)

# ================================================================ the nemesis

C("nemesis", "tale", "hero", "숙적", "The nemesis",
  "나를 꺾었거나 내가 꺾겠다고 맹세한 단 한 사람. 그가 살아 있는 동안 이야기는 끝나지 않는다.",
  "The one who beat you, or whom you swore to beat. While they live, the story is not over.")

B("nm1_name", "hero", 2, "잊히지 않는 이름", "A name that will not fade",
  """밤마다 {hero}는 {rival}의 얼굴을 꿈에서 본다. 싸움의 순간이 몇 번이고 되감긴다. 아침에 칼을 닦다가 {hero}는 손을 멈춘다. 이 이름을 어떻게 품고 살 것인가.""",
  """Night after night {hero} sees {rival}'s face in dreams, the moment of the fight rewound again and again. Polishing a blade one morning, {hero} stops. How is this name to be carried?""",
  chain="nemesis", nemesis=True, minDay=5,
  options=[("칼에 그 이름을 새긴다", "Carve the name on the blade",
            "칼등에 {rival}의 이름이 새겨졌다. 칼을 뽑을 때마다 그 이름이 먼저 나온다.",
            "{rival}'s name was cut into the back of the blade. Every time it is drawn, the name comes out first.", {"fame": 3, "stress": 6}),
           ("이름을 묻고 수련한다", "Bury the name and train",
            "{hero}는 그 이름을 입에 올리지 않았다. 대신 새벽마다 남보다 한 시진 먼저 일어났다.",
            "{hero} never spoke the name. Instead {hero} rose an hour before everyone else, every dawn.", {"stress": -4}),
           ("그에게 편지를 쓴다", "Write to them",
            "\"다음에 만나면 결판을 내자.\" 짧은 편지가 {rival}에게 갔다. 답장은 더 짧았다. \"기다리겠다.\"",
            "\"Next time we meet, we settle it.\" A short letter went to {rival}. The reply was shorter: \"I'll be waiting.\"", {"fame": 5})],
  ai=1, wait=8)

B("nm2_shadow", "hero", 3, "숙적의 그림자", "The nemesis's shadow",
  """{region}에 들어서자 사람들이 {hero}를 보고 수군댄다. {rival}가 먼저 이곳을 지나며 {hero}가 겁쟁이라는 소문을 퍼뜨렸다고 한다. 주막 벽에는 {hero}를 비웃는 낙서까지 있다.""",
  """Arriving in {region}, {hero} hears people whispering. {rival} passed through first, they say, spreading word that {hero} is a coward. There is even a mocking scrawl on the inn wall.""",
  chain="nemesis", nemesis=True, after=["nm1_name"], fame=30, minDay=40,
  options=[("낙서 옆에 답을 적는다", "Write a reply beside the scrawl",
            "{hero}는 낙서 옆에 한 줄을 적었다. '다음 장에서 보자.' 주막 손님들이 그 줄을 보러 몰려들었다.",
            "{hero} wrote one line beside it: 'See you at the next market.' Guests crowded in to see it.", {"fame": 6, "stress": -2}),
           ("소문을 이긴 싸움으로 덮는다", "Bury the rumour under a won fight",
            "그 주에 {hero}는 고을의 산적을 소탕했다. 소문은 다른 소문에 덮였다.",
            "That week {hero} cleared the county's bandits. One rumour was buried under another.", {"fame": 8, "stress": 4}),
           ("웃어넘긴다", "Laugh it off",
            "{hero}는 낙서를 보고 웃었다. 웃는 사람을 겁쟁이라 부르기는 어렵다.",
            "{hero} laughed at the scrawl. It is hard to call someone laughing a coward.", {"stress": -6})],
  ai=2, wait=8)

B("nm3_rival_in_need", "hero", 4, "곤경에 빠진 숙적", "The nemesis in trouble",
  """{rival}가 매복에 걸려 {region} 근처 골짜기에 갇혔다는 전갈이 온다. 지금 가면 구할 수 있고, 가지 않으면 오늘 밤이 그의 마지막 밤일 것이다. 부하들이 {hero}의 얼굴만 본다.""",
  """Word comes that {rival} has been ambushed and is trapped in a valley near {region}. Go now and they can be saved; stay, and tonight is their last. The band looks only at {hero}'s face.""",
  chain="nemesis", nemesis=True, after=["nm2_shadow"], fame=50, minDay=90,
  options=[("구하러 간다", "Ride to the rescue",
            "{hero}는 골짜기 입구를 뚫었다. {rival}는 고맙다는 말 대신 이렇게 말했다. \"이 빚은 칼로 갚겠다.\" 그게 그다운 고마움이었다.",
            "{hero} broke the mouth of the valley. Instead of thanks {rival} said: \"I'll repay this with my blade.\" That was their kind of gratitude.", {"fame": 12, "stress": 6}),
           ("가지 않는다", "Do not go",
            "{hero}는 그날 밤 잠들지 못했다. 새벽에 들려온 소식은 {rival}가 살아 나왔다는 것이었다. 숙적은 쉽게 죽지 않는다.",
            "{hero} did not sleep that night. At dawn the news came that {rival} had fought free. A nemesis does not die easily.", {"stress": 10})],
  ai=1, wait=4)

B("nm4_last_meeting", "hero", 5, "마지막 대면", "The last meeting",
  """수많은 싸움 끝에 {hero}와 {rival}가 {region}의 들판에서 단둘이 마주 섰다. 둘 다 늙었다. 둘 다 서로가 없었다면 이만큼 오지 못했을 것을 안다. {rival}가 칼을 뽑지 않고 묻는다. "아직도 끝을 봐야겠나?\"""",
  """After countless fights, {hero} and {rival} face each other alone on a field in {region}. Both have grown old, and both know neither would have come this far without the other. {rival} does not draw, but asks: "Do we still need to see the end?\"""",
  chain="nemesis", nemesis=True, after=["nm2_shadow"], fame=100, minDay=240,
  options=[("칼을 뽑는다", "Draw",
            "들판에 칼 소리가 한 번 울렸다. 누가 이겼는지는 들판만 안다. 둘 다 그날 저녁 각자의 진으로 돌아갔다.",
            "A single clash rang across the field. Only the field knows who won. Both went back to their own camps that evening.", {"fame": 15, "stress": -8}),
           ("술병을 꺼낸다", "Bring out a bottle",
            "둘은 들판에 앉아 해가 질 때까지 마셨다. 숙적은 끝까지 숙적이었다. 다만 그날 이후 서로의 흉을 남에게서 듣는 것을 견디지 못했다.",
            "They sat in the field and drank until sundown. A nemesis stays a nemesis to the end; but from that day neither could stand hearing the other run down by someone else.", {"fame": 8, "stress": -14})],
  ai=1, wait=6)

# ================================================================ dynasty arcs, one per realm


def dyn(chain, culture, ko, en, sko, sen, beats):
    C(chain, "realm", "court", ko, en, sko, sen)
    first = beats[0][0]
    for i, (name, act, bko, ben, tko, ten, opts, extra) in enumerate(beats):
        kw = dict(chain=chain, cultures=[culture])
        kw.update(extra)
        B(name, "court", act, bko, ben, tko, ten, options=opts, ai=kw.pop("ai", 0), wait=kw.pop("wait", 12), **kw)


dyn("gi_mourning", "cheonwon", "삼년상", "Three years of mourning",
    "선황의 상을 삼 년 치를지, 전쟁 중에 상복을 벗을지. 천원의 예법이 황가를 묶는다.",
    "Whether to mourn the late emperor three full years or put off mourning in wartime. Cheonwon's rites bind the house.", [
    ("gm1_mourning", 2, "상복을 입은 조정", "A court in mourning",
     """선황의 기일이 돌아왔다. 예부는 {ruler}에게 남은 상기를 모두 채우라 청한다. 상중에는 군을 일으키지 않는 것이 기씨 황가의 법이다. 병부는 지금 군을 멈추면 국경이 무너진다고 맞선다.""",
     """The anniversary of the late emperor's death has come. The Ministry of Rites asks {ruler} to complete the full period of mourning: by the law of the Gi house, no army marches during mourning. The Ministry of War answers that if the army halts now, the border will fall.""",
     [("예법대로 상을 다 치른다", "Keep the full mourning", "대전에 곡소리가 이어졌다. 선비들은 {ruler}를 칭송했고, 국경의 장수들은 이를 갈았다.", "Wailing filled the hall. Scholars praised {ruler}; border generals ground their teeth.", {}),
      ("상복을 벗고 군을 움직인다", "Set aside mourning and march", "{ruler}는 상복 위에 갑옷을 입었다. 예부 상서가 관을 벗어 대전 바닥에 내려놓았다.", "{ruler} put armour on over the mourning robes. The Minister of Rites took off his cap and laid it on the hall floor.", {})],
     dict(minDay=40, ai=1)),
    ("gm2_scholars_kneel", 3, "궐문 앞의 선비들", "Scholars at the palace gate",
     """상복을 벗은 일로 전국의 유생 삼백이 궐문 앞에 엎드렸다. 그들은 {ruler}가 예를 저버렸다고 상소한다. 사흘째 비가 내리는데도 아무도 일어나지 않는다.""",
     """Over the setting aside of mourning, three hundred scholars from across the realm lie prostrate before the palace gate, petitioning that {ruler} has abandoned the rites. It has rained three days, and no one rises.""",
     [("문을 열고 맞이한다", "Open the gate and receive them", "{ruler}는 비를 맞으며 나가 유생들에게 우산을 씌웠다. 상소는 거두어졌고, 그 장면은 그림이 되어 오래 남았다.", "{ruler} went out into the rain and held umbrellas over the scholars. The petition was withdrawn, and the scene was painted and long remembered.", {}),
      ("우두머리를 귀양 보낸다", "Exile their leaders", "우두머리 일곱이 남쪽 섬으로 갔다. 궐문 앞은 조용해졌다. 대신 서원마다 {ruler}의 이름이 붓끝에서 차가워졌다.", "Seven leaders went to the southern isles and the gate fell quiet. Instead, in every academy, {ruler}'s name grew cold at the brush tip.", {})],
     dict(after=["gm1_mourning"], chose=[("gm1_mourning", 1)], minDay=90)),
    ("gm2_border_falls", 3, "상중에 무너진 관문", "A pass lost in mourning",
     """상을 치르는 동안 북쪽 관문 하나가 무너졌다. 수비 장수는 구원군을 기다리다 전사했다. 그의 아들이 상소를 들고 올라왔다. "예법이 내 아비를 죽였습니다.\"""",
     """While the court mourned, a northern pass fell. Its commander died waiting for relief. His son has come with a petition: "The rites killed my father.\"""",
     [("아들을 장수로 삼는다", "Make the son a general", "아들은 아비의 투구를 쓰고 북쪽으로 갔다. 예부는 침묵했다.", "The son went north wearing his father's helmet. The Ministry of Rites kept silent.", {}),
      ("예법을 지킨 일을 고집한다", "Insist the rites were right", "아들은 궐문을 떠나며 갓끈을 끊었다. 그해 북쪽 고을 셋이 세금을 늦게 바쳤다.", "Leaving the gate, the son cut the strings of his hat. That year three northern counties paid their taxes late.", {})],
     dict(after=["gm1_mourning"], chose=[("gm1_mourning", 0)], minDay=90)),
])

dyn("hanmoe_election", "hanmoe", "서른세 번째 대성주", "The thirty-third great castellan",
    "한뫼 연합의 다음 대성주는 활로 뽑을지, 표로 뽑을지.",
    "Whether the Hanmoe league picks its next great castellan by the bow or by the vote.", [
    ("he1_bow_or_vote", 2, "활이냐 표냐", "Bow or vote",
     """흰뫼 아래 성주 회의가 열렸다. 옛 법은 활쏘기로 대성주를 뽑는다. 젊은 성주들은 이제 표로 뽑자고 한다. 활 잘 쏘는 자가 나라를 잘 다스린다는 법은 없다는 것이다. {ruler}의 한마디가 회의의 방향을 정할 것이다.""",
     """The council of castellans meets beneath Huinmoe. Old law chooses the great castellan by archery; the young castellans want a vote now, since a good shot is no proof of a good ruler. One word from {ruler} will set the council's course.""",
     [("활을 지킨다", "Keep the bow", "늙은 성주들이 활을 들어 하늘에 쏘았다. 한뫼에서 그것은 박수다.", "The old castellans shot arrows into the sky, which in Hanmoe is applause.", {}),
      ("표를 받아들인다", "Accept the vote", "젊은 성주들이 환호했다. 늙은 성주 셋은 활을 꺾어 회의장에 두고 떠났다.", "The young castellans cheered. Three old ones broke their bows, left them in the hall and walked out.", {})],
     dict(minDay=40, ai=0)),
    ("he2_three_left", 3, "활을 꺾은 성주들", "The castellans who broke their bows",
     """활을 꺾고 떠난 늙은 성주 셋이 산성에 들어앉아 연합의 부름에 답하지 않는다. 그들의 성은 북쪽 고갯길 셋을 쥐고 있다. 사신을 보내면 활로 답할지도 모른다.""",
     """The three old castellans who broke their bows have shut themselves in their mountain forts and answer no summons of the league. Their forts hold three northern passes. An envoy might be answered with arrows.""",
     [("직접 찾아가 활을 돌려준다", "Go in person and return their bows", "{ruler}는 새 활 셋을 지고 산을 올랐다. 셋 중 둘이 문을 열었다.", "{ruler} climbed the mountain carrying three new bows. Two of the three opened their gates.", {}),
      ("고갯길을 다른 성주에게 준다", "Give the passes to other castellans", "고갯길은 새 주인을 맞았다. 늙은 성주들은 산성에서 겨울을 났고, 봄이 와도 내려오지 않았다.", "The passes got new masters. The old castellans wintered in their forts and did not come down in spring.", {})],
     dict(after=["he1_bow_or_vote"], chose=[("he1_bow_or_vote", 1)], minDay=90)),
    ("he2_young_bow", 3, "활을 든 젊은이", "A youth with a bow",
     """활쏘기 대회에서 화전민의 딸이 모든 성주를 이겼다. 옛 법대로라면 그녀가 다음 대성주다. 성주들이 술렁인다. 그녀는 글도 모르고 성도 없다.""",
     """At the archery contest, a slash-and-burn farmer's daughter has beaten every castellan. By the old law, she is the next great castellan. The castellans stir: she cannot read and holds no castle.""",
     [("법대로 그녀를 세운다", "Raise her by the law", "{ruler}는 제 활을 그녀에게 건넸다. 한뫼의 노래가 하나 늘었다.", "{ruler} handed her their own bow. Hanmoe gained one more song.", {}),
      ("성을 먼저 주고 때를 기다린다", "Give her a castle first and wait", "그녀는 작은 산성을 받았다. 십 년 뒤 그녀가 어떤 성주가 될지는 아무도 모른다.", "She received a small mountain fort. What castellan she will be in ten years, no one knows.", {})],
     dict(after=["he1_bow_or_vote"], chose=[("he1_bow_or_vote", 0)], minDay=90)),
])

dyn("kurokawa_heir", "amanagi", "두 번째 칼", "The second blade",
    "쿠로카와의 후계를 결투로 정할지, 무녀의 점으로 정할지.",
    "Whether the Kurokawa heir is settled by a duel or by the shrine maiden's divination.", [
    ("ku1_two_heirs", 2, "두 후계자", "Two heirs",
     """{ruler}의 두 자식이 같은 날 같은 칼을 원한다. 맏이는 칼을 잘 쓰고, 둘째는 사람을 잘 쓴다. 쿠로카와의 법은 결투, 무녀의 법은 점이다. 어느 법을 따르든 하나는 섬을 떠날 것이다.""",
     """Both of {ruler}'s children want the same blade on the same day. The elder handles a sword well; the younger handles people well. Kurokawa law says duel; the shrine maiden's law says divination. Whichever law is followed, one of them will leave the isles.""",
     [("결투로 정한다", "Settle it by duel", "맏이가 이겼다. 둘째는 칼을 돌려받고 고개를 숙인 뒤 배에 올랐다.", "The elder won. The younger had the blade returned, bowed, and boarded a ship.", {}),
      ("무녀에게 점을 청한다", "Ask the maiden to divine", "무녀는 둘째를 가리켰다. 맏이는 사당 앞에서 칼을 뽑을 뻔했다.", "The maiden pointed to the younger. The elder almost drew before the shrine.", {})],
     dict(minDay=40, ai=0)),
    ("ku2_exile_returns", 4, "돌아온 둘째", "The younger returns",
     """섬을 떠났던 둘째가 상선 스무 척과 함께 돌아왔다. 바다 건너에서 장사로 큰돈을 벌었다고 한다. 둘째는 칼이 아니라 장부를 들고 맏이 앞에 섰다.""",
     """The younger child who left the isles has come back with twenty merchant ships, rich from trade across the sea. The younger stands before the elder holding not a blade but a ledger.""",
     [("둘째에게 바다를 맡긴다", "Give the younger the sea", "섬의 항구들이 둘째에게 넘어갔다. 쿠로카와는 처음으로 칼과 돛을 함께 가졌다.", "The isles' harbours passed to the younger. For the first time the Kurokawa held both blade and sail.", {}),
      ("상선을 압수한다", "Seize the ships", "상선은 섬의 것이 되었다. 둘째는 다시 떠났고, 이번에는 돌아오지 않겠다고 했다.", "The ships became the isles'. The younger left again, and this time said they would not return.", {})],
     dict(after=["ku1_two_heirs"], chose=[("ku1_two_heirs", 0)], minDay=120)),
    ("ku2_elder_blade", 4, "사당 앞의 칼", "A blade before the shrine",
     """점에서 밀려난 맏이가 밤에 사당으로 갔다. 무녀를 베려 했는지, 제 칼을 바치려 했는지는 아무도 모른다. 새벽에 맏이는 사당 계단에 앉아 있었고, 칼은 칼집에 있었다. 무녀가 {ruler}에게 처분을 묻는다.""",
     """The elder, passed over by the divination, went to the shrine at night. Whether to cut down the maiden or offer up the blade, no one knows. At dawn the elder sat on the shrine steps, the blade still sheathed. The maiden asks {ruler} what is to be done.""",
     [("맏이를 무녀의 호위로 삼는다", "Make the elder the maiden's guard", "맏이는 평생 사당 문을 지켰다. 섬사람들은 그 칼을 '두 번째 칼'이라 불렀다.", "The elder guarded the shrine gate for life. The islanders called that sword 'the second blade'.", {}),
      ("맏이를 먼 섬으로 보낸다", "Send the elder to a far isle", "맏이는 먼 섬에서 검술 도장을 열었다. 십 년 뒤 그 도장의 제자들이 섬의 칼잡이 절반이 되었다.", "The elder opened a sword school on a far isle. Ten years later its pupils were half the isles' swordsmen.", {})],
     dict(after=["ku1_two_heirs"], chose=[("ku1_two_heirs", 1)], minDay=120)),
])

dyn("shah_debts", "karamsar", "샤의 어음", "The shah's notes",
    "샤가 남긴 어음을 갚을지, 찢을지. 카람사르의 왕관은 장부 위에 앉아 있다.",
    "Whether to honour the shah's notes or tear them up. Karamsar's crown sits on a ledger.", [
    ("sd1_notes", 2, "선대의 어음", "The late shah's notes",
     """선대 샤가 전쟁 비용으로 발행한 어음이 만기를 맞았다. 상단들이 어음 다발을 들고 궁에 모였다. 모두 갚으면 국고가 비고, 갚지 않으면 다음 전쟁에 돈을 빌려줄 상단이 없다.""",
     """The notes the late shah issued to pay for the war have come due. Caravan houses gather at the palace with bundles of them. Paying all of them empties the treasury; refusing leaves no house willing to lend for the next war.""",
     [("모두 갚는다", "Pay every note", "국고가 비었다. 대신 사막 너머 모든 상단이 {court}의 어음을 금처럼 받았다.", "The treasury emptied. In return, every caravan beyond the desert took {court}'s notes like gold.", {}),
      ("이자를 깎고 기한을 늘린다", "Cut the interest and extend the terms", "상단들은 투덜대며 새 어음을 받았다. 가장 큰 상단 하나는 받지 않았다.", "The houses grumbled and accepted new notes. The largest one did not.", {})],
     dict(minDay=40, ai=1)),
    ("sd2_great_house", 3, "가장 큰 상단", "The greatest house",
     """새 어음을 거부한 가장 큰 상단이 오아시스 셋의 물길을 막았다. 상단주는 샤를 만나기 전에는 물을 풀지 않겠다고 한다. 상단주가 원하는 것은 은이 아니라 대신의 자리다.""",
     """The greatest house, having refused the new notes, has dammed the channels of three oases. Its master will not release the water without an audience, and wants not silver but a minister's seat.""",
     [("대신 자리를 준다", "Give the seat", "상단주가 대신이 되었다. 오아시스에 물이 흘렀고, 조정에는 장부 냄새가 났다.", "The house master became a minister. Water flowed to the oases, and the court smelled of ledgers.", {}),
      ("군을 보내 물길을 연다", "Send troops to open the channels", "물길은 열렸다. 상단은 사막 너머로 옮겨 갔고, 그해 대상의 절반이 다른 길로 다녔다.", "The channels opened. The house moved beyond the desert, and that year half the caravans took other roads.", {})],
     dict(after=["sd1_notes"], chose=[("sd1_notes", 1)], minDay=90)),
])

dyn("loengard_dukes", "eldmark", "일곱 공작의 의자", "The seven dukes' chairs",
    "왕관을 다음 공작에게 넘길 때, 일곱 의자 가운데 누가 먼저 일어서는가.",
    "When the crown passes to the next duke, which of the seven chairs rises first.", [
    ("ld1_empty_chair", 2, "빈 의자", "The empty chair",
     """일곱 공작 회의에서 한 의자가 비었다. 북쪽 공작이 병을 핑계로 오지 않았다. 그가 오지 않으면 왕관의 다음 주인을 정할 수 없다. 대주교는 성유물을 들고 북쪽으로 가겠다고 하고, 원수는 기사단을 보내겠다고 한다.""",
     """One chair stands empty at the council of seven dukes: the northern duke pleads illness. Without him, the crown's next holder cannot be named. The archbishop offers to carry a relic north; the marshal offers to send the knights.""",
     [("대주교를 보낸다", "Send the archbishop", "북쪽 공작은 성유물 앞에서 무릎을 꿇었고, 다음 회의에 나왔다. 대주교의 목소리가 커졌다.", "The northern duke knelt before the relic and came to the next council. The archbishop's voice grew louder.", {}),
      ("기사단을 보낸다", "Send the knights", "북쪽 공작은 성문을 닫았다. 겨울 내내 북쪽 길에서 기사와 궁수가 서로를 노려보았다.", "The northern duke shut his gates. All winter, knights and archers glared at each other on the northern road.", {})],
     dict(minDay=40, ai=0)),
    ("ld2_relic_price", 3, "성유물의 값", "The price of the relic",
     """대주교가 북쪽에서 돌아와 공작 회의의 여덟 번째 의자를 청한다. 성유물로 왕관을 지켰으니 교회도 왕관의 다음 주인을 정하는 데 한 표를 가져야 한다는 것이다.""",
     """Back from the north, the archbishop asks for an eighth chair at the council: having saved the crown with a relic, the church should have a vote in naming its next holder.""",
     [("여덟 번째 의자를 놓는다", "Add the eighth chair", "회의장에 의자가 하나 늘었다. 공작들의 눈이 일제히 대주교에게 갔다.", "The council hall gained a chair. Every duke's eyes went to the archbishop.", {}),
      ("성유물에 감사만 드린다", "Offer thanks to the relic only", "대주교는 미소를 지으며 물러났다. 그해 교회는 왕실 금고에 빌려준 돈을 모두 돌려 달라고 했다.", "The archbishop withdrew smiling. That year the church called in every loan it had made to the royal treasury.", {})],
     dict(after=["ld1_empty_chair"], chose=[("ld1_empty_chair", 0)], minDay=90)),
    ("ld2_north_winter", 3, "북쪽의 겨울", "Winter in the north",
     """북쪽 길의 대치가 석 달째다. 기사들은 굶고 있고, 북쪽 공작의 성에서는 연회 소리가 들린다. 원수는 공성을, 재상은 혼인을 권한다. 북쪽 공작에게는 미혼의 딸이 있다.""",
     """The standoff on the northern road enters its third month. The knights are starving while feasting is heard from the northern duke's castle. The marshal urges a siege; the chancellor urges a marriage, for the northern duke has an unwed daughter.""",
     [("혼인을 청한다", "Propose a marriage", "봄에 혼례가 열렸다. 일곱 의자는 다시 채워졌고, 북쪽 공작은 사위 편에 앉았다.", "The wedding was held in spring. The seven chairs were full again, and the northern duke sat on his son-in-law's side.", {}),
      ("성을 친다", "Storm the castle", "성은 함락되었다. 일곱 번째 의자에는 원수가 앉았고, 다른 공작들은 그 의자를 오래 쳐다보았다.", "The castle fell. The marshal took the seventh chair, and the other dukes stared at it a long time.", {})],
     dict(after=["ld1_empty_chair"], chose=[("ld1_empty_chair", 1)], minDay=90)),
])

dyn("khan_gathering", "jargai", "다음 모임불", "The next gathering fire",
    "칸은 모임불에서 뽑힌다. 이번 겨울 불 앞에 누가 설 것인가.",
    "A khan is chosen at the gathering fire. Who stands before it this winter?", [
    ("kg1_fire", 2, "모임불을 피울 날", "The day to light the fire",
     """일곱 부족의 장로들이 겨울 모임불을 피울 날을 묻는다. 칸이 살아 있는 동안 모임불을 피우는 것은 칸을 다시 뽑는다는 뜻이다. 그러나 피우지 않으면, 장로들은 칸이 불을 두려워한다고 말할 것이다.""",
     """The elders of the seven tribes ask when to light the winter gathering fire. Lighting it while a khan lives means choosing the khan again; leaving it unlit, the elders will say the khan fears the fire.""",
     [("불을 피우고 다시 뽑힌다", "Light the fire and stand again", "{ruler}는 불 앞에 섰다. 일곱 부족 가운데 다섯이 말을 내렸다. 다섯이면 칸이다.", "{ruler} stood before the fire. Five of the seven tribes dismounted. Five is enough for a khan.", {}),
      ("전쟁을 핑계로 미룬다", "Put it off for the war", "불은 피워지지 않았다. 두 부족이 그해 봄 따로 이동했다.", "The fire went unlit. Two tribes moved off on their own that spring.", {})],
     dict(minDay=40, ai=0)),
    ("kg2_two_tribes", 3, "따로 간 두 부족", "The two tribes that rode apart",
     """따로 이동한 두 부족이 남쪽 목초지에서 자기들만의 모임불을 피웠다는 소식이다. 그들이 새 칸을 뽑으면 초원에 칸이 둘이 된다. 늙은 장로 하나가 말한다. "말 젖을 보내시오. 칼보다 빠르오.\"""",
     """News comes that the two tribes who rode apart have lit their own gathering fire on the southern pastures. If they choose a khan, the steppe will have two. An old elder says: "Send mare's milk. It travels faster than blades.\"""",
     [("말 젖과 선물을 보낸다", "Send mare's milk and gifts", "두 부족의 장로들이 선물을 받고 불을 껐다. 그들은 가을에 돌아왔다.", "The two tribes' elders accepted the gifts and put out their fire. They came back in autumn.", {}),
      ("기병을 보내 불을 끈다", "Send riders to put out the fire", "불은 꺼졌다. 두 부족의 젊은이들은 그 일을 잊지 않았다.", "The fire was put out. The young of the two tribes did not forget it.", {})],
     dict(after=["kg1_fire"], chose=[("kg1_fire", 1)], minDay=90)),
])

dyn("wheel_regent", "mahadipa", "바퀴 곁의 왕비", "The queen beside the wheel",
    "어린 왕을 대신해 바퀴를 굴릴 이는 왕비인가, 사제인가.",
    "Who turns the wheel for a child king: the queen mother, or the priests?", [
    ("wr1_queen_mother", 2, "왕비의 청", "The queen mother's request",
     """왕비가 {ruler}에게 청한다. 왕자가 아직 어리니, 만일의 날이 오면 바퀴를 자신에게 맡겨 달라는 것이다. 사제들은 바퀴는 성스러운 것이라 여인이 굴린 적이 없다고 한다. 그러나 남쪽 왕국 셋은 이미 왕비가 다스린다.""",
     """The queen mother petitions {ruler}: the prince is young, so should the day come, let the wheel be entrusted to her. The priests say the wheel is sacred and no woman has ever turned it; yet three southern kingdoms are already ruled by queens.""",
     [("왕비에게 맡긴다고 적는다", "Write it down for the queen", "왕비는 문서를 받아 향을 피웠다. 사제들은 그날 저녁 기도 시간을 두 배로 늘렸다.", "The queen took the document and lit incense. That evening the priests doubled their hours of prayer.", {}),
      ("사제 회의에 맡긴다", "Leave it to the priests' council", "왕비는 아무 말 없이 물러났다. 그날부터 왕비의 처소에 남쪽 왕국의 사신들이 드나들었다.", "The queen withdrew without a word. From that day envoys of the southern kingdoms came and went at her quarters.", {})],
     dict(minDay=40, ai=1)),
    ("wr2_envoys", 3, "왕비의 사신들", "The queen's envoys",
     """왕비의 처소에 드나들던 남쪽 사신들이 동맹 문서를 가져왔다. 서명만 남았다. 왕비가 말한다. "바퀴를 맡기지 않으시겠다면, 바퀴가 멈추지 않게 할 다른 길을 내가 찾겠습니다.\"""",
     """The southern envoys who visited the queen's quarters have brought a treaty of alliance; only the signature remains. The queen says: "If you will not entrust me with the wheel, I will find another way to keep it from stopping.\"""",
     [("동맹에 서명한다", "Sign the alliance", "남쪽 왕국 셋이 {court}의 편이 되었다. 사제들은 왕비를 '바퀴 곁의 그림자'라 불렀다.", "Three southern kingdoms joined {court}. The priests called the queen 'the shadow beside the wheel'.", {}),
      ("사신들을 돌려보낸다", "Send the envoys home", "사신들은 돌아갔다. 왕비는 그해 우기 내내 처소 밖으로 나오지 않았다.", "The envoys went home. The queen did not leave her quarters for the whole rainy season.", {})],
     dict(after=["wr1_queen_mother"], chose=[("wr1_queen_mother", 1)], minDay=90)),
])

# ================================================================ the peoples' tales, met in their lands


def folk_tale(chain, ko, en, sko, sen, regions, beats):
    C(chain, "tale", "hero", ko, en, sko, sen)
    for name, act, bko, ben, tko, ten, opts, extra in beats:
        kw = dict(chain=chain, reach=regions)
        kw.update(extra)
        B(name, "hero", act, bko, ben, tko, ten, options=opts, ai=kw.pop("ai", 0), wait=kw.pop("wait", 8), **kw)


folk_tale("dolme_oath_stone", "돌에 새긴 이름", "A name cut in stone", "돌메의 산 밑에서 약속을 돌에 새기는 일.",
          "Cutting a promise into stone beneath the Dolme mountains.",
          ["anvilpeak", "irondelve", "irongate", "dumhall", "deeppeak", "stonegate", "anvilmine"], [
    ("dm1_stone", 2, "약속의 돌", "The promise stone",
     """{region}의 갱도 입구에서 돌메 석수가 {hero}를 붙잡는다. 돌메와 거래하려면 이름을 돌에 새겨야 한다. 새긴 이름은 지울 수 없다. 약속을 어기면 돌메의 모든 문이 닫힌다.""",
     """At a shaft mouth in {region}, a Dolme stonecutter stops {hero}. To trade with the Dolme, your name must be cut in stone, and a name cut cannot be erased; break a promise and every Dolme door closes.""",
     [("이름을 새긴다", "Have the name cut", "망치 소리가 일곱 번 울렸다. 석수가 처음으로 웃었다. \"이제 당신은 산 밑에서도 이름이 있소.\"", "The hammer rang seven times. The stonecutter smiled for the first time: \"Now you have a name under the mountain too.\"", {"fame": 4, "lore": ["people_dolme"]}),
      ("나무패에 적어 달라 한다", "Ask for a wooden tag instead", "석수는 혀를 찼다. \"나무는 썩소.\" 그래도 장사는 했다. 값은 두 배였다.", "The stonecutter clucked: \"Wood rots.\" They traded anyway, at twice the price.", {"silver": -10})],
     dict(minDay=10)),
    ("dm2_tenth_hammer", 3, "사라진 열 번째 망치", "The lost tenth hammer",
     """이름을 새긴 {hero}에게 돌메 장로가 비밀을 털어놓는다. 아홉 망치 가운데 하나가 사라졌고, 그 망치가 없으면 산 밑의 큰 문이 열리지 않는다. 장로는 망치가 마지막으로 보인 곳이 지상의 어느 장터라고 한다.""",
     """To {hero}, whose name is cut in stone, a Dolme elder confides: one of the nine hammers is lost, and without it the great door under the mountain will not open. It was last seen, the elder says, in some market on the surface.""",
     [("찾아 주겠다고 약속한다", "Promise to find it", "장로는 {hero}의 이름 옆에 한 줄을 더 새겼다. 약속이 하나 더 돌에 남았다.", "The elder cut another line beside {hero}'s name. One more promise stayed in the stone.", {"fame": 6, "stress": 4, "lore": ["dolme_deephalls"]}),
      ("돌에 새기지 않을 약속은 하지 않는다", "Make no promise you won't have cut", "장로는 고개를 끄덕였다. \"그것도 돌메다운 대답이오.\"", "The elder nodded: \"That too is a Dolme answer.\"", {"stress": -3})],
     dict(after=["dm1_stone"], chose=[("dm1_stone", 0)], minDay=40)),
])

folk_tale("solbaram_song", "나무에게 부르는 노래", "A song for the trees", "솔바람의 숲에서 나무에게 노래를 청하는 일.",
          "Asking the trees for a song in the Solbaram woods.",
          ["birchglade", "birchwood", "dawnglade", "dawnspring", "dawntower", "mosstower", "pineglade", "deeprootglade"], [
    ("sb1_felled", 2, "베어진 고목", "The felled elder tree",
     """{region}의 숲 가장자리에서 솔바람 노래지기가 베어진 고목 앞에 앉아 있다. 사람의 벌목꾼이 밤사이 베어 갔다. 노래지기는 {hero}에게 묻는다. "이 나무의 마지막 노래를 같이 불러 주겠소? 혼자 부르면 반밖에 안 들리오.\"""",
     """At the edge of the wood in {region}, a Solbaram singer sits before a felled elder tree; human loggers cut it in the night. The singer asks {hero}: "Will you sing this tree's last song with me? Sung alone, only half is heard.\"""",
     [("함께 노래한다", "Sing with them", "{hero}는 가사를 몰랐지만 음을 따라 흥얼거렸다. 노래가 끝나자 그루터기에서 새싹 하나가 올라왔다.", "{hero} did not know the words but hummed along. When the song ended, a shoot rose from the stump.", {"stress": -8, "lore": ["people_solbaram"]}),
      ("벌목꾼을 찾아 나선다", "Go after the loggers", "{hero}는 벌목꾼들의 수레를 따라잡았다. 그들은 고목이 노래한다는 것을 몰랐다고 했다. 알았어도 베었을 것이다.", "{hero} caught up with the loggers' carts. They said they hadn't known the tree could sing. They would have cut it anyway.", {"fame": 4})],
     dict(minDay=10)),
])

folk_tale("dueok_wager", "두억의 내기", "A Dueok wager", "불섬의 두억과 씨름 내기를 하는 일.",
          "Wrestling a Dueok for a wager in the fire isles.",
          ["moltenbay", "moltencave", "moltenisle", "ashpeak", "firecave", "hornbay", "redisle", "volcanopeak"], [
    ("du1_wager", 2, "화산 아래 씨름판", "The ring below the volcano",
     """{region}의 씨름판에서 두억 장사가 술독을 걸고 {hero}에게 내기를 청한다. 두억은 진 내기를 반드시 갚고, 이긴 내기는 반드시 받는다. 판 주위의 두억들이 벌써 발을 구른다.""",
     """In the ring at {region}, a Dueok strongman stakes a jar of liquor and challenges {hero}. A Dueok always pays a lost wager and always collects a won one. The Dueok around the ring are already stamping.""",
     [("판에 들어간다", "Step into the ring", "{hero}는 세 판 가운데 한 판을 이겼다. 두억들은 그 한 판을 위해 밤새 술을 마셨다.", "{hero} won one bout of three. The Dueok drank all night in honour of that one.", {"fame": 6, "stress": -4, "lore": ["people_dueok"]}),
      ("술 내기로 바꾸자 한다", "Propose a drinking match instead", "두억 장사가 껄껄 웃었다. 그날 밤 누가 이겼는지는 둘 다 기억하지 못한다.", "The strongman roared with laughter. Neither remembers who won that night.", {"stress": -10, "silver": -5})],
     dict(minDay=10)),
])

folk_tale("haein_song_keeper", "끊긴 노래", "The broken song", "해인의 노래지기가 끊긴 노래를 찾는 일.",
          "A Haein song keeper searching for a broken song.",
          ["bluepoint", "conchisle", "corallagoon", "coralpoint", "deepisle", "namapalace", "deeppalace", "namapoint"], [
    ("hi1_missing_verse", 2, "빠진 한 소절", "The missing verse",
     """{region}의 갯바위에서 해인 노래지기가 파도에 대고 노래를 부르다 멈춘다. 백 년 된 노래의 한 소절이 기억나지 않는다. 노래가 끊기면 바다가 거칠어진다. 노래지기는 뭍사람에게 그 소절을 들은 적 있냐고 묻는다.""",
     """On the rocks at {region}, a Haein song keeper singing to the waves breaks off: one verse of a hundred-year-old song is gone from memory, and when the song breaks, the sea turns rough. The keeper asks whether {hero}, a landsman, has ever heard it.""",
     [("뭍의 노래를 들려준다", "Sing a song of the land", "노래지기가 눈을 감고 들었다. \"이건 그 소절이 아니오. 하지만 그 자리에 들어갈 수는 있겠소.\" 그해 바다는 조용했다.", "The keeper listened with eyes closed. \"That is not the verse. But it could fit in its place.\" That year the sea was calm.", {"fame": 5, "lore": ["haein_tides"]}),
      ("항구의 늙은 뱃사람들에게 묻는다", "Ask the harbour's old sailors", "늙은 뱃사람 하나가 그물 깁는 노래에 그 가락이 남아 있다고 했다. 노래지기는 해 질 녘까지 그물 노래를 배웠다.", "An old sailor said the tune survived in a net-mending song. The keeper learned net songs until sundown.", {"stress": -6, "lore": ["people_haein"]})],
     dict(minDay=10)),
])

folk_tale("moraeiri_guide", "밤길의 길잡이", "The night-road guide", "모래이리 길잡이와 사막의 밤길을 건너는 일.",
          "Crossing the desert's night roads with a Moraeiri guide.",
          ["drywarren", "drywell", "jackalwarren", "ketwell", "redwell", "sandcairn", "ketwarren", "nightcairn", "redwarren", "saltwell"], [
    ("mi1_stars", 2, "별을 읽는 길잡이", "The star-reading guide",
     """{region}에서 모래이리 길잡이가 {hero}에게 밤길을 안내하겠다고 한다. 값은 은이 아니라 이야기 하나다. 모래이리는 길을 걸으며 들은 이야기로 다음 길잡이에게 길을 가르친다.""",
     """At {region}, a Moraeiri guide offers to lead {hero} by night. The price is not silver but a story: the Moraeiri teach the next guide the road with stories heard while walking it.""",
     [("살아온 이야기를 한다", "Tell your own story", "길잡이는 끝까지 듣고 말했다. \"이 길에 당신 이야기가 하나 남았소.\" 새벽에 오아시스가 보였다.", "The guide listened to the end: \"Your story now lies along this road.\" At dawn an oasis came in sight.", {"fame": 3, "stress": -6, "lore": ["people_moraeiri"]}),
      ("들은 설화를 들려준다", "Tell a folktale you heard", "길잡이가 웃었다. \"그 이야기는 이 길에 벌써 세 번 있소. 그래도 당신 목소리로는 처음이오.\"", "The guide laughed: \"That one is on this road three times already. But never in your voice.\"", {"stress": -4})],
     dict(minDay=10)),
])

folk_tale("yeoubi_illusion", "여우비 장터의 환술", "Illusions of the Yeoubi market", "여우비 장터에서 진짜와 환술을 가려내는 일.",
          "Telling the real from illusion in a Yeoubi market.",
          ["foxmarket", "foxquay", "silklane", "silkmarket", "moonlane", "canalmarket", "yukimarket", "yukiquay"], [
    ("yb1_two_lamps", 2, "등불 둘", "Two lamps",
     """{region}의 밤 장터에서 여우비 상인이 똑같은 등불 둘을 내민다. 하나는 진짜고 하나는 환술이다. 진짜를 고르면 공짜로 주고, 환술을 고르면 은 열 냥을 내야 한다. 상인의 꼬리가 즐겁게 흔들린다.""",
     """At the night market of {region}, a Yeoubi merchant holds out two identical lamps. One is real and one is illusion. Pick the real one and it's free; pick the illusion and you pay ten silver. The merchant's tail swishes happily.""",
     [("그림자가 있는 쪽을 고른다", "Pick the one that casts a shadow", "상인이 혀를 찼다. \"요즘 손님들은 너무 똑똑해.\" 등불은 {hero}의 것이 되었다.", "The merchant clucked: \"Customers are too clever these days.\" The lamp was {hero}'s.", {"fame": 2, "lore": ["people_yeoubi"]}),
      ("둘 다 산다", "Buy both", "상인이 깔깔 웃으며 둘 다 싸 주었다. 집에 와 보니 둘 다 진짜였다. 여우비 장사의 첫째 법은 손님을 다시 오게 하는 것이다.", "The merchant laughed and wrapped both. At home both turned out to be real. The first law of Yeoubi trade is making the customer come back.", {"silver": -10, "stress": -6})],
     dict(minDay=10)),
])

folk_tale("barga_debt", "바르가의 의리", "Barga loyalty", "눈 덮인 숲에서 바르가에게 빚을 지는 일.",
          "Owing a debt to a Barga in the snowbound woods.",
          ["longnightfield", "longnightknoll", "urfield", "rimeknoll", "snowknoll", "reindeerbarrow", "snowfireplace"], [
    ("bg1_snow", 2, "눈 속의 손", "A hand in the snow",
     """{region}의 눈보라 속에서 {hero}가 길을 잃었다. 눈을 떠 보니 바르가의 움막이었다. 키가 지붕에 닿는 털북숭이가 말없이 국을 내민다. 바르가는 구해 준 사람과 평생의 의리를 맺는다. 거절하면 크게 상처받는다.""",
     """Lost in a blizzard in {region}, {hero} wakes in a Barga hut. A shaggy giant whose head brushes the roof silently holds out a bowl of soup. A Barga swears lifelong loyalty to anyone they save, and is deeply hurt if refused.""",
     [("의리를 받는다", "Accept the bond", "바르가는 {hero}의 손을 잡고 오래 흔들었다. 그 손은 곰발바닥만 했다. 봄이 오자 그는 {hero}의 길을 열 고을이나 배웅했다.", "The Barga took {hero}'s hand and shook it a long time; the hand was the size of a bear's paw. In spring they saw {hero} off for ten counties.", {"fame": 4, "stress": -8, "lore": ["people_barga"]}),
      ("은으로 갚으려 한다", "Try to repay in silver", "바르가는 은을 받지 않고 고개를 돌렸다. 움막을 나설 때 등 뒤에서 낮은 울음소리가 들렸다.", "The Barga would not take the silver and turned away. Leaving the hut, {hero} heard a low sob behind.", {"stress": 8})],
     dict(minDay=10)),
])

folk_tale("garam_patience", "가람의 기다림", "Garam patience", "가람의 늪에서 강이 물러나기를 기다리는 일.",
          "Waiting with the Garam for the river to fall.",
          ["sarothrone", "bigwaterpool", "sarolevee", "bigwaterlevee", "garamlevee", "reedferry", "saroferry", "bluethrone", "bluepool", "marshpool"], [
    ("gr1_flood", 2, "물이 빠지기를", "Until the water falls",
     """{region}의 둑이 넘쳤다. 사람들은 모래주머니를 나르며 허둥대는데, 가람 노인은 둑 위에 앉아 꼬리를 물에 담그고 있다. "물은 사흘이면 빠지오. 그동안 할 일은 기다리는 것뿐이오." 노인은 {hero}에게 옆자리를 권한다.""",
     """The levee at {region} has overflowed. People rush about with sandbags, while an old Garam sits on the levee with tail trailing in the water: "The water falls in three days. All there is to do meanwhile is wait." The old one offers {hero} a seat.""",
     [("옆에 앉아 기다린다", "Sit and wait", "사흘 뒤 물이 빠졌다. 노인은 그동안 강의 백 년 이야기를 들려주었다. 둑에서 허둥대던 사람들보다 {hero}가 더 많은 것을 알게 되었다.", "In three days the water fell. Meanwhile the old one told a hundred years of the river. {hero} learned more than everyone rushing on the levee.", {"stress": -12, "lore": ["people_garam"]}),
      ("모래주머니를 나른다", "Carry sandbags", "{hero}는 사흘 내내 모래주머니를 날랐다. 물은 사흘 만에 빠졌다. 노인은 웃으며 {hero}에게 고맙다고 했다. 사람들에게는 그게 필요했다고.", "{hero} carried sandbags for three days. The water fell in three days. The old one smiled and thanked {hero}: the people needed that.", {"fame": 5, "stress": 4})],
     dict(minDay=10)),
])
