# The painted scene (tools/storypaint) each story chain's cards show, and the beats that want a picture of their own.
# Imported last by gen.py: it sets "scene" on the chains and beats the other modules wrote.
import common

CHAIN_SCENES = {
    "oath_brothers": "inn_lamp", "lost_heir": "snow_hut", "rival": "duel_dusk", "loyal_minister": "throne_hall",
    "one_bowl": "road_inn", "prophecy": "moon_pass", "across_banners": "lantern_market", "betrayal": "moon_pass",
    "regency": "throne_hall", "castellan": "hanmoe_peaks", "isle_sword": "sea_shrine", "holy_flame": "eldmark_rainwood",
    "shard_crown": "throne_hall", "black_horse": "gathering_fire", "wheel_claim": "mahadipa_temple",
    "rise": "road", "nemesis": "duel_dusk",
    "gi_mourning": "gate_rain", "hanmoe_election": "hanmoe_peaks", "kurokawa_heir": "sea_shrine",
    "shah_debts": "karamsar_domes", "loengard_dukes": "throne_hall", "khan_gathering": "gathering_fire",
    "wheel_regent": "mahadipa_temple",
    "dolme_oath_stone": "dolme_hall", "solbaram_song": "solbaram_wood", "dueok_wager": "dueok_isle",
    "haein_song_keeper": "haein_reef", "moraeiri_guide": "moraeiri_dunes", "yeoubi_illusion": "yeoubi_market",
    "barga_debt": "snow_hut", "garam_patience": "garam_river",
}

BEAT_SCENES = {
    "rs1_road_name": "lantern_market", "rs2_first_banner": "road", "rs3_kneel": "throne_hall",
    "rs4_people_cabal": "inn_lamp", "rs4_ambition_offer": "inn_lamp", "rs5_first_county": "cheonwon_city",
    "rs6_crown_loyal": "throne_hall", "rs6_crown_people": "throne_hall", "rs6_crown_name": "throne_hall",
    "rs7_old_inn": "road_inn", "nm1_name": "moon_pass", "nm2_shadow": "inn_lamp",
    "ob1_meeting": "inn_lamp", "ku2_elder_blade": "sea_shrine", "ku2_exile_returns": "amanagi_isles",
    "ld2_north_winter": "snow_hut", "gm2_border_falls": "strife",
}

for d in common.CHAINS:
    name = d["id"].split("/")[1]
    if name in CHAIN_SCENES:
        d["scene"] = CHAIN_SCENES[name]
for d in common.SAGA:
    name = d["id"].split("/")[1]
    if name in BEAT_SCENES:
        d["scene"] = BEAT_SCENES[name]
