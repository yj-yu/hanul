# Generated story definitions: keep the data here, not in content/core.
import json
import common

DATA = json.loads(r'''[
  {
    "id": "core:chain/letter_without_a_flag",
    "names": {
      "ko": "깃발 없는 편지",
      "en": "A letter without a flag"
    },
    "summary": {
      "ko": "적국으로 향하는 편지 한 통. 약속과 진실 사이에서 무엇을 지킬 것인가.",
      "en": "A letter bound for enemy country tests the difference between keeping a promise and telling the truth."
    },
    "kind": "tale",
    "scope": "hero",
    "scene": "inn_lamp"
  },
  {
    "id": "core:saga/letter_flag_01",
    "names": {
      "ko": "돌아오지 않는 주소",
      "en": "An address that no longer exists"
    },
    "text": {
      "ko": "{region}의 주막에서 한 여인이 봉인된 편지를 내민다. 수신인은 적국에 사는 동생이다. 여인은 자신이 죽었다는 소문만은 믿지 말라고 전해 달라 한다. 봉인에는 군용 인장이 찍혀 있다. 여인은 그 이유를 묻지 말아 달라고 부탁한다.",
      "en": "At an inn in {region}, a woman offers a sealed letter for her brother across the border. Tell him not to believe the rumours of her death, she says. A military seal closes the letter. She asks you not to question it."
    },
    "scope": "hero",
    "act": 1,
    "chain": "core:chain/letter_without_a_flag",
    "scene": "inn_lamp",
    "when": {
      "minDay": 35,
      "fame": 15
    },
    "options": [
      {
        "names": {
          "ko": "봉인을 지킨다",
          "en": "Honour the seal"
        },
        "text": {
          "ko": "편지를 품에 넣는다. 여인은 고맙다는 말 대신 자신의 이름을 적어 준다.",
          "en": "You tuck the letter away. Instead of thanking you, she writes down her name."
        }
      },
      {
        "names": {
          "ko": "봉인의 뜻을 확인한다",
          "en": "Examine the seal"
        },
        "text": {
          "ko": "여인은 잠시 망설이다 고개를 끄덕인다. 봉인 아래에는 군대가 징발한 곡식의 장부가 있다.",
          "en": "After a moment she nods. Beneath the seal lies a ledger of grain requisitioned by the army."
        },
        "stress": 2
      }
    ],
    "wait": 10
  },
  {
    "id": "core:saga/letter_flag_02_sealed",
    "names": {
      "ko": "약속의 무게",
      "en": "The weight of a promise"
    },
    "text": {
      "ko": "편지의 수신인이 머물던 집은 비어 있다. 이웃은 그가 포로 수용소에서 죽었다고 말하지만, 장례를 본 사람은 없다. 그의 어린 딸이 편지를 달라고 손을 내민다. 그녀에게 봉인을 열 권리가 있는가?",
      "en": "The recipient's house stands empty. A neighbour says he died in a prison camp, though nobody saw a burial. His young daughter holds out her hand for the letter. Is the seal hers to break?"
    },
    "scope": "hero",
    "act": 2,
    "chain": "core:chain/letter_without_a_flag",
    "scene": "inn_lamp",
    "when": {
      "minDay": 55,
      "after": [
        "core:saga/letter_flag_01"
      ],
      "chose": [
        {
          "beat": "core:saga/letter_flag_01",
          "option": 0
        }
      ]
    },
    "options": [
      {
        "names": {
          "ko": "딸에게 편지를 맡긴다",
          "en": "Entrust it to his daughter"
        },
        "text": {
          "ko": "딸은 편지를 열지 않고 천에 싸 둔다. 아버지가 돌아오면 함께 읽겠다고 한다.",
          "en": "She wraps the letter in cloth without opening it. She will read it with her father if he returns."
        },
        "stress": -2
      },
      {
        "names": {
          "ko": "수신인의 생사를 더 알아본다",
          "en": "Seek further word of him"
        },
        "text": {
          "ko": "편지를 돌려받는다. 딸은 문턱까지 따라와 자신의 이름도 기억해 달라고 한다.",
          "en": "You take the letter back. She follows you to the threshold and asks you to remember her name too."
        },
        "stress": 3
      }
    ],
    "wait": 10
  },
  {
    "id": "core:saga/letter_flag_02_open",
    "names": {
      "ko": "두 사람의 장부",
      "en": "A ledger for two"
    },
    "text": {
      "ko": "장부의 마지막 줄에는 여인의 동생 이름이 있다. 그는 징발 명령에 서명했지만 자기 몫의 식량은 굶주린 마을에 돌려주었다고 적혀 있다. 이 한 줄은 누군가에게는 면죄부, 다른 누군가에게는 반역의 증거가 된다.",
      "en": "The final line names the woman's brother. He signed the requisition order, but the ledger says he gave his own ration back to a starving village. That line could absolve him in one court and condemn him in another."
    },
    "scope": "hero",
    "act": 2,
    "chain": "core:chain/letter_without_a_flag",
    "scene": "inn_lamp",
    "when": {
      "minDay": 55,
      "after": [
        "core:saga/letter_flag_01"
      ],
      "chose": [
        {
          "beat": "core:saga/letter_flag_01",
          "option": 1
        }
      ]
    },
    "options": [
      {
        "names": {
          "ko": "기록을 보존한다",
          "en": "Preserve the record"
        },
        "text": {
          "ko": "장부를 옮겨 적는다. 누구도 이 사람을 한 가지 이름으로만 기억하지 않기를 바란다.",
          "en": "You copy the ledger, hoping no one will remember this man by a single label."
        },
        "silver": -8
      },
      {
        "names": {
          "ko": "이름을 가린 사본을 남긴다",
          "en": "Keep an anonymous copy"
        },
        "text": {
          "ko": "숫자는 남기고 이름은 가린다. 진실을 지키는 일과 사람을 지키는 일이 같지는 않다.",
          "en": "You keep the figures and conceal the names. Protecting the truth is not always the same as protecting a person."
        },
        "stress": -2
      }
    ],
    "wait": 10
  },
  {
    "id": "core:lore/letter_flag_custom",
    "names": {
      "ko": "빈 봉투의 관습",
      "en": "The custom of the empty envelope"
    },
    "category": "legend",
    "summary": {
      "ko": "돌아오지 못한 사람에게 보내는 편지.",
      "en": "Letters addressed to those who never came home."
    },
    "text": {
      "ko": "긴 길의 몇몇 주막에서는 돌아오지 못한 사람의 이름을 빈 봉투에 적어 둔다. 죽음을 선언하는 대신 아직 말을 건넬 자리가 있다는 뜻이다.\n\n어떤 집에서는 봉투를 해마다 바꾸고, 어떤 집에서는 마지막 편지를 그대로 둔다. 어느 쪽도 다른 쪽에게 슬퍼하는 법을 가르치지 않는다.",
      "en": "At some inns along the Long Road, the names of those who never came home are written on empty envelopes. Rather than declare the absent dead, the custom leaves a place for one more word.\n\nSome households replace the envelope each year. Others keep the last letter untouched. Neither tells the other how to grieve."
    },
    "order": 190,
    "known": true
  }
]''')
for entry in DATA:
    kind = entry['id'].split(':')[1].split('/')[0]
    {'chain': common.CHAINS, 'saga': common.SAGA, 'lore': common.LORE}[kind].append(entry)
