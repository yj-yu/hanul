#!/usr/bin/env node
// Validates every content pack under a content root against content/schema and checks cross-references.
// Dependency-free on purpose: it runs in CI, in the Godot editor tooling and in mod authors' terminals.
// Supported JSON Schema subset: type, required, properties, additionalProperties, enum, pattern,
// minimum, maximum, minLength, minItems, maxItems, items, $ref (same-document pointers).
//
//   node tools/content-check/check.mjs content

import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { sagaPrerequisiteErrors, isInheritedChildhoodExample, promisedStoryActivityKeys, hasElapsedSagaChoiceRequirement, promisedInvitationVisitKeys } from "./saga-prerequisites.mjs";

const toolDir = path.dirname(fileURLToPath(import.meta.url));

const root = process.argv[2] ?? "content";
const schemaDir = path.join(root, "schema");
const schemas = {
  pack: readJson(path.join(schemaDir, "pack.schema.json")),
  culture: readJson(path.join(schemaDir, "culture.schema.json")),
  unit: readJson(path.join(schemaDir, "unit.schema.json")),
  region: readJson(path.join(schemaDir, "region.schema.json")),
  scenario: readJson(path.join(schemaDir, "scenario.schema.json")),
  calendar: readJson(path.join(schemaDir, "calendar.schema.json")),
  people: readJson(path.join(schemaDir, "people.schema.json")),
  item: readJson(path.join(schemaDir, "item.schema.json")),
  itemset: readJson(path.join(schemaDir, "item_set.schema.json")),
  background: readJson(path.join(schemaDir, "background.schema.json")),
  oath: readJson(path.join(schemaDir, "oath.schema.json")),
  skillpath: readJson(path.join(schemaDir, "skillpath.schema.json")),
  achievement: readJson(path.join(schemaDir, "achievement.schema.json")),
  festival: readJson(path.join(schemaDir, "festival.schema.json")),
  monster: readJson(path.join(schemaDir, "monster.schema.json")),
  feast: readJson(path.join(schemaDir, "feast.schema.json")),
  story: readJson(path.join(schemaDir, "story.schema.json")),
  legend: readJson(path.join(schemaDir, "legend.schema.json")),
  rival: readJson(path.join(schemaDir, "card_rival.schema.json")),
  wanted: readJson(path.join(schemaDir, "wanted.schema.json")),
  breed: readJson(path.join(schemaDir, "breed.schema.json")),
  omen: readJson(path.join(schemaDir, "omen.schema.json")),
  quarry: readJson(path.join(schemaDir, "quarry.schema.json")),
  dojo: readJson(path.join(schemaDir, "dojo.schema.json")),
  fowl: readJson(path.join(schemaDir, "fowl.schema.json")),
  wrestler: readJson(path.join(schemaDir, "wrestler.schema.json")),
  proclamation: readJson(path.join(schemaDir, "proclamation.schema.json")),
  revel: readJson(path.join(schemaDir, "revel.schema.json")),
  kindness: readJson(path.join(schemaDir, "kindness.schema.json")),
  rite: readJson(path.join(schemaDir, "rite.schema.json")),
  poem: readJson(path.join(schemaDir, "poem.schema.json")),
  campgame: readJson(path.join(schemaDir, "campgame.schema.json")),
  treasure: readJson(path.join(schemaDir, "treasure.schema.json")),
  incident: readJson(path.join(schemaDir, "feast_incident.schema.json")),
  continent: readJson(path.join(schemaDir, "continent.schema.json")),
  good: readJson(path.join(schemaDir, "good.schema.json")),
  event: readJson(path.join(schemaDir, "court_event.schema.json")),
  craft: readJson(path.join(schemaDir, "craft.schema.json")),
  relictitle: readJson(path.join(schemaDir, "relic_title.schema.json")),
  blood: readJson(path.join(schemaDir, "blood_trait.schema.json")),
  building: readJson(path.join(schemaDir, "building.schema.json")),
  doctrine: readJson(path.join(schemaDir, "doctrine.schema.json")),
  edict: readJson(path.join(schemaDir, "edict.schema.json")),
  affair: readJson(path.join(schemaDir, "affair.schema.json")),
  focus: readJson(path.join(schemaDir, "focus.schema.json")),
  quest: readJson(path.join(schemaDir, "quest.schema.json")),
  skill: readJson(path.join(schemaDir, "skill.schema.json")),
  activity: readJson(path.join(schemaDir, "activity.schema.json")),
  encounter: readJson(path.join(schemaDir, "encounter.schema.json")),
  interaction: readJson(path.join(schemaDir, "interaction.schema.json")),
  venture: readJson(path.join(schemaDir, "venture.schema.json")),
  ware: readJson(path.join(schemaDir, "ware.schema.json")),
  estate: readJson(path.join(schemaDir, "estate.schema.json")),
  commodity: readJson(path.join(schemaDir, "commodity.schema.json")),
  class: readJson(path.join(schemaDir, "class.schema.json")),
  district: readJson(path.join(schemaDir, "district.schema.json")),
  workshop: readJson(path.join(schemaDir, "workshop.schema.json")),
  office: readJson(path.join(schemaDir, "office.schema.json")),
  policy: readJson(path.join(schemaDir, "policy.schema.json")),
  guild: readJson(path.join(schemaDir, "guild.schema.json")),
  tax: readJson(path.join(schemaDir, "tax.schema.json")),
  tier: readJson(path.join(schemaDir, "tier.schema.json")),
  specialty: readJson(path.join(schemaDir, "specialty.schema.json")),
  shock: readJson(path.join(schemaDir, "shock.schema.json")),
  structure: readJson(path.join(schemaDir, "structure.schema.json")),
  townstyle: readJson(path.join(schemaDir, "townstyle.schema.json")),
  chatter: readJson(path.join(schemaDir, "chatter.schema.json")),
  sitekind: readJson(path.join(schemaDir, "sitekind.schema.json")),
  landmark: readJson(path.join(schemaDir, "landmark.schema.json")),
  feat: readJson(path.join(schemaDir, "feat.schema.json")),
  customs: readJson(path.join(schemaDir, "customs.schema.json")),
  landscape: readJson(path.join(schemaDir, "landscape.schema.json")),
  wild: readJson(path.join(schemaDir, "wild.schema.json")),
  passer: readJson(path.join(schemaDir, "passer.schema.json")),
  aim: readJson(path.join(schemaDir, "aim.schema.json")),
  rumour: readJson(path.join(schemaDir, "rumour.schema.json")),
  stratagem: readJson(path.join(schemaDir, "stratagem.schema.json")),
  rumourtwist: readJson(path.join(schemaDir, "rumourtwist.schema.json")),
  talk: readJson(path.join(schemaDir, "talk.schema.json")),
  reply: readJson(path.join(schemaDir, "reply.schema.json")),
  topic: readJson(path.join(schemaDir, "topic.schema.json")),
  facet: readJson(path.join(schemaDir, "facet.schema.json")),
  reaction: readJson(path.join(schemaDir, "reaction.schema.json")),
  habit: readJson(path.join(schemaDir, "habit.schema.json")),
  ambition: readJson(path.join(schemaDir, "ambition.schema.json")),
  aspiration: readJson(path.join(schemaDir, "aspiration.schema.json")),
  lifestyle: readJson(path.join(schemaDir, "lifestyle.schema.json")),
  quirk: readJson(path.join(schemaDir, "quirk.schema.json")),
  voice: readJson(path.join(schemaDir, "voice.schema.json")),
  intent: readJson(path.join(schemaDir, "intent.schema.json")),
  action: readJson(path.join(schemaDir, "action.schema.json")),
  lore: readJson(path.join(schemaDir, "lore.schema.json")),
  book: readJson(path.join(schemaDir, "book.schema.json")),
  bookset: readJson(path.join(schemaDir, "bookset.schema.json")),
  saga: readJson(path.join(schemaDir, "saga.schema.json")),
  prologue: readJson(path.join(schemaDir, "prologue.schema.json")),
  chain: readJson(path.join(schemaDir, "chain.schema.json")),
  era: readJson(path.join(schemaDir, "era.schema.json")),
  seat: readJson(path.join(schemaDir, "seat.schema.json")),
  lawgroup: readJson(path.join(schemaDir, "lawgroup.schema.json")),
  law: readJson(path.join(schemaDir, "law.schema.json")),
  bloc: readJson(path.join(schemaDir, "bloc.schema.json")),
  calling: readJson(path.join(schemaDir, "calling.schema.json")),
  hardship: readJson(path.join(schemaDir, "hardship.schema.json")),
  faithfamily: readJson(path.join(schemaDir, "faithfamily.schema.json")),
  faith: readJson(path.join(schemaDir, "faith.schema.json")),
  tenet: readJson(path.join(schemaDir, "tenet.schema.json")),
  age: readJson(path.join(schemaDir, "age.schema.json")),
  tradition: readJson(path.join(schemaDir, "tradition.schema.json")),
};

const errors = [];
const cultures = new Map();
const units = new Map();
const regions = new Map();
const scenarios = new Map();
const calendars = new Map();
const peoples = new Map();
const items = new Map();
const itemSets = new Map();
const backgrounds = new Map();
const aims = new Map();
const rumours = new Map();
const stratagems = new Map();
const rumourTwists = new Map();
const talks = new Map();
const replies = new Map();
const replyMemoryTokens = new Map([
  ["home_refuge", ["shown_market_home_road"]],
  ["shift_pay", ["shared_market_shift"]],
  ["lesson", ["independent_lesson_given", "learned_at_independent_school"]],
]);
const topics = new Map();
const temper = { facet: new Map(), quirk: new Map(), voice: new Map(), reaction: new Map(), habit: new Map(), ambition: new Map(), lifestyle: new Map(), aspiration: new Map() };
const oaths = new Map();
const skillPaths = new Map();
const achievements = new Map();
const festivals = new Map();
const monsters = new Map();
const feasts = new Map();
const stories = new Map();
const legendKinds = new Map();
const rivals = new Map();
const wanted = new Map();
const breeds = new Map();
const omens = new Map();
const quarries = new Map();
const dojos = new Map();
const fowls = new Map();
const wrestlers = new Map();
const proclamations = new Map();
const revels = new Map();
const kindnesses = new Map();
const rites = new Map();
const poems = new Map();
const campGames = new Map();
const treasures = new Map();
const crafts = new Map();
const relicTitles = new Map();
const incidents = new Map();
// Achievements name CampaignEventKind members; read them from the sim so the two cannot drift.
const eventKinds = (() => {
  const army = fs.readFileSync(path.join(toolDir, "../../sim/Hanul.Sim/Campaign/Army.cs"), "utf8");
  const body = army.slice(army.indexOf("public enum CampaignEventKind"));
  const block = body.slice(body.indexOf("{") + 1, body.indexOf("}"));
  return new Set(block.replace(/\/\/\/.*$/gm, "").split(",").map((x) => x.trim()).filter((x) => /^[A-Z][A-Za-z]+$/.test(x)));
})();
const continents = new Map();
const goods = new Map();
const events = new Map();
const bloods = new Map();
const realm = { building: new Map(), doctrine: new Map(), edict: new Map(), affair: new Map(), focus: new Map(), seat: new Map(), lawgroup: new Map(), law: new Map(), bloc: new Map(), faithfamily: new Map(), faith: new Map(), tenet: new Map(), age: new Map(), tradition: new Map() };
const quests = new Map();
const manor = { ware: new Map(), estate: new Map() };
const city = { commodity: new Map(), class: new Map(), district: new Map(), workshop: new Map(), office: new Map(), policy: new Map(), guild: new Map(), tax: new Map(), tier: new Map(), specialty: new Map(), shock: new Map() };
const cityFolders = [["commodity", "commodities"], ["class", "classes"], ["district", "districts"], ["workshop", "workshops"], ["office", "offices"], ["policy", "policies"], ["guild", "guilds"], ["tax", "taxes"], ["tier", "tiers"], ["specialty", "specialties"], ["shock", "shocks"]];
const town = { structure: new Map(), townstyle: new Map(), chatter: new Map() };
const life = { skill: new Map(), activity: new Map(), encounter: new Map(), interaction: new Map(), venture: new Map(), calling: new Map(), hardship: new Map() };
const explore = { sitekind: new Map(), landmark: new Map(), feat: new Map(), customs: new Map(), landscape: new Map(), wild: new Map(), passer: new Map() };
const menu = { intent: new Map(), action: new Map() };
const story = { lore: new Map(), saga: new Map(), prologue: new Map(), chain: new Map(), era: new Map(), book: new Map(), bookset: new Map() };
let fileCount = 0;

for (const packDir of fs.readdirSync(root, { withFileTypes: true })) {
  if (!packDir.isDirectory() || packDir.name === "schema") continue;
  const dir = path.join(root, packDir.name);
  const manifestPath = path.join(dir, "pack.json");
  if (!fs.existsSync(manifestPath)) {
    errors.push(`${dir}: missing pack.json`);
    continue;
  }
  const manifest = validateFile(manifestPath, schemas.pack);
  if (!manifest) continue;
  if (manifest.id !== packDir.name) {
    errors.push(`${manifestPath}: pack id '${manifest.id}' must match its folder name '${packDir.name}'`);
  }
  const ns = manifest.namespace;

  for (const file of listJson(path.join(dir, "cultures"))) {
    const culture = validateFile(file, schemas.culture);
    if (!culture) continue;
    checkId(file, culture.id, ns, "culture");
    if (cultures.has(culture.id)) errors.push(`${file}: duplicate culture id ${culture.id}`);
    cultures.set(culture.id, { file, culture });
  }
  for (const file of listJson(path.join(dir, "units"))) {
    const unit = validateFile(file, schemas.unit);
    if (!unit) continue;
    checkId(file, unit.id, ns, "unit");
    if (units.has(unit.id)) errors.push(`${file}: duplicate unit id ${unit.id}`);
    units.set(unit.id, { file, unit });
  }
  for (const file of listJson(path.join(dir, "continents"))) {
    const continent = validateFile(file, schemas.continent);
    if (!continent) continue;
    checkId(file, continent.id, ns, "continent");
    if (continents.has(continent.id)) errors.push(`${file}: duplicate continent id ${continent.id}`);
    continents.set(continent.id, { file, continent });
  }
  for (const file of listJson(path.join(dir, "goods"))) {
    const good = validateFile(file, schemas.good);
    if (!good) continue;
    checkId(file, good.id, ns, "good");
    if (goods.has(good.id)) errors.push(`${file}: duplicate good id ${good.id}`);
    goods.set(good.id, { file, good });
  }
  for (const file of listJson(path.join(dir, "regions"))) {
    const region = validateFile(file, schemas.region);
    if (!region) continue;
    checkId(file, region.id, ns, "region");
    if (regions.has(region.id)) errors.push(`${file}: duplicate region id ${region.id}`);
    regions.set(region.id, { file, region });
  }
  for (const file of listJson(path.join(dir, "scenarios"))) {
    const scenario = validateFile(file, schemas.scenario);
    if (!scenario) continue;
    checkId(file, scenario.id, ns, "scenario");
    if (scenarios.has(scenario.id)) errors.push(`${file}: duplicate scenario id ${scenario.id}`);
    scenarios.set(scenario.id, { file, scenario });
  }
  for (const file of listJson(path.join(dir, "calendars"))) {
    const calendar = validateFile(file, schemas.calendar);
    if (!calendar) continue;
    checkId(file, calendar.id, ns, "calendar");
    if (calendars.has(calendar.id)) errors.push(`${file}: duplicate calendar id ${calendar.id}`);
    calendars.set(calendar.id, { file, calendar });
  }
  for (const file of listJson(path.join(dir, "peoples"))) {
    const people = validateFile(file, schemas.people);
    if (!people) continue;
    checkId(file, people.id, ns, "people");
    if (peoples.has(people.id)) errors.push(`${file}: duplicate people id ${people.id}`);
    peoples.set(people.id, { file, people });
  }
  for (const [category, folder] of [["building", "buildings"], ["doctrine", "doctrines"], ["edict", "edicts"], ["affair", "affairs"], ["focus", "focuses"], ["seat", "seats"], ["lawgroup", "lawgroups"], ["law", "laws"], ["bloc", "blocs"], ["faithfamily", "faithfamilies"], ["faith", "faiths"], ["tenet", "tenets"], ["age", "ages"], ["tradition", "traditions"]]) {
    for (const file of listJson(path.join(dir, folder))) {
      const entry = validateFile(file, schemas[category]);
      if (!entry) continue;
      checkId(file, entry.id, ns, category);
      if (realm[category].has(entry.id)) errors.push(`${file}: duplicate ${category} id ${entry.id}`);
      realm[category].set(entry.id, { file, entry });
    }
  }
  for (const file of listJson(path.join(dir, "items"))) {
    const item = validateFile(file, schemas.item);
    if (!item) continue;
    checkId(file, item.id, ns, "item");
    if (items.has(item.id)) errors.push(`${file}: duplicate item id ${item.id}`);
    items.set(item.id, { file, item });
  }
  for (const file of listJson(path.join(dir, "monsters"))) {
    const monster = validateFile(file, schemas.monster);
    if (!monster) continue;
    checkId(file, monster.id, ns, "monster");
    if (monsters.has(monster.id)) errors.push(`${file}: duplicate monster id ${monster.id}`);
    monsters.set(monster.id, { file, monster });
  }

  for (const file of listJson(path.join(dir, "wanted"))) {
    const notice = validateFile(file, schemas.wanted);
    if (!notice) continue;
    checkId(file, notice.id, ns, "wanted");
    if (wanted.has(notice.id)) errors.push(`${file}: duplicate wanted notice id ${notice.id}`);
    if (!notice.text.ko.includes("{name}") || !notice.text.en.includes("{name}")) errors.push(`${file}: wanted notice ${notice.id} must name the chief with {name} in both languages`);
    wanted.set(notice.id, { file, notice });
  }
  for (const file of listJson(path.join(dir, "crafts"))) {
    const craft = validateFile(file, schemas.craft);
    if (!craft) continue;
    checkId(file, craft.id, ns, "craft");
    if (crafts.has(craft.id)) errors.push(`${file}: duplicate craft id ${craft.id}`);
    crafts.set(craft.id, { file, craft });
  }
  for (const file of listJson(path.join(dir, "relictitles"))) {
    const title = validateFile(file, schemas.relictitle);
    if (!title) continue;
    checkId(file, title.id, ns, "relictitle");
    if (relicTitles.has(title.id)) errors.push(`${file}: duplicate relic title id ${title.id}`);
    const token = { victory: "{region}", crafted: "{maker}", heirloom: "{house}", renown: "{holder}" }[title.when];
    if (!title.names.ko.includes(token) || !title.names.en.includes(token)) errors.push(`${file}: a ${title.when} title names its subject with ${token} in both languages`);
    relicTitles.set(title.id, { file, title });
  }
  for (const file of listJson(path.join(dir, "treasures"))) {
    const treasure = validateFile(file, schemas.treasure);
    if (!treasure) continue;
    checkId(file, treasure.id, ns, "treasure");
    if (treasures.has(treasure.id)) errors.push(`${file}: duplicate treasure id ${treasure.id}`);
    treasures.set(treasure.id, { file, treasure });
  }
  for (const file of listJson(path.join(dir, "campgames"))) {
    const game = validateFile(file, schemas.campgame);
    if (!game) continue;
    checkId(file, game.id, ns, "campgame");
    if (campGames.has(game.id)) errors.push(`${file}: duplicate camp game id ${game.id}`);
    campGames.set(game.id, { file, game });
  }

  for (const file of listJson(path.join(dir, "poems"))) {
    const poem = validateFile(file, schemas.poem);
    if (!poem) continue;
    checkId(file, poem.id, ns, "poem");
    if (poems.has(poem.id)) errors.push(`${file}: duplicate poetry theme id ${poem.id}`);
    poems.set(poem.id, { file, poem });
  }

  for (const file of listJson(path.join(dir, "rites"))) {
    const rite = validateFile(file, schemas.rite);
    if (!rite) continue;
    checkId(file, rite.id, ns, "rite");
    if (rites.has(rite.id)) errors.push(`${file}: duplicate memorial rite id ${rite.id}`);
    rites.set(rite.id, { file, rite });
  }

  for (const file of listJson(path.join(dir, "kindnesses"))) {
    const kindness = validateFile(file, schemas.kindness);
    if (!kindness) continue;
    checkId(file, kindness.id, ns, "kindness");
    if (kindnesses.has(kindness.id)) errors.push(`${file}: duplicate good turn id ${kindness.id}`);
    kindnesses.set(kindness.id, { file, kindness });
  }

  for (const file of listJson(path.join(dir, "revels"))) {
    const revel = validateFile(file, schemas.revel);
    if (!revel) continue;
    checkId(file, revel.id, ns, "revel");
    if (revels.has(revel.id)) errors.push(`${file}: duplicate spoils custom id ${revel.id}`);
    revels.set(revel.id, { file, revel });
  }

  for (const file of listJson(path.join(dir, "proclamations"))) {
    const proclamation = validateFile(file, schemas.proclamation);
    if (!proclamation) continue;
    checkId(file, proclamation.id, ns, "proclamation");
    if (proclamations.has(proclamation.id)) errors.push(`${file}: duplicate war proclamation id ${proclamation.id}`);
    proclamations.set(proclamation.id, { file, proclamation });
  }

  for (const file of listJson(path.join(dir, "wrestlers"))) {
    const wrestler = validateFile(file, schemas.wrestler);
    if (!wrestler) continue;
    checkId(file, wrestler.id, ns, "wrestler");
    if (wrestlers.has(wrestler.id)) errors.push(`${file}: duplicate wrestling champion id ${wrestler.id}`);
    wrestlers.set(wrestler.id, { file, wrestler });
  }

  for (const file of listJson(path.join(dir, "fowls"))) {
    const fowl = validateFile(file, schemas.fowl);
    if (!fowl) continue;
    checkId(file, fowl.id, ns, "fowl");
    if (fowls.has(fowl.id)) errors.push(`${file}: duplicate fighting-cock line id ${fowl.id}`);
    fowls.set(fowl.id, { file, fowl });
  }

  for (const file of listJson(path.join(dir, "dojos"))) {
    const dojo = validateFile(file, schemas.dojo);
    if (!dojo) continue;
    checkId(file, dojo.id, ns, "dojo");
    if (dojos.has(dojo.id)) errors.push(`${file}: duplicate training hall id ${dojo.id}`);
    dojos.set(dojo.id, { file, dojo });
  }
  for (const file of listJson(path.join(dir, "quarries"))) {
    const quarry = validateFile(file, schemas.quarry);
    if (!quarry) continue;
    checkId(file, quarry.id, ns, "quarry");
    if (quarries.has(quarry.id)) errors.push(`${file}: duplicate quarry id ${quarry.id}`);
    quarries.set(quarry.id, { file, quarry });
  }
  for (const file of listJson(path.join(dir, "omens"))) {
    const omen = validateFile(file, schemas.omen);
    if (!omen) continue;
    checkId(file, omen.id, ns, "omen");
    if (omens.has(omen.id)) errors.push(`${file}: duplicate fortune id ${omen.id}`);
    omens.set(omen.id, { file, omen });
  }
  for (const file of listJson(path.join(dir, "breeds"))) {
    const breed = validateFile(file, schemas.breed);
    if (!breed) continue;
    checkId(file, breed.id, ns, "breed");
    if (breeds.has(breed.id)) errors.push(`${file}: duplicate horse line id ${breed.id}`);
    breeds.set(breed.id, { file, breed });
  }
  for (const file of listJson(path.join(dir, "card_rivals"))) {
    const rival = validateFile(file, schemas.rival);
    if (!rival) continue;
    checkId(file, rival.id, ns, "rival");
    if (rivals.has(rival.id)) errors.push(`${file}: duplicate card player id ${rival.id}`);
    rivals.set(rival.id, { file, rival });
  }

  for (const file of listJson(path.join(dir, "stories"))) {
    const story = validateFile(file, schemas.story);
    if (!story) continue;
    checkId(file, story.id, ns, "story");
    if (stories.has(story.id)) errors.push(`${file}: duplicate story id ${story.id}`);
    stories.set(story.id, { file, story });
  }


  for (const file of listJson(path.join(dir, "legends"))) {
    const legend = validateFile(file, schemas.legend);
    if (!legend) continue;
    checkId(file, legend.id, ns, "legend");
    if (legendKinds.has(legend.id)) errors.push(`${file}: duplicate legend id ${legend.id}`);
    legendKinds.set(legend.id, { file, legend });
    for (const lang of ["ko", "en"]) {
      const bad = (legend.text[lang].match(/\{[a-z]+\}/g) ?? []).filter((t) => !["{subject}", "{house}", "{place}"].includes(t));
      if (bad.length) errors.push(`${file}: legend ${legend.id} names unknown tokens ${bad.join(", ")}`);
    }
    if ((legend.text.ko + legend.text.en).includes("{house}") && legend.theme !== "lineage") errors.push(`${file}: only a lineage legend may name {house}`);
  }

  for (const file of listJson(path.join(dir, "feasts"))) {
    const feast = validateFile(file, schemas.feast);
    if (!feast) continue;
    checkId(file, feast.id, ns, "feast");
    if (feasts.has(feast.id)) errors.push(`${file}: duplicate feast id ${feast.id}`);
    feasts.set(feast.id, { file, feast });
  }

  for (const file of listJson(path.join(dir, "incidents"))) {
    const incident = validateFile(file, schemas.incident);
    if (!incident) continue;
    checkId(file, incident.id, ns, "incident");
    if (incidents.has(incident.id)) errors.push(`${file}: duplicate feast incident id ${incident.id}`);
    incidents.set(incident.id, { file, incident });
  }

  for (const file of listJson(path.join(dir, "festivals"))) {
    const festival = validateFile(file, schemas.festival);
    if (!festival) continue;
    checkId(file, festival.id, ns, "festival");
    if (festivals.has(festival.id)) errors.push(`${file}: duplicate festival id ${festival.id}`);
    festivals.set(festival.id, { file, festival });
  }

  for (const file of listJson(path.join(dir, "achievements"))) {
    const achievement = validateFile(file, schemas.achievement);
    if (!achievement) continue;
    checkId(file, achievement.id, ns, "achievement");
    if (achievements.has(achievement.id)) errors.push(`${file}: duplicate achievement id ${achievement.id}`);
    if (!eventKinds.has(achievement.event)) errors.push(`${file}: achievement ${achievement.id} counts unknown event ${achievement.event}`);
    achievements.set(achievement.id, { file, achievement });
  }

  for (const file of listJson(path.join(dir, "skillpaths"))) {
    const skillPath = validateFile(file, schemas.skillpath);
    if (!skillPath) continue;
    checkId(file, skillPath.id, ns, "skillpath");
    if (skillPaths.has(skillPath.id)) errors.push(`${file}: duplicate skill path id ${skillPath.id}`);
    skillPaths.set(skillPath.id, { file, skillPath });
  }

  for (const file of listJson(path.join(dir, "oaths"))) {
    const oath = validateFile(file, schemas.oath);
    if (!oath) continue;
    checkId(file, oath.id, ns, "oath");
    if (oaths.has(oath.id)) errors.push(`${file}: duplicate oath id ${oath.id}`);
    if ((oath.kind === "victories" || oath.kind === "renown") && !(oath.goal > 0)) errors.push(`${file}: oath ${oath.id} needs a goal`);
    oaths.set(oath.id, { file, oath });
  }
  for (const file of listJson(path.join(dir, "backgrounds"))) {
    const background = validateFile(file, schemas.background);
    if (!background) continue;
    checkId(file, background.id, ns, "background");
    if (backgrounds.has(background.id)) errors.push(`${file}: duplicate background id ${background.id}`);
    backgrounds.set(background.id, { file, background });
  }
  for (const file of listJson(path.join(dir, "aims"))) {
    const aim = validateFile(file, schemas.aim);
    if (!aim) continue;
    checkId(file, aim.id, ns, "aim");
    if (aims.has(aim.id)) errors.push(`${file}: duplicate aim id ${aim.id}`);
    if ((aim.ability === undefined) !== ((aim.gain ?? 0) === 0)) errors.push(`${file}: an aim names an ability exactly when it raises one`);
    aims.set(aim.id, { file, aim });
  }
  for (const file of listJson(path.join(dir, "rumours"))) {
    const rumour = validateFile(file, schemas.rumour);
    if (!rumour) continue;
    checkId(file, rumour.id, ns, "rumour");
    if (rumours.has(rumour.id)) errors.push(`${file}: duplicate rumour id ${rumour.id}`);
    const tokens = (rumour.text.ko + rumour.text.en).match(/\{[^}]*\}/g) ?? [];
    for (const t of tokens) {
      if (!/^\{(a|b|region|faction)(:(이|을|와|은|으로))?\}$/.test(t)) errors.push(`${file}: unknown token ${t}`);
    }
    rumours.set(rumour.id, { file, rumour });
  }
  for (const file of listJson(path.join(dir, "stratagems"))) {
    const stratagem = validateFile(file, schemas.stratagem);
    if (!stratagem) continue;
    checkId(file, stratagem.id, ns, "stratagem");
    if (stratagems.has(stratagem.id)) errors.push(`${file}: duplicate stratagem id ${stratagem.id}`);
    for (const other of stratagems.values()) {
      if (other.stratagem.kind === stratagem.kind) errors.push(`${file}: a second stratagem of kind ${stratagem.kind}`);
    }
    stratagems.set(stratagem.id, { file, stratagem });
  }
  for (const file of listJson(path.join(dir, "rumourtwists"))) {
    const twist = validateFile(file, schemas.rumourtwist);
    if (!twist) continue;
    checkId(file, twist.id, ns, "rumourtwist");
    if (rumourTwists.has(twist.id)) errors.push(`${file}: duplicate rumour twist id ${twist.id}`);
    rumourTwists.set(twist.id, { file, twist });
  }
  for (const file of listJson(path.join(dir, "talks"))) {
    const talk = validateFile(file, schemas.talk);
    if (!talk) continue;
    checkId(file, talk.id, ns, "talk");
    if (talks.has(talk.id)) errors.push(`${file}: duplicate talk id ${talk.id}`);
    if ((talk.tone === "aim") !== (talk.aim !== undefined)) errors.push(`${file}: an aim talk names its aim, and only an aim talk does`);
    for (const line of talk.lines) {
      const tokens = (line.text.ko + line.text.en).match(/\{[^}]*\}/g) ?? [];
      for (const t of tokens) {
        if (!/^\{(a|b|region|faction)(:(이|을|와|은|으로))?\}$/.test(t)) errors.push(`${file}: unknown token ${t}`);
      }
    }
    talks.set(talk.id, { file, talk });
  }
  for (const file of listJson(path.join(dir, "replies"))) {
    const reply = validateFile(file, schemas.reply);
    if (!reply) continue;
    checkId(file, reply.id, ns, "reply");
    if (replies.has(reply.id)) errors.push(`${file}: duplicate reply id ${reply.id}`);
    for (const line of reply.lines) {
      const tokens = (line.ko + line.en).match(/\{[^}]*\}/g) ?? [];
      for (const t of tokens) {
        const name = /^\{(hero|me|region|court|them|where|road_destination|aim|target|spouse|liege|faith|way|home_refuge|shift_pay|lesson)(:(이|을|와|은|으로))?\}$/.exec(t)?.[1];
        if (!name) {
          errors.push(`${file}: unknown token ${t}`);
          continue;
        }
        const memoryKinds = replyMemoryTokens.get(name);
        if (memoryKinds && (!reply.recalls?.length || reply.recalls.some(cue => !memoryKinds.includes(cue.kind)))) {
          errors.push(`${file}: token ${t} requires a matching memory cue on every recall alternative`);
        }
      }
    }
    for (const f of reply.facets ?? []) if (f.min === undefined && f.max === undefined) errors.push(`${file}: a facet condition needs a min or a max`);
    replies.set(reply.id, { file, reply });
  }
  for (const file of listJson(path.join(dir, "topics"))) {
    const topic = validateFile(file, schemas.topic);
    if (!topic) continue;
    checkId(file, topic.id, ns, "topic");
    if (topics.has(topic.id)) errors.push(`${file}: duplicate topic id ${topic.id}`);
    topics.set(topic.id, { file, topic });
  }
  for (const [category, folder] of [["facet", "facets"], ["quirk", "quirks"], ["voice", "voices"], ["reaction", "reactions"], ["habit", "habits"], ["ambition", "ambitions"], ["lifestyle", "lifestyles"], ["aspiration", "aspirations"]]) {
    for (const file of listJson(path.join(dir, folder))) {
      const entry = validateFile(file, schemas[category]);
      if (!entry) continue;
      checkId(file, entry.id, ns, category);
      if (temper[category].has(entry.id)) errors.push(`${file}: duplicate ${category} id ${entry.id}`);
      if (category === "quirk") {
        const likes = new Set(entry.likes ?? []);
        for (const d of entry.dislikes ?? []) if (likes.has(d)) errors.push(`${file}: quirk both likes and dislikes ${d}`);
      }
      if (category === "reaction") {
        const tokens = (entry.text.ko + entry.text.en).match(/\{[^}]*\}/g) ?? [];
        for (const t of tokens) {
          if (!/^\{(a|b|region)(:(이|을|와|은|으로))?\}$/.test(t)) errors.push(`${file}: unknown token ${t}`);
        }
        for (const f of entry.facets ?? []) if (f.min === undefined && f.max === undefined) errors.push(`${file}: a facet condition needs a min or a max`);
      }
      if (category === "aspiration") {
        // A life's work counts what its holder can reach: the realm's numbers only for a ruler; {who} is its only token.
        const rulerOnly = new Set(["treasury", "regions", "doctrines", "prosperity", "order", "allies", "peace"]);
        for (const stage of entry.stages) {
          for (const goal of stage.goals) {
            if (rulerOnly.has(goal.measure) && entry.for !== "ruler") errors.push(`${file}: ${goal.measure} is only measured for a ruler`);
            if ((goal.measure === "ability") !== (goal.ability !== undefined)) errors.push(`${file}: an ability goal names one ability, and only it does`);
          }
        }
        for (const text of [entry.oath, entry.epilogue]) {
          const tokens = (text.ko + text.en).match(/\{[^}]*\}/g) ?? [];
          for (const t of tokens) if (!/^\{who(:(이|을|와|은|으로))?\}$/.test(t)) errors.push(`${file}: unknown token ${t}`);
        }
      }
      temper[category].set(entry.id, { file, entry });
    }
  }
  for (const file of listJson(path.join(dir, "itemsets"))) {
    const set = validateFile(file, schemas.itemset);
    if (!set) continue;
    checkId(file, set.id, ns, "itemset");
    if (itemSets.has(set.id)) errors.push(`${file}: duplicate item set id ${set.id}`);
    itemSets.set(set.id, { file, set });
  }
  for (const file of listJson(path.join(dir, "bloodlines"))) {
    const blood = validateFile(file, schemas.blood);
    if (!blood) continue;
    checkId(file, blood.id, ns, "blood");
    if (bloods.has(blood.id)) errors.push(`${file}: duplicate blood trait id ${blood.id}`);
    bloods.set(blood.id, { file, blood });
  }
  for (const file of listJson(path.join(dir, "events"))) {
    const courtEvent = validateFile(file, schemas.event);
    if (!courtEvent) continue;
    checkId(file, courtEvent.id, ns, "event");
    if (events.has(courtEvent.id)) errors.push(`${file}: duplicate court event id ${courtEvent.id}`);
    events.set(courtEvent.id, { file, courtEvent });
  }
  for (const [category, folder] of [["intent", "intents"], ["action", "actions"]]) {
    for (const file of listJson(path.join(dir, folder))) {
      const entry = validateFile(file, schemas[category]);
      if (!entry) continue;
      checkId(file, entry.id, ns, category);
      if (menu[category].has(entry.id)) errors.push(`${file}: duplicate ${category} id ${entry.id}`);
      menu[category].set(entry.id, { file, entry });
    }
  }
  for (const [category, folder] of [["skill", "skills"], ["activity", "activities"], ["encounter", "encounters"], ["interaction", "interactions"], ["venture", "ventures"], ["calling", "callings"], ["hardship", "hardships"]]) {
    for (const file of listJson(path.join(dir, folder))) {
      const entry = validateFile(file, schemas[category]);
      if (!entry) continue;
      checkId(file, entry.id, ns, category);
      if (life[category].has(entry.id)) errors.push(`${file}: duplicate ${category} id ${entry.id}`);
      life[category].set(entry.id, { file, entry });
    }
  }
  for (const [category, folder] of cityFolders) {
    for (const file of listJson(path.join(dir, folder))) {
      const entry = validateFile(file, schemas[category]);
      if (!entry) continue;
      checkId(file, entry.id, ns, category);
      if (city[category].has(entry.id)) errors.push(`${file}: duplicate ${category} id ${entry.id}`);
      city[category].set(entry.id, { file, entry });
    }
  }
  for (const [category, folder] of [["ware", "wares"], ["estate", "estates"]]) {
    for (const file of listJson(path.join(dir, folder))) {
      const entry = validateFile(file, schemas[category]);
      if (!entry) continue;
      checkId(file, entry.id, ns, category);
      if (manor[category].has(entry.id)) errors.push(`${file}: duplicate ${category} id ${entry.id}`);
      manor[category].set(entry.id, { file, entry });
    }
  }
  for (const [category, folder] of [["structure", "structures"], ["townstyle", "townstyles"], ["chatter", "chatter"]]) {
    for (const file of listJson(path.join(dir, folder))) {
      const entry = validateFile(file, schemas[category]);
      if (!entry) continue;
      checkId(file, entry.id, ns, category);
      if (town[category].has(entry.id)) errors.push(`${file}: duplicate ${category} id ${entry.id}`);
      town[category].set(entry.id, { file, entry });
    }
  }
  for (const [category, folder] of [["sitekind", "sitekinds"], ["landmark", "landmarks"], ["feat", "feats"], ["customs", "customs"], ["landscape", "landscapes"], ["wild", "wilds"], ["passer", "passers"]]) {
    for (const file of listJson(path.join(dir, folder))) {
      const entry = validateFile(file, schemas[category]);
      if (!entry) continue;
      checkId(file, entry.id, ns, category);
      if (explore[category].has(entry.id)) errors.push(`${file}: duplicate ${category} id ${entry.id}`);
      explore[category].set(entry.id, { file, entry });
    }
  }
  for (const [category, folder] of [["lore", "lore"], ["saga", "saga"], ["prologue", "prologues"], ["chain", "chains"], ["era", "eras"], ["book", "books"], ["bookset", "booksets"]]) {
    for (const file of listJson(path.join(dir, folder))) {
      const entry = validateFile(file, schemas[category]);
      if (!entry) continue;
      checkId(file, entry.id, ns, category);
      if (story[category].has(entry.id)) errors.push(`${file}: duplicate ${category} id ${entry.id}`);
      story[category].set(entry.id, { file, entry });
    }
  }
  for (const file of listJson(path.join(dir, "quests"))) {
    const quest = validateFile(file, schemas.quest);
    if (!quest) continue;
    checkId(file, quest.id, ns, "quest");
    if (quests.has(quest.id)) errors.push(`${file}: duplicate quest id ${quest.id}`);
    quests.set(quest.id, { file, quest });
  }
}

const pilgrimReferrals = new Set();
for (const { file, aim } of aims.values()) {
  if (aim.preferHolySites && aim.kind !== "pilgrimage") {
    errors.push(`${file}: only a pilgrimage can prefer holy sites`);
  }
  if (!aim.patronReferral) continue;
  const referral = quests.get(aim.patronReferral)?.quest;
  if (!aim.preferHolySites || !referral || (referral.kind ?? "courier") !== "courier" || !referral.sequelOnly || referral.story) {
    errors.push(`${file}: a pilgrimage referral requires holy sites and a private follow-up courier quest`);
  } else {
    pilgrimReferrals.add(aim.patronReferral);
  }
}

// Quests: an escort needs men and nothing else does; an introduction's text should name the person it is after.
for (const [id, { file, quest }] of quests) {
  if (quest.destinationTollWrit && (!quest.story || (quest.kind ?? "courier") !== "courier" || quest.foreignDestination)) {
    errors.push(file + ": " + id + " needs a domestic story courier for a destination toll writ");
  }
  if (quest.kind === "escort" && !(quest.needsMen > 0)) errors.push(`${file}: escort ${id} needs men (needsMen)`);
  if (quest.kind !== "escort" && quest.needsMen > 0) errors.push(`${file}: only an escort needs men (${id})`);
  if (quest.kind === "introduce" && !(quest.text.ko.includes("{target}") && quest.text.en.includes("{target}"))) errors.push(`${file}: introduction ${id} never names {target}`);
  if (quest.culture && !cultures.has(quest.culture)) errors.push(`${file}: quest ${id} names unknown culture ${quest.culture}`);
  if (quest.rewardItem && !items.has(quest.rewardItem)) errors.push(`${file}: quest ${id} rewards unknown item ${quest.rewardItem}`);
  if (quest.kind !== "introduce" && (quest.ability || quest.minAbility !== undefined)) errors.push(`${file}: only an introduction asks for an ability (${id})`);
  for (const next of quest.followUps ?? []) {
    if (next.quest === id) errors.push(`${file}: quest ${id} follows itself`);
    else if (!quests.has(next.quest)) errors.push(`${file}: quest ${id} follows unknown quest ${next.quest}`);
  }
  if (quest.sequelOnly && !pilgrimReferrals.has(id) && ![...quests.values()].some(({ quest: other }) => (other.followUps ?? []).some((n) => n.quest === id))) {
    errors.push(`${file}: quest ${id} is a sequel nothing leads to`);
  }
}

// The wide world: landmarks stand on land of a known kind and keep unique items; kinds name known peoples and
// continents and carry prefixes when scattered; customs describe known cultures; charts map known continents.
for (const [id, { file, entry }] of explore.sitekind) {
  if (entry.people && !peoples.has(entry.people)) errors.push(`${file}: ${id} houses unknown people ${entry.people}`);
  for (const c of entry.continents ?? []) if (!continents.has(c)) errors.push(`${file}: ${id} names unknown continent ${c}`);
  if ((entry.weight ?? 10) > 0 && !(entry.prefixes?.length > 0)) errors.push(`${file}: ${id} is scattered but has no prefixes to name its sites`);
  if ((entry.silverMax ?? 20) < (entry.silverMin ?? 4)) errors.push(`${file}: ${id} silverMax below silverMin`);
  if ((entry.itemTierMax ?? 2) < (entry.itemTierMin ?? 1)) errors.push(`${file}: ${id} itemTierMax below itemTierMin`);
  for (const e of entry.visit ?? []) if (e.item && !items.has(e.item)) errors.push(`${file}: ${id} gives unknown item ${e.item}`);
}
for (const [id, { file, entry }] of explore.landmark) {
  const region = regions.get(entry.region);
  if (!region) errors.push(`${file}: ${id} stands in unknown region ${entry.region}`);
  else if (region.region.kind === "sea") errors.push(`${file}: ${id} cannot stand on open water`);
  if (!explore.sitekind.has(entry.kind)) errors.push(`${file}: ${id} is of unknown kind ${entry.kind}`);
  if (entry.item && !(items.get(entry.item)?.item.unique)) errors.push(`${file}: ${id} keeps ${entry.item}, which is not a unique item`);
}
for (const [id, { file, entry }] of explore.feat) {
  if ((entry.kind === "category") !== (entry.category !== undefined)) errors.push(`${file}: only a category feat names a category, and it must (${id})`);
}
for (const [id, { file, entry }] of explore.customs) {
  if (!cultures.has(entry.culture)) errors.push(`${file}: ${id} describes unknown culture ${entry.culture}`);
}
for (const [id, { file, item }] of items) {
  if (item.chart && !continents.has(item.chart.continent)) errors.push(`${file}: chart ${id} maps unknown continent ${item.chart.continent}`);
}

// Blood traits: an upgrade is a higher trait of the same group.
for (const [id, { file, blood }] of bloods) {
  if (!blood.upgrade) continue;
  const higher = bloods.get(blood.upgrade);
  if (!higher) errors.push(`${file}: ${id} upgrades to unknown ${blood.upgrade}`);
  else if (higher.blood.group !== blood.group || (higher.blood.tier ?? 0) <= (blood.tier ?? 0)) errors.push(`${file}: ${id} must upgrade to a higher trait of its group`);
}

// Town life: skills, items, encounters, buildings and cultures named exist; scenes lead only to scenes of their own
// encounter and every scene can be reached; a range's max lies above its amount; {other} appears only where there is one.
{
  const lifeRefs = (file, where, requires) => {
    if (!requires) return;
    if (requires.skill && !life.skill.has(requires.skill)) errors.push(`${file}: ${where} needs unknown skill ${requires.skill}`);
    if (requires.venture && !life.venture.has(requires.venture)) errors.push(`${file}: ${where} needs unknown venture ${requires.venture}`);
    if (requires.hardship && !life.hardship.has(requires.hardship)) errors.push(`${file}: ${where} needs unknown hardship ${requires.hardship}`);
    if (requires.calling && !life.calling.has(requires.calling)) errors.push(`${file}: ${where} needs unknown calling ${requires.calling}`);
    if (requires.calling && (requires.callingRank ?? 0) >= (life.calling.get(requires.calling)?.entry.ranks.length ?? 99)) errors.push(`${file}: ${where} needs a rank its calling does not have`);
    for (const b of requires.buildings ?? []) if (!realm.building.has(b)) errors.push(`${file}: ${where} needs unknown building ${b}`);
    for (const c of requires.cultures ?? []) if (!cultures.has(c)) errors.push(`${file}: ${where} needs unknown culture ${c}`);
  };
  const lifeEffects = (file, where, effects) => {
    for (const e of effects ?? []) {
      if (e.hardship && (e.kind !== "relief" || !life.hardship.has(e.hardship) || life.hardship.get(e.hardship).entry.boon)) {
        errors.push(file + ": " + where + " names a hardship that is not adverse relief (" + e.hardship + ")");
      }
      if (e.skill && !life.skill.has(e.skill)) errors.push(`${file}: ${where} trains unknown skill ${e.skill}`);
      if (e.item && !items.has(e.item)) errors.push(`${file}: ${where} gives unknown item ${e.item}`);
      if (e.encounter && !life.encounter.has(e.encounter)) errors.push(`${file}: ${where} opens unknown encounter ${e.encounter}`);
      if (e.kind === "lore" && !story.lore.has(e.lore)) errors.push(`${file}: ${where} tells unknown lore ${e.lore}`);
      if (e.max !== undefined && !(e.max > (e.amount ?? 0))) errors.push(`${file}: ${where} has a ${e.kind} range whose max is not above its amount`);
      if (e.kind === "ability" && !e.ability) errors.push(`${file}: ${where} raises no named ability`);
      if (e.kind === "skill" && !e.skill) errors.push(`${file}: ${where} trains no named skill`);
    }
  };
  const lifeCheck = (file, where, check) => {
    if (!check) return;
    if (!check.ability && !check.skill) errors.push(`${file}: ${where} checks neither an ability nor a skill`);
    if (check.skill && !life.skill.has(check.skill)) errors.push(`${file}: ${where} checks unknown skill ${check.skill}`);
  };
  const roles = new Map();
  for (const [id, { file, entry }] of life.skill) {
    if (entry.role) {
      if (roles.has(entry.role)) errors.push(`${file}: role ${entry.role} is taken by ${roles.get(entry.role)} already`);
      roles.set(entry.role, id);
    }
  }
  const noOther = (file, where, effects) => {
    for (const e of effects ?? []) if (["relation", "other_silver", "other_stress", "other_fame", "companion"].includes(e.kind)) errors.push(`${file}: ${where} has a ${e.kind} effect but no other person`);
  };
  for (const [id, { file, entry }] of life.activity) {
    noOther(file, id, entry.success);
    noOther(file, id, entry.failure);
    lifeRefs(file, id, entry.requires);
    lifeCheck(file, id, entry.check);
    lifeEffects(file, id, entry.success);
    lifeEffects(file, id, entry.failure);
    if (!entry.check && (entry.failure ?? []).length > 0) errors.push(`${file}: ${id} has no check, so it never fails; drop failure`);
  }
  for (const [id, { file, entry }] of life.encounter) {
    if (entry.venues.includes("venture") && entry.other) errors.push(`${file}: ${id} is a business happening and cannot have another person`);
    const ventureFx = (fx) => (fx ?? []).some((e) => e.kind.startsWith("venture_"));
    if (!entry.venues.includes("venture") && entry.scenes.some((sc) => sc.options.some((o) => ventureFx(o.effects) || ventureFx(o.failEffects))) && !entry.requires?.venture)
      errors.push(`${file}: ${id} changes a business but is neither a business happening nor needs a venture`);
    if (!entry.other) for (const sc of entry.scenes) for (const o of sc.options) { noOther(file, `${id}/${sc.id}`, o.effects); noOther(file, `${id}/${sc.id}`, o.failEffects); }
    lifeRefs(file, id, entry.requires);
    const ids = new Set(entry.scenes.map((s) => s.id));
    if (ids.size !== entry.scenes.length) errors.push(`${file}: ${id} repeats a scene id`);
    const reached = new Set([entry.scenes[0].id]);
    const queue = [entry.scenes[0]];
    while (queue.length) {
      const scene = queue.shift();
      const text = scene.text.ko + scene.text.en;
      if (!entry.other && text.includes("{other}")) errors.push(`${file}: ${id} scene ${scene.id} names {other} but the encounter has none`);
      for (const [i, option] of scene.options.entries()) {
        const where = `${id} scene ${scene.id} answer ${i}`;
        lifeRefs(file, where, option.requires);
        lifeCheck(file, where, option.check);
        lifeEffects(file, where, option.effects);
        lifeEffects(file, where, option.failEffects);
        if (!option.check && (option.failEffects || option.failNext || option.failText)) errors.push(`${file}: ${where} cannot fail without a check`);
        for (const next of [option.next, option.failNext]) {
          if (!next) continue;
          if (!ids.has(next)) errors.push(`${file}: ${where} leads to unknown scene ${next}`);
          else if (!reached.has(next)) {
            reached.add(next);
            queue.push(entry.scenes.find((s) => s.id === next));
          }
        }
      }
    }
    for (const sid of ids) if (!reached.has(sid)) errors.push(`${file}: ${id} scene ${sid} cannot be reached`);
  }
  for (const [id, { file, entry }] of life.interaction) {
    lifeRefs(file, id, entry.requires);
    lifeEffects(file, id, entry.success);
    lifeEffects(file, id, entry.failure);
    if (entry.skill && !life.skill.has(entry.skill)) errors.push(`${file}: ${id} leans on unknown skill ${entry.skill}`);
    if ((entry.minRelation ?? -100) > (entry.maxRelation ?? 100)) errors.push(`${file}: ${id} minRelation is above maxRelation`);
  }
  for (const [id, { file, entry }] of life.calling) {
    lifeRefs(file, id, entry.requires);
    if (!life.skill.has(entry.skill)) errors.push(`${file}: ${id} lives by unknown skill ${entry.skill}`);
    for (let r = 1; r < entry.ranks.length; r++) {
      if ((entry.ranks[r].skillLevel ?? 0) < (entry.ranks[r - 1].skillLevel ?? 0)) errors.push(`${file}: ${id} rank ${r} needs less skill than the rank below`);
    }
  }
  for (const [id, { file, entry }] of life.hardship) {
    if ((entry.minDays ?? 10) > (entry.maxDays ?? 30)) errors.push(`${file}: ${id} minDays is above maxDays`);
    for (const f of entry.follows ?? []) if (!life.hardship.has(f.hardship)) errors.push(`${file}: ${id} follows unknown hardship ${f.hardship}`);
  }
  for (const [id, { file, entry }] of life.venture) {
    lifeRefs(file, id, entry.requires);
    if (entry.skill && !life.skill.has(entry.skill)) errors.push(`${file}: ${id} leans on unknown skill ${entry.skill}`);
  }
}

// Court events: a relation with "the other" needs the event to name one.
const houseMeetings = ["house_favor", "house_crown", "house_feud", "house_aid", "house_truce_review", "house_memorial", "house_pact_review", "house_feud_mediation"];
for (const [id, { file, courtEvent }] of events) {
  const house = houseMeetings.includes(courtEvent.other);
  if (house && (courtEvent.subject !== (courtEvent.other === "house_crown" ? "ruler" : "anyone")
      || courtEvent.artifact || courtEvent.dilemma || courtEvent.chainOnly)) {
    errors.push(file + ": a house meeting must be drawn from its own family history");
  }
  if (["displaced", "shared_shift", "road_food", "road_greeting", "road_directions", "same_traveller"].includes(courtEvent.other)
      && (courtEvent.subject !== "road" || courtEvent.artifact || !!courtEvent.chainOnly !== (courtEvent.other === "same_traveller"))) {
    errors.push(file + ": a memory-based meeting starts a road event and the same traveler continues one");
  }
  for (const option of courtEvent.options) {
    const next = events.get(option.next?.event)?.courtEvent;
    if (["displaced", "shared_shift", "road_food", "road_greeting", "road_directions"].includes(next?.other) || (next?.other === "same_traveller" && !courtEvent.other)) {
      errors.push(file + ": a road follow-up needs the traveler named by the earlier event");
    }
    if (houseMeetings.includes(next?.other)) {
      errors.push(file + ": a house meeting requires its own living participants");
    }
    const effects = [...(option.effects ?? []), ...(option.failure ?? [])];
    if (house && effects.length > 1) errors.push(file + ": an option can settle only one house matter");
    for (const effect of effects) {
      const kind = effect.kind;
      const expected = {
        house_pact: ["house_favor", "house_crown", "house_pact_review"],
        house_repayment: ["house_favor"],
        house_aid: ["house_aid"],
        house_retaliation: ["house_feud", "house_memorial"],
        house_mediation: ["house_feud", "house_feud_mediation"],
        house_memorial: ["house_memorial"],
        house_reconciliation: ["house_feud", "house_truce_review"],
        house_truce: ["house_feud", "house_truce_review", "house_memorial"],
      }[kind];
      const amountFits = kind === "house_repayment" || kind === "house_aid" ? effect.amount > 0 : (effect.amount ?? 0) === 0;
      if (expected ? !expected.includes(courtEvent.other) || !amountFits : house) {
        errors.push(file + ": the effect must match the kind of house meeting");
      }
      if (kind === "share_market_shift" && (courtEvent.other !== "same_traveller" || (effect.amount ?? 0) !== 0
        || option.check || (option.effects?.length ?? 0) !== 1 || (option.failure?.length ?? 0) !== 0
        || courtEvent.options.every(choice => choice.effects?.some(item => item.kind === kind)))) {
        errors.push(file + ": a shared market shift needs the same traveler, a single unconditional effect, and another choice");
      }
      if ((kind === "pay_road_meal_forward" || kind === "share_road_meal_forward") && (courtEvent.subject !== "road" || courtEvent.other !== "same_traveller"
        || !courtEvent.chainOnly || (effect.amount ?? 0) !== 0 || option.check
        || (option.effects?.length ?? 0) !== 1 || (option.failure?.length ?? 0) !== 0
        || courtEvent.options.every(choice => choice.effects?.some(item =>
          item.kind === "pay_road_meal_forward" || item.kind === "share_road_meal_forward")))) {
        errors.push(file + ": a meal for a guest needs the same traveller, a single unconditional effect, and another choice");
      }
      if (effect.kind === "receive_other_silver" && (!courtEvent.other || !(effect.amount > 0))) errors.push(file + ": taking silver needs a named payer and a positive amount");
      if (effect.kind === "relation_other" && !courtEvent.other) errors.push(`${file}: event ${id} changes the relation with an other it never names`);
      if (effect.kind === "ability" && !effect.ability) errors.push(`${file}: event ${id} raises an ability without naming it`);
      if (effect.kind === "approval" && !effect.bloc) errors.push(`${file}: event ${id} moves an estate's approval without naming the estate`);
    }
  }
  // A dilemma befalls the ruler and is drawn on its own; dilemma-only fields mean nothing elsewhere.
  if (courtEvent.dilemma && (courtEvent.subject !== "ruler" || courtEvent.chainOnly)) errors.push(`${file}: dilemma ${id} must befall the ruler and not be chain-only`);
  if (!courtEvent.dilemma && (courtEvent.stages || courtEvent.facets || courtEvent.realm || courtEvent.cooldown)) errors.push(`${file}: event ${id} sets dilemma conditions but is no dilemma`);
}

// Items: a culture named exists; a treasure is kept, not worn, so it carries no battle numbers.
for (const [id, { file, item }] of items) {
  if (item.culture && !cultures.has(item.culture)) errors.push(`${file}: item ${id} references unknown culture ${item.culture}`);
  if (item.slot === "treasure" && ((item.hpPercent ?? 0) || (item.attackPercent ?? 0) || (item.defense ?? 0) || (item.speedPercent ?? 0))) {
    errors.push(`${file}: treasure ${id} carries battle numbers; only worn items may`);
  }
  if (item.set && !itemSets.has(item.set)) errors.push(`${file}: item ${id} belongs to unknown set ${item.set}`);
  if (item.set && item.slot === "treasure") errors.push(`${file}: treasure ${id} is kept, not worn, so it cannot belong to a set`);
}

// Item sets: bonus counts rise and stay within the pieces that name the set.
for (const [id, { file, set }] of itemSets) {
  const pieces = [...items.values()].filter(({ item }) => item.set === id).length;
  let last = 1;
  for (const bonus of set.bonuses) {
    if (bonus.count <= last || bonus.count > pieces) errors.push(`${file}: set ${id} bonus for ${bonus.count} pieces, but counts must rise and it has ${pieces}`);
    last = bonus.count;
  }
}

// Realm content: the cultures, doctrines, buildings and goods named exist; doctrine rows only look back.
const known = (map, id, file, what) => { if (id && !map.has(id)) errors.push(`${file}: names unknown ${what} ${id}`); };
for (const [, { file, entry }] of manor.ware) {
  if (entry.arms && entry.kind !== "arms") errors.push(`${file}: only arms name the role their bearer fights in`);
}
let halls = 0;
for (const [, { file, entry }] of manor.estate) {
  const wares = [...(entry.wares ?? []), ...(entry.recipe?.inputs ?? []), ...(entry.recipe?.outputs ?? [])];
  for (const w of wares) known(manor.ware, w.ware, file, "ware");
  if (entry.recipe && !(entry.workers > 0)) errors.push(`${file}: a recipe needs workers`);
  if ((entry.defense ?? "none") !== "none" && (entry.size[0] !== 1 || entry.size[1] !== 1 || !(entry.strength > 0))) errors.push(`${file}: walls, gates and towers are single tiles with a strength`);
  if (entry.mood && !(entry.recipe && entry.serves > 0)) errors.push(`${file}: a building that lifts the mood when supplied needs a recipe and the number it serves`);
  if (entry.category === "hall") { halls++; if (!entry.unique) errors.push(`${file}: the hall is unique`); }
}
// Town content: every named commodity, class, district, workshop, policy and good exists; class shares make a whole.
const kindsMade = new Set([...city.commodity.values()].map(({ entry }) => entry.kind));
const cityMods = (list, file) => { for (const m of list ?? []) { known(city.class, m.class, file, "class"); if (m.kind && !kindsMade.has(m.kind)) errors.push(`${file}: no commodity is of kind ${m.kind}`); } };
for (const [, { file, entry }] of city.commodity) known(goods, entry.good, file, "good");
const wareOwner = new Map();
for (const [id, { file, entry }] of city.commodity) {
  for (const w of entry.wares ?? []) {
    known(manor.ware, w, file, "ware");
    if (wareOwner.has(w)) errors.push(`${file}: ware ${w} already belongs to ${wareOwner.get(w)}`);
    wareOwner.set(w, id);
  }
}
let shares = 0;
for (const [, { file, entry }] of city.class) {
  shares += entry.share ?? 0;
  known(city.class, entry.risesTo, file, "class");
  for (const n of entry.needs) {
    if ((n.commodity === undefined) === (n.kind === undefined)) errors.push(`${file}: each need names one commodity or one kind`);
    known(city.commodity, n.commodity, file, "commodity");
    if (n.kind && !kindsMade.has(n.kind)) errors.push(`${file}: no commodity is of kind ${n.kind}`);
  }
}
if (city.class.size > 0 && shares !== 1000) errors.push(`classes: the shares add up to ${shares}, not 1000`);
for (const [, { file, entry }] of city.district) { for (const h of entry.housing ?? []) known(city.class, h.class, file, "class"); cityMods(entry.effects, file); }
for (const [, { file, entry }] of city.workshop) {
  known(city.district, entry.district, file, "district");
  known(city.class, entry.class, file, "class");
  for (const a of [...(entry.inputs ?? []), ...(entry.outputs ?? [])]) known(city.commodity, a.commodity, file, "commodity");
  for (const g of entry.goods ?? []) known(goods, g, file, "good");
  if (!(entry.workers > 0) && ((entry.inputs ?? []).length || (entry.outputs ?? []).length)) errors.push(`${file}: a workshop that makes or uses things needs workers`);
  cityMods(entry.effects, file);
}
for (const [, { file, entry }] of city.office) cityMods(entry.effects, file);
for (const [, { file, entry }] of city.specialty) {
  known(city.commodity, entry.commodity, file, "commodity");
  known(city.workshop, entry.workshop, file, "workshop");
  for (const g of entry.goods ?? []) known(goods, g, file, "good");
  const w = city.workshop.get(entry.workshop)?.entry;
  if (w && !(w.outputs ?? []).some((o) => o.commodity === entry.commodity)) errors.push(`${file}: ${entry.workshop} does not make ${entry.commodity}`);
}
for (const [, { file, entry }] of city.shock) {
  if (!entry.commodity === !entry.kind) errors.push(`${file}: a shock names one commodity or one kind`);
  known(city.commodity, entry.commodity, file, "commodity");
  if (entry.kind && !kindsMade.has(entry.kind)) errors.push(`${file}: no commodity is of kind ${entry.kind}`);
}
for (const [, { file, entry }] of city.policy) { cityMods(entry.effects, file); for (const a of entry.approval ?? []) known(city.class, a.class, file, "class"); }
for (const [, { file, entry }] of city.guild) {
  known(city.class, entry.class, file, "class");
  for (const w of entry.workshops) known(city.workshop, w, file, "workshop");
  known(city.policy, entry.wants, file, "policy");
  cityMods(entry.effects, file);
  cityMods(entry.charter, file);
}
for (const [, { file, entry }] of city.tax) {
  known(city.class, entry.class, file, "class");
  known(city.class, entry.approvalClass, file, "class");
  known(city.commodity, entry.commodity, file, "commodity");
  if ((entry.base === "sales") !== (entry.commodity !== undefined)) errors.push(`${file}: a sales tax names a commodity and no other tax does`);
  if (entry.base === "output" && !entry.class) errors.push(`${file}: an output tax names its class`);
  if ((entry.default ?? 0) >= entry.levels.length) errors.push(`${file}: the default level is past the last`);
}
{
  const ranks = [...city.tier.values()].map(({ entry }) => entry).sort((a, b) => a.rank - b.rank);
  for (let i = 1; i < ranks.length; i++) if (ranks[i].rank === ranks[i - 1].rank || ranks[i].population <= ranks[i - 1].population) errors.push(`tiers: ${ranks[i].id} needs its own rank and more people than ${ranks[i - 1].id}`);
}
// Town plans: structures stand for buildings that exist; one style per culture; each venue has a structure.
const venues = new Map();
const standsFor = new Map();
for (const [, { file, entry }] of town.structure) {
  for (const b of entry.buildings ?? []) {
    known(realm.building, b, file, "building");
    if (standsFor.has(b)) errors.push(`${file}: building ${b} already stands as ${standsFor.get(b)}`);
    standsFor.set(b, entry.id);
  }
  if (entry.venue && !entry.seat) {
    if (venues.has(entry.venue)) errors.push(`${file}: venue ${entry.venue} already has ${venues.get(entry.venue)}`);
    venues.set(entry.venue, entry.id);
  }
  if (entry.venue && !entry.unique) errors.push(`${file}: a venue's structure is unique`);
  if (entry.decor && entry.venue) errors.push(`${file}: decor has no door, so it cannot be a venue`);
}
const folkRoles = new Set();
for (const pack of fs.readdirSync(root)) {
  const folkFile = path.join(root, pack, "sprites", "folk.json");
  if (fs.existsSync(folkFile)) for (const look of readJson(folkFile).looks ?? []) folkRoles.add(look.id);
}
for (const [, { file, entry }] of town.chatter) {
  for (const c of entry.cultures ?? []) known(cultures, c, file, "culture");
  for (const r of entry.roles ?? []) if (folkRoles.size > 0 && !folkRoles.has(r)) errors.push(`${file}: role ${r} is not a townsfolk look`);
  if (entry.bark && entry.lines.length > 1) errors.push(`${file}: a line said in passing has one line`);
}
const styled = new Set();
for (const [, { file, entry }] of town.townstyle) {
  known(cultures, entry.culture, file, "culture");
  if (styled.has(entry.culture)) errors.push(`${file}: culture ${entry.culture} has two town styles`);
  styled.add(entry.culture);
}
if (manor.estate.size > 0 && halls !== 1) errors.push(`estates: exactly one estate building is the hall (found ${halls})`);
for (const [, { file, entry }] of realm.building) {
  known(cultures, entry.culture, file, "culture");
  known(realm.doctrine, entry.doctrine, file, "doctrine");
  known(realm.building, entry.upgrades, file, "building");
  known(goods, entry.good, file, "good");
  if (entry.wonder && !entry.seat) errors.push(`${file}: a great work stands in the seat`);
}
for (const [id, { file, entry }] of realm.doctrine) {
  known(cultures, entry.culture, file, "culture");
  for (const need of entry.requires ?? []) {
    const before = realm.doctrine.get(need);
    if (!before) errors.push(`${file}: doctrine ${id} requires unknown doctrine ${need}`);
    else if (before.entry.tier >= entry.tier) errors.push(`${file}: doctrine ${id} requires ${need}, which is not on an earlier row`);
  }
}
for (const [, { file, entry }] of realm.edict) {
  known(cultures, entry.culture, file, "culture");
  known(realm.doctrine, entry.doctrine, file, "doctrine");
}
for (const [, { file, entry }] of realm.focus) {
  known(realm.doctrine, entry.doctrine, file, "doctrine");
}
for (const [, { file, entry }] of realm.affair) {
  known(cultures, entry.trigger.culture, file, "culture");
  known(realm.bloc, entry.trigger.bloc, file, "bloc");
  if ((entry.trigger.blocBelow !== undefined || entry.trigger.blocAbove !== undefined) && !entry.trigger.bloc) errors.push(`${file}: a bloc threshold names its bloc`);
  known(realm.building, entry.trigger.building, file, "building");
  known(goods, entry.trigger.good, file, "good");
  if (entry.options.length > 4) errors.push(`${file}: an affair offers at most four answers`);
  for (const option of entry.options) {
    for (let e = option.effect; e; e = e.otherwise) {
      known(realm.building, e.building, file, "building");
      for (const b of e.blocs ?? []) known(realm.bloc, b.bloc, file, "bloc");
      if ((e.chance ?? 100) < 100 && !e.otherwise) errors.push(`${file}: an answer that may fail says what happens otherwise`);
    }
  }
}
// Council seats, laws and blocs (조정·국법·신분).
for (const [, { file, entry }] of realm.seat) {
  const keys = entry.duties.map((d) => d.key);
  if (new Set(keys).size !== keys.length) errors.push(`${file}: a seat names a duty twice`);
}
const lawLevels = new Map();
for (const [, { file, entry }] of realm.law) {
  if (!realm.lawgroup.has(entry.group)) { errors.push(`${file}: names unknown law group ${entry.group}`); continue; }
  known(realm.doctrine, entry.doctrine, file, "doctrine");
  for (const c of entry.startCultures ?? []) known(cultures, c, file, "culture");
  for (const b of entry.blocs ?? []) known(realm.bloc, b.bloc, file, "bloc");
  const levels = lawLevels.get(entry.group) ?? { levels: [], defaults: 0 };
  levels.levels.push(entry.level);
  levels.defaults += entry.default ? 1 : 0;
  lawLevels.set(entry.group, levels);
}
for (const [id, { file }] of realm.lawgroup) {
  const levels = lawLevels.get(id);
  if (!levels) { errors.push(`${file}: law group ${id} has no laws`); continue; }
  const sorted = [...levels.levels].sort((a, b) => a - b);
  if (sorted.some((v, i) => v !== i)) errors.push(`${file}: the laws of ${id} take the levels 0, 1, 2 ... once each`);
  if (levels.defaults !== 1) errors.push(`${file}: law group ${id} has exactly one default law`);
}

// Faiths (신앙): families and tenets exist, holy sites are regions, heresies break from a faith of their own family,
// and every culture starts in exactly one faith.
for (const [id, { file, entry }] of realm.faithfamily) {
  if (entry.myth && !story.lore.has(entry.myth)) errors.push(`${file}: faith family ${id} tells an unknown creation myth ${entry.myth}`);
  if (entry.breaking && !story.lore.has(entry.breaking)) errors.push(`${file}: faith family ${id} keeps an unknown record of the breaking ${entry.breaking}`);
}
const startFaith = new Map();
for (const [id, { file, entry }] of realm.faith) {
  known(realm.faithfamily, entry.family, file, "faith family");
  for (const tnt of entry.tenets) known(realm.tenet, tnt, file, "tenet");
  if (new Set(entry.tenets).size !== entry.tenets.length) errors.push(`${file}: a faith names a tenet twice`);
  for (const r of entry.holySites) known(regions, r, file, "region");
  if (entry.guestShrines?.length && (entry.secret || entry.pilgrimage === "forbidden" || entry.guestShrines.some(site => {
    const region = regions.get(site)?.region;
    return !region || region.kind === "sea" || entry.holySites.includes(site);
  }))) errors.push(`${file}: guest shrines need a public faith open to pilgrimage and distinct land sites`);
  if ((entry.head === "none") !== (entry.headTitle === undefined)) errors.push(`${file}: a faith with a head names its title, and only then`);
  for (const v of entry.virtues ?? []) if ((entry.sins ?? []).includes(v)) errors.push(`${file}: ${v} is both a virtue and a sin`);
  if (entry.heresyOf) {
    const parent = realm.faith.get(entry.heresyOf);
    if (!parent) errors.push(`${file}: breaks from unknown faith ${entry.heresyOf}`);
    else if (parent.entry.family !== entry.family) errors.push(`${file}: a heresy stays in the family of the faith it breaks from`);
    else if (parent.entry.heresyOf) errors.push(`${file}: a heresy breaks from a faith, not from another heresy`);
    if (entry.startCultures) errors.push(`${file}: a heresy has no starting cultures`);
  }
  for (const c of entry.startCultures ?? []) {
    known(cultures, c, file, "culture");
    if (startFaith.has(c)) errors.push(`${file}: culture ${c} already starts in ${startFaith.get(c)}`);
    startFaith.set(c, id);
  }
}
if (realm.faith.size > 0) {
  for (const [c] of cultures) if (!startFaith.has(c)) errors.push(`culture ${c} starts in no faith`);
}

// Cultural ways (문화): ages need more doctrines one after another, traditions name known cultures, need an age that
// exists, name their ground only with a count, and no culture starts with more traditions than the first age holds.
const ages = [...realm.age.values()].map(a => a.entry).sort((a, b) => (a.order ?? 0) - (b.order ?? 0));
ages.forEach((a, i) => {
  if (i === 0 ? a.doctrines !== 0 : a.doctrines <= ages[i - 1].doctrines || a.slots < ages[i - 1].slots)
    errors.push(`${realm.age.get(a.id).file}: the first age needs no doctrines; each later one needs more and opens no fewer slots`);
});
const startTraditions = new Map();
for (const [, { file, entry }] of realm.tradition) {
  if ((entry.needsTerrain === undefined) !== (entry.needsCount === undefined)) errors.push(`${file}: a tradition names ground and a count together`);
  if ((entry.needsAge ?? 0) >= Math.max(1, ages.length)) errors.push(`${file}: needs an age that does not exist`);
  if (entry.effects.length === 0) errors.push(`${file}: a tradition has effects`);
  for (const c of entry.startCultures ?? []) {
    known(cultures, c, file, "culture");
    startTraditions.set(c, (startTraditions.get(c) ?? 0) + 1);
  }
}
for (const [c, n] of startTraditions) if (ages.length > 0 && n > ages[0].slots) errors.push(`culture ${c} starts with ${n} traditions, more than ${ages[0].slots}`);

// Calendars: every season has an id of its own.
for (const [id, { file, calendar }] of calendars) {
  const ids = calendar.seasons.map((s) => s.id);
  if (new Set(ids).size !== ids.length) errors.push(`${file}: calendar ${id} names a season twice`);
}

// Monster trophies are items that exist.
for (const [id, { file, monster }] of monsters) {
  if (monster.trophy && !items.has(monster.trophy)) errors.push(`${file}: monster ${id} leaves unknown trophy ${monster.trophy}`);
}

// Treasures hide in the lands of cultures that exist and hold items that exist.
for (const [id, { file, craft }] of crafts) {
  const made = items.get(craft.item);
  if (!made) errors.push(`${file}: craft ${id} makes unknown item ${craft.item}`);
  else if (!made.item.crafted) errors.push(`${file}: craft ${id} makes ${craft.item}, which is not marked crafted`);
}
for (const [id, { file, treasure }] of treasures) {
  for (const culture of treasure.cultures ?? []) {
    if (!cultures.has(culture)) errors.push(`${file}: treasure ${id} is hidden in unknown culture ${culture}`);
  }
  if (treasure.item && !items.has(treasure.item)) errors.push(`${file}: treasure ${id} hides unknown item ${treasure.item}`);
}

// Training halls stand in the towns of cultures that exist.
for (const [id, { file, game }] of campGames) {
  for (const culture of game.cultures ?? []) {
    if (!cultures.has(culture)) errors.push(`${file}: ${id} is played by the armies of unknown culture ${culture}`);
  }
}

for (const [id, { file, poem }] of poems) {
  for (const culture of poem.cultures ?? []) {
    if (!cultures.has(culture)) errors.push(`${file}: ${id} is set at the courts of unknown culture ${culture}`);
  }
}

for (const [id, { file, rite }] of rites) {
  for (const culture of rite.cultures ?? []) {
    if (!cultures.has(culture)) errors.push(`${file}: ${id} is held in the lands of unknown culture ${culture}`);
  }
}

for (const [id, { file, kindness }] of kindnesses) {
  for (const culture of kindness.cultures ?? []) {
    if (!cultures.has(culture)) errors.push(`${file}: ${id} is done in the towns of unknown culture ${culture}`);
  }
}

for (const [id, { file, revel }] of revels) {
  for (const culture of revel.cultures ?? []) {
    if (!cultures.has(culture)) errors.push(`${file}: ${id} is kept by the armies of unknown culture ${culture}`);
  }
}

for (const [id, { file, proclamation }] of proclamations) {
  for (const culture of proclamation.cultures ?? []) {
    if (!cultures.has(culture)) errors.push(`${file}: ${id} is proclaimed by the generals of unknown culture ${culture}`);
  }
}

for (const [id, { file, wrestler }] of wrestlers) {
  for (const culture of wrestler.cultures ?? []) {
    if (!cultures.has(culture)) errors.push(`${file}: ${id} wrestles in the towns of unknown culture ${culture}`);
  }
}

for (const [id, { file, fowl }] of fowls) {
  for (const culture of fowl.cultures ?? []) {
    if (!cultures.has(culture)) errors.push(`${file}: ${id} is sold in the markets of unknown culture ${culture}`);
  }
}

for (const [id, { file, dojo }] of dojos) {
  if (dojo.curriculum && !life.skill.has(dojo.curriculum.skill)) {
    errors.push(`${file}: training hall ${id} teaches unknown skill ${dojo.curriculum.skill}`);
  }
  for (const culture of dojo.cultures ?? []) {
    if (!cultures.has(culture)) errors.push(`${file}: training hall ${id} stands in unknown culture ${culture}`);
  }
}

// Quarries are hunted by cultures that exist.
for (const [id, { file, quarry }] of quarries) {
  for (const culture of quarry.cultures ?? []) {
    if (!cultures.has(culture)) errors.push(`${file}: quarry ${id} is hunted in unknown culture ${culture}`);
  }
}

// Fortunes are read by the tellers of cultures that exist.
for (const [id, { file, omen }] of omens) {
  for (const culture of omen.cultures ?? []) {
    if (!cultures.has(culture)) errors.push(`${file}: fortune ${id} is read in unknown culture ${culture}`);
  }
}

// Horse lines are sold at the fairs of cultures that exist.
for (const [id, { file, breed }] of breeds) {
  for (const culture of breed.cultures ?? []) {
    if (!cultures.has(culture)) errors.push(`${file}: horse line ${id} is sold in unknown culture ${culture}`);
  }
}

// Wanted notices are posted by cultures that exist.
for (const [id, { file, notice }] of wanted) {
  for (const culture of notice.cultures ?? []) {
    if (!cultures.has(culture)) errors.push(`${file}: wanted notice ${id} is posted by unknown culture ${culture}`);
  }
}

// Card players sit in the lands of cultures that exist.
for (const [id, { file, rival }] of rivals) {
  for (const culture of rival.cultures ?? []) {
    if (!cultures.has(culture)) errors.push(`${file}: card player ${id} sits in unknown culture ${culture}`);
  }
}

// Companion stories belong to backgrounds that exist.
for (const [id, { file, story }] of stories) {
  for (const background of story.backgrounds ?? []) {
    if (!backgrounds.has(background)) errors.push(`${file}: story ${id} belongs to unknown background ${background}`);
  }
  if (story.follows !== undefined) {
    if (story.follows === id || !stories.has(story.follows)) errors.push(`${file}: story ${id} follows unknown story ${story.follows}`);
    const first = stories.get(story.follows)?.story;
    const own = JSON.stringify([...(story.backgrounds ?? [])].sort());
    if (first && JSON.stringify([...(first.backgrounds ?? [])].sort()) !== own) errors.push(`${file}: story ${id} must keep the backgrounds of the chapter it follows`);
  }
}

// Feasts are thrown by cultures that exist.
for (const [id, { file, feast }] of feasts) {
  for (const culture of feast.cultures ?? []) {
    if (!cultures.has(culture)) errors.push(`${file}: feast ${id} is thrown by unknown culture ${culture}`);
  }
}

// Festivals fall on a day some calendar has and are kept by cultures that exist.
for (const [id, { file, festival }] of festivals) {
  for (const culture of festival.cultures ?? []) {
    if (!cultures.has(culture)) errors.push(`${file}: festival ${id} is kept by unknown culture ${culture}`);
  }
  if (festival.observance) {
    const local = festival.observance;
    const site = regions.get(local.region)?.region;
    const outcome = story.saga.get(local.outcome)?.entry;
    if (local.route) {
      const to = regions.get(local.route.to)?.region;
      const markedLink = site && to && to.id !== site.id && to.kind !== "sea"
        && (site.neighbours?.some(link => link.region === to.id)
          || site.seasonalLinks?.some(link => link.region === to.id && link.season === festival.season)
          || to.seasonalLinks?.some(link => link.region === site.id && link.season === festival.season));
      if (!markedLink) errors.push(file + ": an observance's route markings need a land link open in its season");
    }
    if (!site || site.kind === "sea" || !outcome?.annalsEcho || festival.contest || festival.cultures?.length
        || (local.currentAge && outcome.scope !== "hero")) {
      errors.push(`${file}: festival ${id} needs a land region and a witnessed outcome for its local observance`);
    }
  }
  const day = festival.day ?? 1;
  const fits = [...calendars.values()].some(({ calendar }) => (calendar.seasons ?? []).some((season) => season.id === festival.season && day <= season.days));
  if (calendars.size > 0 && !fits) errors.push(`${file}: festival ${id} falls on day ${day} of ${festival.season}, which no calendar has`);
}

// Cross-references: units point at existing cultures or peoples and cultures list existing units.
for (const [id, { file, unit }] of units) {
  // A unit only shoots when it carries ammunition; without it a long range turns into a melee reach across the field.
  const ranged = (unit.tags ?? []).includes("ranged");
  const ammo = unit.stats?.ammo ?? 0;
  if (ranged && ammo <= 0) errors.push(`${file}: ranged unit ${id} has no ammo, so it would fight in melee at its range`);
  if (!ranged && ammo > 0) errors.push(`${file}: unit ${id} carries ammo but is not tagged ranged`);
  if (!cultures.has(unit.culture) && !peoples.has(unit.culture)) errors.push(`${file}: unit ${id} references unknown culture or people ${unit.culture}`);
}

// Peoples: bands are units of that people carrying its trait, standing names real cultures.
for (const [id, { file, people }] of peoples) {
  for (const band of people.bands) {
    const entry = units.get(band.unit);
    if (!entry) errors.push(`${file}: people ${id} lists unknown unit ${band.unit}`);
    else if (entry.unit.culture !== id) errors.push(`${file}: unit ${band.unit} belongs to another culture or people`);
    else if (!(entry.unit.tags ?? []).includes(people.trait)) errors.push(`${file}: unit ${band.unit} lacks the people's trait ${people.trait}`);
  }
  for (const cultureId of Object.keys(people.standing ?? {})) {
    if (!cultures.has(cultureId)) errors.push(`${file}: people ${id} names unknown culture ${cultureId} in standing`);
  }
}
for (const [id, { file, culture }] of cultures) {
  // English spellings of name parts, when given, line up one to one with the Korean parts.
  for (const [rule, value] of Object.entries(culture.nameRules ?? {})) {
    if (!value || typeof value !== "object") continue;
    if (value.partsEn && value.partsEn.length !== value.parts.length) errors.push(`${file}: culture ${id} nameRules.${rule}.partsEn has ${value.partsEn.length} entries for ${value.parts.length} parts`);
    if (value.suffixesEn && value.suffixesEn.length !== (value.suffixes ?? []).length) errors.push(`${file}: culture ${id} nameRules.${rule}.suffixesEn has ${value.suffixesEn.length} entries for ${(value.suffixes ?? []).length} suffixes`);
  }
  for (const unitId of culture.units) {
    if (!units.has(unitId)) errors.push(`${file}: culture ${id} lists unknown unit ${unitId}`);
    else if (units.get(unitId).unit.culture !== id) errors.push(`${file}: unit ${unitId} belongs to another culture`);
  }
}

// Regions: the culture exists, every link points at a region that links back the same way, and nothing links to itself.
for (const [id, { file, region }] of regions) {
  if (!cultures.has(region.culture)) errors.push(`${file}: region ${id} references unknown culture ${region.culture}`);
  const sea = region.kind === "sea";
  if (region.continent && !continents.has(region.continent)) errors.push(`${file}: region ${id} lies on unknown continent ${region.continent}`);
  for (const goodId of region.goods ?? []) {
    if (!goods.has(goodId)) errors.push(`${file}: region ${id} produces unknown good ${goodId}`);
  }
  if (sea && (region.capital || region.port || (region.goods ?? []).length || (region.peoples ?? []).length)) {
    errors.push(`${file}: sea region ${id} has a capital, harbour, goods or villages`);
  }
  if (!sea && ((region.closed ?? []).length || region.opensDay)) errors.push(`${file}: land region ${id} cannot close with the seasons or open late`);
  for (const peopleId of region.peoples ?? []) {
    if (!peoples.has(peopleId)) errors.push(`${file}: region ${id} names unknown people ${peopleId}`);
  }
  const seasonal = new Set();
  for (const link of region.seasonalLinks ?? []) {
    const other = regions.get(link.region)?.region;
    if (!other || other.kind === "sea" || sea || link.region === id || seasonal.has(link.region)
        || region.neighbours.some((edge) => edge.region === link.region)
        || (other.seasonalLinks ?? []).some((edge) => edge.region === id)) {
      errors.push(`${file}: invalid or repeated seasonal crossing ${id} - ${link.region}`);
    }
    seasonal.add(link.region);
  }
  const seen = new Set();
  for (const link of region.neighbours) {
    if (link.region === id) errors.push(`${file}: region ${id} links to itself`);
    if (seen.has(link.region)) errors.push(`${file}: region ${id} links to ${link.region} twice`);
    seen.add(link.region);
    const other = regions.get(link.region);
    if (!other) {
      errors.push(`${file}: region ${id} links to unknown region ${link.region}`);
      continue;
    }
    const back = other.region.neighbours.find((l) => l.region === id);
    if (!back) errors.push(`${file}: region ${id} links to ${link.region}, which does not link back`);
    else if (Boolean(back.road) !== Boolean(link.road)) errors.push(`${file}: link ${id} - ${link.region} disagrees about the road`);
    const otherSea = other.region.kind === "sea";
    if (sea !== otherSea && !(sea ? other.region.port : region.port)) errors.push(`${file}: link ${id} - ${link.region} joins land and sea without a harbour`);
    if ((sea || otherSea) && link.road) errors.push(`${file}: sea lane ${id} - ${link.region} cannot be a road`);
  }
}

// Scenarios: every listed region and culture exists, nothing is listed twice, and each faction has a capital in play.
for (const [id, { file, scenario }] of scenarios) {
  for (const continentId of scenario.continents ?? []) {
    if (!continents.has(continentId)) errors.push(`${file}: scenario ${id} names unknown continent ${continentId}`);
  }
  const inPlay = scenario.regions
    ?? (scenario.continents ? [...regions.keys()].filter((r) => scenario.continents.includes(regions.get(r).region.continent)) : [...regions.keys()]);
  const seen = new Set();
  for (const regionId of inPlay) {
    if (seen.has(regionId)) errors.push(`${file}: scenario ${id} lists region ${regionId} twice`);
    seen.add(regionId);
    if (!regions.has(regionId)) errors.push(`${file}: scenario ${id} lists unknown region ${regionId}`);
  }
  const factions = scenario.factions ?? [];
  for (const cultureId of factions) {
    if (!cultures.has(cultureId)) errors.push(`${file}: scenario ${id} lists unknown culture ${cultureId}`);
    else if (!inPlay.some((r) => regions.has(r) && regions.get(r).region.capital && regions.get(r).region.culture === cultureId)) {
      errors.push(`${file}: scenario ${id} fields ${cultureId}, which holds no capital among its regions`);
    }
  }
  if (new Set(factions).size !== factions.length) errors.push(`${file}: scenario ${id} lists a culture twice`);
  const opening = scenario.openingRegency;
  if (opening && (!cultures.has(opening.culture) || (factions.length && !factions.includes(opening.culture))
      || !inPlay.some(r => regions.get(r)?.region.capital && regions.get(r).region.culture === opening.culture)
      || ![...story.era.values()].some(({ entry }) => entry.year === opening.year)
      || opening.heir.age >= 16 || opening.regent.age < 16)) {
    errors.push(`${file}: scenario ${id} needs a known year, native court, minor heir and adult regent for its opening regency`);
  }
  if (scenario.calendar && !calendars.has(scenario.calendar)) errors.push(`${file}: scenario ${id} names unknown calendar ${scenario.calendar}`);
  if (scenario.season) {
    const calendarId = scenario.calendar ?? [...calendars.keys()].sort()[0];
    const calendar = calendarId ? calendars.get(calendarId) : undefined;
    if (!calendar || !calendar.calendar.seasons.some((s) => s.id === scenario.season)) {
      errors.push(`${file}: scenario ${id} opens in season '${scenario.season}', which its calendar does not have`);
    }
  }
}

// Story: lore, beats and prologues name things that exist; a beat waits only for beats it can see; story quests lead
// to a place; every prologue scene is painted (when the client's story pictures sit beside the content root).
{
  const ids = (list, map, file, what) => { for (const id of list ?? []) known(map, id, file, what); };
  for (const [id, { file, entry }] of story.lore) {
    for (const family of entry.faithFamilies ?? []) {
      if (!realm.faithfamily.has(family)) errors.push(`${file}: ${id} is told by unknown faith family ${family}`);
    }
    if (entry.accountOf) {
      const told = story.lore.get(entry.accountOf);
      if (!told || entry.accountOf === id) errors.push(`${file}: ${id} is an account of unknown lore ${entry.accountOf}`);
      else if (told.entry.accountOf) errors.push(`${file}: ${id} is an account of ${entry.accountOf}, which is itself an account`);
    }
    ids(entry.cultures, cultures, file, "culture");
    ids(entry.regions, regions, file, "region");
    known(peoples, entry.people, file, "people");
  }
  const inSet = new Set();
  for (const [id, { file, entry }] of story.book) {
    ids(entry.teaches, story.lore, file, "lore");
    ids(entry.reveals, explore.sitekind, file, "site kind");
    ids(entry.readAt, town.structure, file, "structure");
    ids(entry.soldAt, town.structure, file, "structure");
    if (entry.afterHeroStory !== undefined && story.saga.get(entry.afterHeroStory)?.entry.scope !== "hero") {
      errors.push(`${file}: ${id} requires unknown or non-personal story ${entry.afterHeroStory}`);
    }
    const copies = new Set();
    for (const copy of entry.archiveCopies ?? []) {
      known(regions, copy.region, file, "region");
      known(town.structure, copy.structure, file, "structure");
      const location = copy.region + "/" + copy.structure;
      if (copies.has(location)) errors.push(file + ": " + id + " lists an archive copy twice");
      copies.add(location);
    }
    ids(entry.cultures, cultures, file, "culture");
    if ((entry.readAt ?? []).length + (entry.archiveCopies ?? []).length + (entry.soldAt ?? []).length + (entry.foundIn ?? []).length === 0) errors.push(`${file}: ${id} is kept nowhere`);
  }
  for (const [id, { file, entry }] of story.bookset) {
    ids(entry.books, story.book, file, "book");
    for (const book of entry.books) {
      if (inSet.has(book)) errors.push(`${file}: ${id} names ${book}, already in another set`);
      inSet.add(book);
    }
    if (entry.skill && !life.skill.has(entry.skill)) errors.push(`${file}: ${id} wakes unknown skill ${entry.skill}`);
  }
  const usedStoryActivities = new Set();
  for (const [id, { file, entry }] of story.saga) {
    const when = entry.when ?? {};
    ids(entry.cultures, cultures, file, "culture");
    ids(when.holds, regions, file, "region");
    ids(when.reach, regions, file, "region");
    ids(when.mapRegions, regions, file, "region");
    ids(when.knowsAny, story.lore, file, "lore");
    ids(when.knowsAll, story.lore, file, "lore");
    ids(when.knowsNone, story.lore, file, "lore");

    ids(entry.lore, story.lore, file, "lore");
    known(peoples, when.people, file, "people");
    known(dojos, when.hallWon, file, "dojo");
    known(dojos, when.hallLost, file, "dojo");
    known(life.hardship, when.hardship, file, "hardship");
    if (when.deliveredReliefFor !== undefined) {
      const crisis = life.hardship.get(when.deliveredReliefFor)?.entry;
      const recipient = regions.get(when.reach?.[0])?.region;
      const assignment = story.saga.get(when.chose?.[0]?.beat)?.entry;
      if (entry.scope !== "hero" || !when.atRest || when.reach?.length !== 1 || !recipient?.city || recipient.kind === "sea"
          || when.chose?.length !== 1 || assignment?.scope !== "hero"
          || !crisis || crisis.boon || crisis.delivery?.available === false || when.hardship !== undefined
          || when.tideSurvey !== undefined || when.escortedReliefFrom !== undefined || (when.fallen ?? 0) > 0
          || entry.promisedVisit || entry.startsHardship !== undefined) {
        errors.push(`${file}: a public relief delivery scene needs a prior hero choice and the town receiving the supplies`);
      }
    }
    if (entry.revealLandmark) {
      const landmark = explore.landmark.get(entry.revealLandmark)?.entry;
      if (entry.scope !== "hero" || !when.atRest || when.reach?.length !== 1 || landmark?.region !== when.reach[0]) {
        errors.push(file + ": a saga guide needs a hero at the landmark's location");
      }
    }
    known(regions, entry.questRegion, file, "region");
    if (entry.quest) {
      const q = quests.get(entry.quest);
      if (!q) errors.push(`${file}: names unknown quest ${entry.quest}`);
      else if (q.quest.kind === "introduce") errors.push(`${file}: story quest ${entry.quest} must lead to a place, not seek a person`);
    }
    errors.push(...sagaPrerequisiteErrors(id, file, entry, story.saga));
    if (entry.fame && (entry.scope ?? "world") !== "hero") errors.push(`${file}: only a hero beat gives renown (${id})`);
    known(story.chain, entry.chain, file, "chain");
    const scope = entry.scope ?? "world";
    if (when.season !== undefined && ![...calendars.values()].some(({ calendar }) =>
        calendar.seasons.some(season => season.id === when.season))) {
      errors.push(file + ": " + id + " waits for an unknown season '" + when.season + "'");
    }
    for (const delay of when.afterDays ?? []) {
      if (delay.sameRegion && (scope !== "hero" || !when.atRest || story.saga.get(delay.beat)?.entry.scope !== "hero")) {
        errors.push(file + ": " + id + " needs two hero beats and a hero at rest for a same-region delay");
      }
    }
    if (when.marketHomecomingAfter) {
      const opening = story.saga.get(when.marketHomecomingAfter)?.entry;
      if (scope !== "hero" || !when.atRest || when.reach?.length !== 1 || !regions.get(when.reach[0])?.region.city
          || opening?.scope !== "hero" || opening.when?.reach?.length !== 1 || opening.when.reach[0] !== when.reach[0]
          || when.marketHomecomingAfter === id || when.subjectFrom || when.fallen > 0 || when.tideSurvey || when.escortedReliefFrom) {
        errors.push(`${file}: a market homecoming needs a hero at rest at the same market as its earlier scene`);
      }
    }
    if (when.crossTraditionPilgrimage && (scope !== "hero" || !when.atRest || when.fallen > 0 || when.subjectFrom
        || when.marketHomecomingAfter || when.pilgrimAccount || when.inheritedReliefLesson || when.tideSurvey
        || when.escortedReliefFrom || when.deliveredReliefFor || when.performedActivity || entry.promisedVisit)) {
      errors.push(`${file}: a cross-tradition pilgrimage scene needs the hero to complete their own rite with no other trigger`);
    }
    if (when.guestShrinePilgrimage?.length) {
      const badShrine = when.guestShrinePilgrimage.some(id => {
        const shrine = story.saga.get(id)?.entry;
        const sites = shrine?.scope === "court" ? shrine.when?.holds : shrine?.when?.reach;
        return !shrine?.annalsEcho?.guestShrineFaiths?.length || sites?.length !== 1
          || (when.reach?.length && !when.reach.includes(sites[0]));
      });
      if (scope !== "hero" || !when.atRest || when.fallen > 0 || entry.promisedVisit || when.subjectFrom
          || when.marketHomecomingAfter || when.mournedBattleDead || when.freedCaptiveReunion || when.pilgrimAccount
          || when.inheritedReliefLesson || when.inheritedChildhoodReturn || when.crossTraditionPilgrimage || when.tideSurvey
          || when.escortedReliefFrom || when.deliveredReliefFor || when.performedActivity || when.localFestival
          || when.missedLocalFestival || badShrine) {
        errors.push(file + ": a guest shrine scene needs a rite at one of its chartered sites and no other action trigger");
      }
    }
    if (when.pilgrimAccount && (scope !== "hero" || !when.atRest || when.fallen > 0 || when.subjectFrom
        || when.marketHomecomingAfter || when.tideSurvey || when.escortedReliefFrom || when.deliveredReliefFor
        || when.performedActivity || entry.promisedVisit)) {
      errors.push(`${file}: a pilgrim account needs a hero listening in person and no other trigger`);
    }
    if ((when.mournedBattleDead || when.freedCaptiveReunion) && (scope !== "hero" || !when.atRest || when.fallen > 0 || when.subjectFrom
        || (when.mournedBattleDead && when.freedCaptiveReunion)
        || when.marketHomecomingAfter || when.inheritedReliefLesson || when.pilgrimAccount || when.crossTraditionPilgrimage
        || when.tideSurvey || when.escortedReliefFrom || when.deliveredReliefFor || when.performedActivity || entry.promisedVisit)) {
      errors.push(`${file}: battle mourning or a prisoner reunion needs a hero at rest and no other subject or action trigger`);
    }
    if (when.inheritedReliefLesson && (scope !== "hero" || !when.atRest || when.subjectFrom
        || when.marketHomecomingAfter || when.pilgrimAccount || when.tideSurvey || when.escortedReliefFrom
        || when.deliveredReliefFor || when.performedActivity || entry.promisedVisit)) {
      errors.push(`${file}: an inherited relief lesson needs a hero at rest with no other subject or action trigger`);
    }
    const childhoodReturn = when.inheritedChildhoodReturn;
    if (childhoodReturn && (!isInheritedChildhoodExample(childhoodReturn.example)
        || !["hearThem", "giveResponsibility"].includes(childhoodReturn.response) || scope !== "hero" || !when.atRest
        || when.fallen > 0 || when.inheritedReliefLesson || when.subjectFrom || when.marketHomecomingAfter
        || when.mournedBattleDead || when.freedCaptiveReunion || when.pilgrimAccount || when.crossTraditionPilgrimage
        || when.tideSurvey || when.escortedReliefFrom || when.deliveredReliefFor || when.performedActivity || entry.promisedVisit)) {
      errors.push(`${file}: an inherited childhood return needs a resolved lesson, a hero at rest and no other subject or action trigger`);
    }
    if (when.localHouseHead && (scope !== "hero" || !when.atRest || when.reach?.length !== 1
        || !regions.get(when.reach[0])?.region.city || when.subjectFrom || when.marketHomecomingAfter
        || when.pilgrimAccount || when.mournedBattleDead || when.freedCaptiveReunion || when.inheritedChildhoodReturn
        || when.inheritedReliefLesson || when.crossTraditionPilgrimage
        || when.performedActivity || when.guestShrinePilgrimage?.length || when.tideSurvey
        || when.escortedReliefFrom || when.deliveredReliefFor)) {
      errors.push(file + ": a local house head needs a hero meeting in one town without another subject or action trigger");
    }
    if (when.localWitness && (scope !== "hero" || !when.atRest || when.reach?.length !== 1
        || !regions.get(when.reach[0])?.region.city || when.localHouseHead || when.subjectFrom || when.marketHomecomingAfter
        || when.pilgrimAccount || when.mournedBattleDead || when.freedCaptiveReunion || when.inheritedChildhoodReturn
        || when.inheritedReliefLesson || when.sharedDefeatWithSwornKin || when.crossTraditionPilgrimage
        || when.performedActivity || when.guestShrinePilgrimage?.length || when.tideSurvey || when.escortedReliefFrom
        || when.deliveredReliefFor || when.deliveredStoryQuest || when.wrestlingWon !== undefined)) {
      errors.push(file + ": a local witness needs one town and no competing subject or action trigger");
    }
    if (entry.options?.some(option => option.joinSubjectHouse)
        && (!when.localHouseHead || entry.options[entry.ai ?? 0]?.joinSubjectHouse)) {
      errors.push(file + ": joining a house needs a meeting with its head and a default that does not join");
    }
    if (when.sharedDefeatWithSwornKin
        && (scope !== "hero" || !when.atRest || entry.promisedVisit || when.subjectFrom || when.localHouseHead
            || when.pilgrimAccount || when.marketHomecomingAfter || when.inheritedReliefLesson || when.inheritedChildhoodReturn
            || when.mournedBattleDead || when.freedCaptiveReunion || when.tideSurvey || when.performedActivity
            || when.deliveredReliefFor || when.escortedReliefFrom || when.guestShrinePilgrimage?.length
            || when.crossTraditionPilgrimage || when.localFestival || when.missedLocalFestival)) {
      errors.push(`${file}: a shared defeat needs a hero meeting sworn kin at rest with no competing subject or action trigger`);
    }
    if (when.subjectHere && !when.subjectFrom) {
      errors.push(`${file}: requiring the subject's presence needs an earlier scene that names them`);
    }
    const subjectSource = story.saga.get(when.subjectFrom)?.entry.when;
    if (when.subjectFrom && (scope !== "hero" || !when.atRest || when.chose?.length !== 1
        || when.chose[0].beat !== when.subjectFrom || when.fallen > 0 || when.tideSurvey || when.escortedReliefFrom
        || !(subjectSource?.marketHomecomingAfter || subjectSource?.pilgrimAccount || subjectSource?.mournedBattleDead || subjectSource?.freedCaptiveReunion || subjectSource?.inheritedChildhoodReturn || subjectSource?.localHouseHead || subjectSource?.localWitness || subjectSource?.sharedDefeatWithSwornKin))) {
      errors.push(`${file}: a returning saga subject needs a choice at the scene that first named that person`);
    }
    const returnsToEarlierRegion = !when.reach?.length && when.afterDays?.length === 1
        && when.afterDays[0].sameRegion && when.chose?.length === 1 && when.afterDays[0].beat === when.chose[0].beat;
    const returnsToWorkshop = when.performedActivity && !when.reach?.length && when.after?.length === 1
        && when.afterDays?.length === 1 && when.afterDays[0].sameRegion && when.afterDays[0].beat === when.after[0];
    if (entry.witnessFirstImpression && !when.localWitness) {
      errors.push(file + ": a first impression needs a local witness");
    }
    if (entry.subjectGreeting && (!when.subjectFrom || entry.options?.length
        || (!returnsToEarlierRegion && (when.reach?.length !== 1 || !regions.get(when.reach[0])?.region.city)))) {
      errors.push(`${file}: a subject greeting needs a named outcome in one town`);
    }
    if (entry.subjectGreetingTone && !entry.subjectGreeting) {
      errors.push(`${file}: a subject greeting tone needs a default greeting`);
    }
    if (when.closedSeasonalCrossingTo !== undefined) {
      const bank = regions.get(when.reach?.[0])?.region;
      const other = regions.get(when.closedSeasonalCrossingTo)?.region;
      if (scope !== "hero" || !when.atRest || when.reach?.length !== 1 || !bank || !other
          || (!bank.seasonalLinks?.some(link => link.region === other.id)
              && !other.seasonalLinks?.some(link => link.region === bank.id))) {
        errors.push(file + ": " + id + " needs a hero at rest beside a defined seasonal crossing");
      }
    }
    if (when.departAtNight && (!when.arriveFrom || when.arriveViaSea)) {
      errors.push(`${file}: a night departure needs a promised land route`);
    }
    if (when.arriveViaSea !== undefined && when.arriveFrom === undefined) {
      errors.push(`${file}: a promised sea visit needs a departure port`);
    }
    if (when.arriveFrom !== undefined) {
      const delay = when.afterDays?.[0];
      const choice = when.chose?.[0];
      const departure = story.saga.get(delay?.beat)?.entry;
      const from = regions.get(when.arriveFrom)?.region;
      const to = regions.get(when.reach?.[0])?.region;
      if (!entry.promisedVisit || scope !== "hero" || !when.atRest || when.reach?.length !== 1
          || (when.chose?.length ?? 0) > 1 || when.afterDays?.length !== 1 || !(delay?.days >= 1)
          || delay.sameRegion || (choice && delay.beat !== choice.beat) || departure?.scope !== "hero"
          || departure.when?.reach?.length !== 1 || departure.when.reach[0] !== when.arriveFrom
          || !from || from.kind === "sea" || !to || to.kind === "sea") {
        errors.push(`${file}: a promised route needs a hero scene at its origin, a destination, and a departure date`);
      } else if (when.arriveViaSea !== undefined) {
        const sea = regions.get(when.arriveViaSea)?.region;
        if (from.id === to.id || !from.port || !to.port || sea?.kind !== "sea"
            || !from.neighbours?.some(link => link.region === sea.id)
            || !sea.neighbours?.some(link => link.region === to.id)) {
          errors.push(`${file}: a promised sea route needs two ports joined by the named sea`);
        }
      } else if (!from.neighbours?.some(link => link.region === to.id)
          && !from.seasonalLinks?.some(link => link.region === to.id)
          && !to.seasonalLinks?.some(link => link.region === from.id)) {
        errors.push(`${file}: a promised road visit needs a direct land route`);
      }
    }
    if (when.wrestlingWon !== undefined) {
      const ring = regions.get(when.reach?.[0])?.region;
      const accepted = when.chose?.[0];
      const visitConditions = new Set(["reach", "atRest", "after", "chose", "wrestlingWon"]);
      if (scope !== "hero" || !entry.promisedVisit || !when.atRest || when.reach?.length !== 1 || !ring?.city
          || ring.kind === "sea" || when.after?.length !== 1 || when.chose?.length !== 1 || accepted?.beat !== when.after[0]
          || Object.keys(when).some(key => !visitConditions.has(key))) {
        errors.push(`${file}: a story wrestling result needs an accepted hero invitation and a single town`);
      }
    } else if (entry.promisedVisit && when.localFestival) {
      const source = story.saga.get(when.after?.[0])?.entry;
      const observance = festivals.get(when.localFestival)?.festival.observance;
      const visitConditions = new Set(["reach", "atRest", "after", "localFestival"]);
      if (scope !== "hero" || source?.scope !== "hero" || !when.atRest || when.reach?.length !== 1
          || when.after?.length !== 1 || observance?.region !== when.reach[0]
          || Object.keys(when).some(key => !visitConditions.has(key))) {
        errors.push(`${file}: a promised observance visit needs a prior hero scene and the observance's location`);
      }
    } else if (entry.promisedVisit && when.tideSurvey) {
      const source = story.saga.get(when.after?.[0])?.entry;
      const visitConditions = new Set(["reach", "atRest", "after", "tideSurvey"]);
      if (source?.scope !== "hero" || Object.keys(when).some(key => !visitConditions.has(key))) {
        errors.push(`${file}: a promised tide survey needs a prior hero scene and only the destination and tide gates`);
      }
    } else if (entry.promisedVisit && when.performedActivity !== undefined) {
      const invitation = story.saga.get(when.after?.[0])?.entry;
      const work = life.activity.get(when.performedActivity)?.entry;
      const visitConditions = promisedStoryActivityKeys(when, returnsToWorkshop);
      if (scope !== "hero" || !when.atRest || (when.reach?.length !== 1 && !returnsToWorkshop) || when.after?.length !== 1
          || invitation?.scope !== "hero" || !work?.story
          || (when.chose?.length && (when.chose.length !== 1 || when.chose[0].beat !== when.after[0]))
          || Object.keys(when).some(key => !visitConditions.has(key))) {
        errors.push(`${file}: a promised story activity needs a prior hero scene, one region, and a story activity`);
      }
    } else if (entry.promisedVisit && when.visitedLandmarks?.length) {
      const source = story.saga.get(when.after?.[0])?.entry;
      const landmark = explore.landmark.get(when.visitedLandmarks[0])?.entry;
      const visitConditions = new Set(["reach", "atRest", "after", "visitedLandmarks"]);
      if (scope !== "hero" || source?.scope !== "hero" || !when.atRest || when.reach?.length !== 1
          || when.after?.length !== 1 || when.visitedLandmarks.length !== 1 || landmark?.region !== when.reach[0]
          || Object.keys(when).some(key => !visitConditions.has(key))) {
        errors.push(`${file}: a promised landmark visit needs one prior hero scene and the landmark's location`);
      }
    } else if (entry.promisedVisit && when.choseAny?.length) {
      const visitConditions = new Set(["reach", "atRest", "season", "mapRegions", "choseAny", "localWitness"]);
      if (scope !== "hero" || !when.atRest || when.reach?.length !== 1
          || when.choseAny.some(({ beat, option }) => {
            const source = story.saga.get(beat)?.entry;
            return source?.scope !== "hero" || !source?.options?.[option];
          }) || Object.keys(when).some(key => !visitConditions.has(key))) {
        errors.push(`${file}: this promised visit needs a destination and answers to earlier hero invitations`);
      }
    } else if (entry.promisedVisit && when.afterAny?.length) {
      const visitConditions = promisedInvitationVisitKeys();
      if (scope !== "hero" || !when.atRest || when.reach?.length !== 1
          || when.afterAny.some(beat => story.saga.get(beat)?.entry.scope !== "hero")
          || Object.keys(when).some(key => !visitConditions.has(key))) {
        errors.push(`${file}: a promised visit needs a destination and earlier hero invitations`);
      }
    } else if (entry.promisedVisit && when.arriveFrom && !(when.chose?.length)) {
      const visitConditions = new Set(["reach", "atRest", "afterDays", "arriveFrom", "arriveViaSea", "departAtNight"]);
      if (Object.keys(when).some(key => !visitConditions.has(key))) {
        errors.push(file + ": a promised route from a witnessed scene needs only a departure and destination");
      }
    } else if (entry.promisedVisit) {
      const delay = when.afterDays?.[0];
      const choice = when.chose?.[0];
      const source = story.saga.get(choice?.beat)?.entry;
      const visitConditions = new Set(["reach", "atRest", "afterDays", "chose", "subjectFrom", "subjectHere", "localHouseHead"]);
      if (when.season !== undefined) {
        visitConditions.add("season");
        visitConditions.add("after");
      } else {
        visitConditions.add("arriveFrom");
        visitConditions.add("arriveViaSea");
        visitConditions.add("departAtNight");
      }
      if (scope !== "hero" || source?.scope !== "hero" || !when.atRest
          || (returnsToEarlierRegion ? when.arriveFrom || when.season : when.reach?.length !== 1 || delay?.sameRegion)
          || when.afterDays?.length !== 1 || when.chose?.length !== 1
          || choice?.beat !== delay?.beat || Object.keys(when).some(key => !visitConditions.has(key))) {
        errors.push(`${file}: a promised visit needs one hero choice, a delay from that choice's beat, and one destination`);
      }
    }
    if (when.deliveredStoryQuest !== undefined) {
      const delivery = quests.get(when.deliveredStoryQuest)?.quest;
      const pilgrimReferral = pilgrimReferrals.has(when.deliveredStoryQuest);
      const destinations = when.reach?.length ?? 0;
      if (scope !== "hero" || !when.atRest || destinations > 1 || (!pilgrimReferral && destinations !== 1)
          || !delivery || (!delivery.story && !pilgrimReferral) || (delivery.kind ?? "courier") !== "courier"
          || entry.promisedVisit || when.performedActivity || when.deliveredReliefFor || when.tideSurvey
          || when.escortedReliefFrom || when.guestShrinePilgrimage?.length || when.crossTraditionPilgrimage
          || when.localFestival || when.missedLocalFestival || when.pilgrimAccount) {
        errors.push(`${file}: a delivered story quest needs a hero at the destination of a story courier or pilgrim referral with no other action trigger`);
      }
    }
    if (when.performedActivity !== undefined) {
      if (usedStoryActivities.has(when.performedActivity)) {
        errors.push(`${file}: a story activity can complete only one saga scene`);
      }
      usedStoryActivities.add(when.performedActivity);
      const invitation = story.saga.get(when.after?.[0])?.entry;
      const work = life.activity.get(when.performedActivity)?.entry;
      if (scope !== "hero" || !when.atRest || (when.reach?.length !== 1 && !returnsToWorkshop) || when.after?.length !== 1
          || invitation?.scope !== "hero" || !work?.story || (when.fallen ?? 0) > 0
          || when.tideSurvey !== undefined || when.escortedReliefFrom !== undefined || when.deliveredReliefFor !== undefined
          || when.localFestival !== undefined || entry.startsHardship !== undefined) {
        errors.push(`${file}: a story activity scene needs a prior hero scene, one region, and a story activity`);
      }
    }
    ids(when.visitedLandmarks, explore.landmark, file, "landmark");
    if (when.visitedLandmarks?.length && scope !== "hero") errors.push(`${file}: a landmark visit requires a hero beat`);
    if (when.localFestival && (scope !== "hero" || !festivals.get(when.localFestival)?.festival.observance)) {
      errors.push(`${file}: localFestival requires a hero and a local observance`);
    }
    if (when.tideSurvey !== undefined) {
      const shore = regions.get(when.reach?.[0])?.region;
      if (scope !== "hero" || !when.atRest || when.reach?.length !== 1 || when.after?.length !== 1
          || (when.fallen ?? 0) > 0 || !shore?.port || shore.kind === "sea" || entry.options?.length || entry.startsHardship) {
        errors.push(`${file}: a tide survey needs a preceding scene and an unoccupied hero at a port`);
      }
    }
    for (const id of [when.wartimeFoodFrom, when.escortedReliefFrom].filter(Boolean)) {
      const sender = regions.get(id)?.region;
      const receiver = regions.get(when.reach?.[0])?.region;
      if (scope !== "hero" || !when.atRest || when.reach?.length !== 1 || !sender?.city || !receiver?.city
          || sender.kind === "sea" || receiver.kind === "sea" || !sender.neighbours?.some(link => link.region === receiver.id)) {
        errors.push(`${file}: frontier relief requires a hero at rest and a direct land route between two markets`);
      }
    }
    if (when.escortedReliefFrom && (when.tideSurvey !== undefined || (when.fallen ?? 0) > 0)) {
      errors.push(`${file}: escorted relief cannot be a tide survey or depend on fallen courts`);
    }
    if (when.roadMealShortage && (scope !== "hero" || !when.atRest)) {
      errors.push(file + ": " + id + " needs a hero at rest for a road kitchen shortage");
    }
    if (when.shortageAtRoadKitchen?.length && (scope !== "hero" || !when.atRest || when.roadMealShortage
        || when.shortageAtRoadKitchen.some(kitchen => !story.saga.get(kitchen)?.entry.opensRoadKitchen))) {
      errors.push(`${file}: a current kitchen shortage needs a hero at rest and witnessed road kitchen outcomes`);
    }
    if (when.missedLocalFestival) {
      const festival = festivals.get(when.missedLocalFestival)?.festival;
      if (scope !== "hero" || !when.atRest || when.localFestival || !festival?.observance
          || (festival.cost ?? 20) <= 0) {
        errors.push(file + ": " + id + " needs a hero at rest and a funded local observance");
      }
    }
    if (when.observanceNotice) {
      const local = festivals.get(when.observanceNotice)?.festival.observance;
      if (scope !== "hero" || !when.atRest || when.reach?.length !== 1 || when.readInscription
          || !local?.currentAge || local.region !== when.reach[0]) {
        errors.push(`${file}: an observance notice needs a hero at rest in the town of a current-age observance`);
      }
    }
    if (when.readInscription && (scope !== "hero" || !story.saga.get(when.readInscription)?.entry.annalsEcho)) {
      errors.push(`${file}: readInscription requires a hero and an inscribed outcome: ${when.readInscription}`);
    }
    if (when.visitMemorial?.length && (scope !== "hero" ||
        when.visitMemorial.some(outcome => !story.saga.get(outcome)?.entry.annalsEcho?.memorial))) {
      errors.push(file + ": " + id + " needs a hero and a recorded memorial outcome");
    }
    if (when.memorialPrayer !== undefined && (typeof when.memorialPrayer !== "boolean" ||
        !when.visitMemorial?.length || !when.atRest)) {
      errors.push(file + ": " + id + " needs a boolean memorialPrayer, a memorial visit and a hero at rest");
    }
    if (when.memorialTended !== undefined && (typeof when.memorialTended !== "boolean" ||
        (when.memorialTended && (!when.visitMemorial?.length || !when.atRest)))) {
      errors.push(file + ": " + id + " needs a boolean memorialTended, a memorial visit and a hero at rest");
    }
    if (when.heardCourtOutcome) {
      const { seat, beat } = when.heardCourtOutcome;
      const origin = regions.get(seat)?.region;
      const recorded = story.saga.get(beat)?.entry;
      if (scope !== "hero" || !when.atRest || when.reach?.length !== 1 || !origin?.capital
          || recorded?.scope !== "court" || !recorded.cultures?.includes(origin.culture)
          || !recorded.when?.holds?.includes(seat) || !recorded.annalsEcho) {
        errors.push(file + ": a hero hearing a court outcome needs a local scene and an attested outcome at its native seat");
      }
    }
    if (when.inscriptionChoiceGroup?.length) {
      const inscription = story.saga.get(when.readInscription)?.entry;
      const own = inscription?.annalsEcho?.beat;
      if (!own || !when.inscriptionChoiceGroup.includes(own) || when.inscriptionChoiceGroup.some(id => {
        const source = story.saga.get(id)?.entry;
        return !source || (source.scope ?? "world") !== (inscription.scope ?? "world")
          || !source.keepInAnnals || !source.options?.length;
      })) {
        errors.push(`${file}: an inscription choice group needs recorded decisions of the same scope including the inscribed outcome`);
      }
    }
    for (const sponsored of [when.sponsoredConstruction, when.sponsoredWonder, when.sponsoredWorkVictory]) {
      if (!sponsored) continue;
      const source = story.saga.get(sponsored)?.entry;
      if (scope !== "hero" || sponsored === id || source?.scope !== "hero" || !source.options?.some(option => option.greatWorkDays !== undefined)) {
        errors.push(`${file}: a sponsored work requires an earlier hero design choice`);
      }
    }
    if ((when.victory || when.victoryKind) && when.beforeVictory) {
      errors.push(`${file}: a saga beat cannot require a victory and take place before victory`);
    }
    if (when.sponsoredWorkVictory && when.beforeVictory) {
      errors.push(`${file}: a sponsored work victory cannot happen before a victory`);
    }
    if (entry.options?.some(option => option.wonderTerms) &&
        (!when.sponsoredWonder || !when.beforeVictory || entry.options[entry.ai ?? 0]?.wonderTerms)) {
      errors.push(`${file}: wonder terms require a sponsored work before victory and an unrestricted fallback`);
    }
    if (when.constructionProgressDays > 0 && !when.sponsoredConstruction) {
      errors.push(file + ": " + id + " needs an active sponsored work for its construction progress");
    }
    if (when.sponsoredConstruction && (when.sponsoredWonder || when.sponsoredWorkVictory)) {
      errors.push(`${file}: an active construction cannot require a completed work or its victory`);
    }
    const constructionTerms = option => option?.constructionTrial || option?.constructionHold;
    if (entry.options?.some(constructionTerms) &&
        (!when.sponsoredConstruction || !when.beforeVictory || constructionTerms(entry.options[entry.ai ?? 0]))) {
      errors.push(`${file}: construction terms require a sponsored project before victory and an unrestricted fallback`);
    }
    for (const option of entry.options ?? []) {
      if (!option.constructionHold) continue;
      const release = option.constructionHold.releaseBeat;
      if (release === id || story.saga.get(release)?.entry.scope !== "hero") {
        errors.push(`${file}: a construction hold needs a later hero reply`);
      }
    }
    const defaultOption = entry.options?.[entry.ai ?? 0];
    if (defaultOption?.requiresBeat) errors.push(`${file}: a witnessed response needs an unrestricted fallback`);
    for (const option of entry.options ?? []) {
      if (!option.requiresBeat) continue;
      const required = story.saga.get(option.requiresBeat)?.entry;
      if (!required || (required.scope ?? "world") !== scope || option.requiresBeat === id) {
        errors.push(`${file}: requires an earlier beat of the same scope: ${option.requiresBeat}`);
      }
    }
    const courtHolding = scope === "court" && when.holds?.length;
    const wonderDelegate = scope === "hero" && when.sponsoredWonder && when.beforeVictory;
    if (when.atWarWithSeat) {
      const opposingSeat = regions.get(when.atWarWithSeat)?.region;
      if (scope !== "court" || !opposingSeat?.capital || entry.cultures?.includes(opposingSeat.culture)) {
        errors.push(file + ": " + id + " needs a foreign capital for the named opponent");
      }
    }
    if (entry.options?.some(option => option.peaceTribute !== undefined) && (!courtHolding || !when.atWarWithSeat
        || entry.options[entry.ai ?? 0]?.peaceTribute !== undefined || entry.options.some(option => option.peaceTribute !== undefined
          && (option.regionalJudgment || option.silver)))) {
      errors.push(file + ": " + id + " needs a holding court, a named opponent at war and an unrestricted default for a peace tribute");
    }
    if (when.unsettledSuccession && !entry.options?.some(option => option.courtSuccession)) {
      errors.push(file + ": " + id + " needs a choice that establishes a succession law");
    }
    if ((when.underRegency || when.rulerAfterRegency !== undefined) && (scope !== "court"
        || (when.underRegency && when.rulerAfterRegency !== undefined))) {
      errors.push(file + ": " + id + " needs a court scene before or after the completed handover");
    }
    if (when.rulerFaith !== undefined) {
      const faith = realm.faith.get(when.rulerFaith)?.entry;
      if (scope !== "court" || !faith || faith.secret) {
        errors.push(file + ": a ruler faith condition needs a court and a public faith");
      }
    }
    if (entry.options?.some(option => option.courtSuccession || option.courtRegency) && (scope !== "court" || !entry.keepInAnnals
        || entry.cultures?.length !== 1 || !when.holds?.some(id => {
          const seat = regions.get(id)?.region;
          return seat?.capital && seat.culture === entry.cultures[0];
        }))) {
      errors.push(file + ": " + id + " needs a recorded choice by a court holding its culture's capital");
    }
    known(life.hardship, entry.startsHardship, file, "hardship");
    if (entry.startsHardship && !courtHolding && !wonderDelegate) {
      errors.push(file + ": " + id + " needs a court holding or sponsored work to start a hardship");
    }
    if (entry.chain && story.chain.has(entry.chain) && (story.chain.get(entry.chain).entry.scope ?? "hero") !== scope) {
      errors.push(`${file}: ${id} is a ${scope} beat in a chain of another scope`);
    }
    if (entry.options && scope === "world") errors.push(`${file}: a world beat cannot ask a question (${id})`);
    if (entry.options && (entry.ai ?? 0) >= entry.options.length) errors.push(`${file}: ${id} has no option ${entry.ai} for the AI`);
    const sagaTokens = ["court", "ruler", "hero", "region", "year",
      ...(scope === "hero" && when.nemesis ? ["rival"] : []),
      ...(when.marketHomecomingAfter || when.subjectFrom || when.pilgrimAccount || when.inheritedReliefLesson || when.inheritedChildhoodReturn || when.mournedBattleDead || when.freedCaptiveReunion || when.localHouseHead || when.localWitness || when.sharedDefeatWithSwornKin ? ["subject", "subjectTopic", "subjectNominative"] : [])];
    const memory = entry.rememberedChoice;
    if (memory) {
      const earlier = story.saga.get(memory.beat)?.entry;
      const options = memory.passages.map(passage => passage.option);
      if (scope === "world" || memory.beat === id || (earlier?.scope ?? "world") !== scope || !earlier.options?.length
          || !hasElapsedSagaChoiceRequirement(entry, earlier, story.saga)
          || new Set(options).size !== options.length || options.some(option => option >= earlier.options.length)) {
        errors.push(`${file}: remembered narration needs distinct passages for an earlier choice of the same scope whose deadline has passed`);
      }
    }
    if (when.nemesis && scope !== "hero") errors.push(`${file}: only a hero beat can wait for a nemesis (${id})`);
    if ((when.hallWon || when.hallLost) && (scope !== "hero" || (when.hallWon && when.hallLost))) {
      errors.push(`${file}: a hall result needs a hero beat and one outcome (${id})`);
    }
    for (const option of entry.options ?? []) {
      ids(option.lore, story.lore, file, "lore");
      const personalCost = option.personalCost ?? 0;
      if (!Number.isInteger(personalCost) || personalCost < 0 || (personalCost > 0 &&
          (scope !== "hero" || option.silver || entry.options[entry.ai ?? 0] === option))) {
        errors.push(file + ": " + id + " needs a hero with a personal cost, no silver change, and a free fallback");
      }
      if (option.subjectRelation && (scope !== "hero" || !(when.pilgrimAccount || when.marketHomecomingAfter || when.subjectFrom || when.freedCaptiveReunion || when.sharedDefeatWithSwornKin || when.localWitness))) {
        errors.push(`${file}: a relationship change needs a hero scene with a named subject`);
      }
      if (option.requestsPublicRelief) {
        const crisis = life.hardship.get(when.hardship)?.entry;
        const town = regions.get(when.reach?.[0])?.region;
        if (scope !== "hero" || !entry.localSponsor || !when.atRest || when.reach?.length !== 1 || !town?.city || town.kind === "sea"
            || !crisis || crisis.boon || crisis.delivery?.available === false || option === defaultOption) {
          errors.push(`${file}: a public relief request needs a local hero decision in a town with a deliverable hardship and a different default`);
        }
      }
      if (option.requiresReliefPassage && (!when.wartimeFoodFrom || option === defaultOption)) {
        errors.push(`${file}: a relief pledge needs a wartime food hearing and an unrestricted fallback`);
      }
      const rationCost = option.rationCost ?? 0;
      if (rationCost > 0 && (scope !== "hero" || !when.atRest || entry.options[entry.ai ?? 0] === option)) {
        errors.push(file + ": " + id + " needs a hero at rest and a free fallback for a ration cost");
      }
      if (option.observanceAid) {
        const grain = option.observanceAid.grain ?? 0;
        const occasion = festivals.get(when.missedLocalFestival)?.festival;
        if (!(occasion?.observance?.rations > 0) || (grain > 0) === (personalCost > 0) || (grain > 0 && !entry.localSponsor)
            || entry.options[entry.ai ?? 0]?.observanceAid || option.regionalJudgment) {
          errors.push(file + ": " + id + " observance aid needs provisions, one source of funding and an unrestricted fallback");
        }
      }
      if (option.taxEdict) {
        const { region, tax, level } = option.taxEdict;
        if (!courtHolding || !when.holds.includes(region) || !regions.get(region)?.region.city
            || level >= (city.tax.get(tax)?.entry.levels?.length ?? 0)
            || option === defaultOption || option.regionalJudgment || option.peaceTribute !== undefined || option.silver) {
          errors.push(file + ": a tax edict needs a held town, a tax level and an unobstructed default");
        }
      }
      if (option.regionalJudgment) {
        const localDelegate = scope === "hero" && entry.localSponsor && (when.reach?.length || when.freedCaptiveReunion || when.shortageAtRoadKitchen?.length ||
            (when.atRest && when.visitMemorial?.length)) &&
          !when.sponsoredConstruction && !when.sponsoredWonder && !when.sponsoredWorkVictory;
        if ((!courtHolding && !localDelegate && !wonderDelegate) || entry.options[entry.ai ?? 0]?.regionalJudgment) {
          errors.push(`${file}: ${id} regional judgment needs a court holding, local delegate or sponsored work and an unrestricted fallback`);
        }
        if (option.regionalJudgment.grainReserve > 0 && !option.regionalJudgment.grain) {
          errors.push(file + ": " + id + " needs a grain cost if the judgment keeps a reserve");
        }
        if ((option.regionalJudgment.reliefDays ?? 0) > 0 && (!when.hardship || life.hardship.get(when.hardship)?.entry.boon)) {
          errors.push(`${file}: ${id} regional judgment needs a named hardship to relieve`);
        }
        const destination = option.regionalJudgment.grainDestination;
        if (destination) {
          const sender = regions.get(when.holds?.[0])?.region;
          const receiver = regions.get(destination)?.region;
          if (!courtHolding || !(option.regionalJudgment.grain > 0) || option.regionalJudgment.reliefDays
              || !when.mapRegions?.includes(destination) || !receiver?.city || receiver.kind === "sea"
              || destination === sender?.id || !sender?.neighbours?.some(link => link.region === destination)) {
            errors.push(`${file}: ${id} grain dispatch needs an adjacent town on the map, grain to send, and no local hardship relief`);
          }
        }
        if (option.silver) errors.push(`${file}: ${id} regional judgment uses its own treasury cost`);
      }
      for (const lang of ["ko", "en"]) {
        const bad = [...option.text[lang].matchAll(/\{([a-zA-Z]+)\}/g)].map((m) => m[1]).filter((t) => !sagaTokens.includes(t));
        if (bad.length) errors.push(`${file}: ${id} option uses unknown token(s) ${bad.join(", ")} in ${lang}`);
      }
    }
    if (entry.opensRoadKitchen) {
      const destination = regions.get(when.reach?.[0])?.region;
      const meal = entry.annalsEcho?.roadMeal;
      const fixedKitchen = when.reach?.length === 1 && destination && destination.kind !== "sea"
          && (!meal?.region || meal.region === when.reach[0]);
      const returningKitchen = returnsToEarlierRegion && !meal?.region;
      if (!meal || scope !== "hero" || entry.options?.length || !when.atRest || (!fixedKitchen && !returningKitchen)) {
        errors.push(file + ": " + id + " needs a witnessed land destination, a road meal and no further choice to open a road kitchen");
      }
    }
    if (entry.annalsEcho) {
      const memorial = entry.annalsEcho.memorial;
      if (memorial && (scope !== "hero" || (memorial.region
          && (!regions.has(memorial.region) || regions.get(memorial.region).region.kind === "sea")))) {
        errors.push(file + ": " + id + " needs a hero and a land region for a memorial");
      }
      const meal = entry.annalsEcho.roadMeal;
      if (meal && (scope !== "hero" || (meal.region &&
          (!regions.has(meal.region) || regions.get(meal.region).region.kind === "sea")))) {
        errors.push(file + ": " + id + " needs a hero and a land region for inherited road meals");
      }
      const source = story.saga.get(entry.annalsEcho.beat)?.entry;
      if (entry.annalsEcho.preservesSuccession && (scope !== "court" || when.chose?.length !== 1
          || when.chose[0].beat !== entry.annalsEcho.beat || !source?.options?.[when.chose[0].option]?.courtSuccession)) {
        errors.push(file + ": " + id + " needs an earlier court choice that enacted the recorded succession law");
      }
      const guests = entry.annalsEcho.guestShrineFaiths;
      if (guests) {
        const sites = scope === "court" ? when.holds : when.reach;
        const homes = scope === "court" ? source?.when?.holds : source?.when?.reach;
        const site = regions.get(sites?.[0])?.region;
        const home = regions.get(homes?.[0])?.region;
        const invalidGuest = guests.some(guest => {
          const faith = realm.faith.get(guest)?.entry;
          return !faith || faith.secret || faith.pilgrimage === "forbidden"
            || (faith.holySites ?? []).includes(site?.id) || (faith.guestShrines ?? []).includes(site?.id);
        });
        const courtSeat = scope === "court" && home?.capital && site?.id === home.id
          && entry.cultures?.length === 1 && entry.cultures[0] === home.culture
          && source?.cultures?.length === 1 && source.cultures[0] === home.culture;
        if ((scope === "hero" ? !when.atRest : !courtSeat) || entry.options?.length || sites?.length !== 1 || !site
            || site.kind === "sea" || homes?.length !== 1 || !home || home.kind === "sea" || invalidGuest) {
          errors.push(file + ": " + id + " needs a witnessed land destination or native court seat and public faiths with no shrine there");
        }
      }
      const requiredChoice = when.chose?.some(choice => choice.beat === entry.annalsEcho.beat)
        || (when.choseAny?.length > 0 && when.choseAny.every(choice => choice.beat === entry.annalsEcho.beat));
      if (!source?.keepInAnnals || (source.scope ?? "world") !== scope || !requiredChoice) {
        errors.push(file + ": " + id + " must follow a recorded choice of the same scope to carry an annals echo");
      }
    }
    if (when.beforeChoice) {
      const question = story.saga.get(when.beforeChoice)?.entry;
      if (!question?.options?.length || (question.scope ?? "world") !== scope || when.beforeChoice === id) {
        errors.push(`${file}: must precede an answer to a question of the same scope: ${when.beforeChoice}`);
      }
    }
    for (const chose of [...(when.chose ?? []), ...(when.choseAny ?? [])]) {
      const prior = story.saga.get(chose.beat);
      if (!prior || chose.beat === id) errors.push(`${file}: ${id} follows unknown beat ${chose.beat}`);
      else if ((prior.entry.scope ?? "world") !== scope) errors.push(`${file}: ${id} follows ${chose.beat}, a beat of another scope`);
      else if ((prior.entry.options ?? []).length <= chose.option) errors.push(`${file}: ${id} follows option ${chose.option} of ${chose.beat}, which has no such option`);
    }
    for (const passage of [entry.text, ...(memory?.passages ?? []).map(alternate => alternate.text)]) {
      for (const lang of ["ko", "en"]) {
        const unknown = [...passage[lang].matchAll(/\{([a-zA-Z]+)\}/g)].map((m) => m[1]).filter((t) => !sagaTokens.includes(t));
        if (unknown.length) errors.push(`${file}: ${id} uses unknown token(s) ${unknown.join(", ")} in ${lang}`);
      }
    }
  }
  for (const [, { file, entry }] of story.era) {
    ids(entry.lore, story.lore, file, "lore");
    ids(entry.quiet, story.chain, file, "chain");
  }
  for (const [id, { file }] of story.chain) {
    if (![...story.saga.values()].some(({ entry }) => entry.chain === id)) errors.push(`${file}: chain ${id} has no beats`);
  }
  const storyArt = path.join(root, "..", "client", "assets", "story");
  if (fs.existsSync(storyArt)) {
    for (const map of [story.chain, story.saga]) {
      for (const [id, { file, entry }] of map) {
        if (entry.scene && !fs.existsSync(path.join(storyArt, `${entry.scene}.png`))) errors.push(`${file}: ${id} shows scene '${entry.scene}', which tools/storypaint has not painted`);
      }
    }
    for (const [id, { file, story: past }] of stories) {
      if (past.scene && !fs.existsSync(path.join(storyArt, `${past.scene}.png`))) errors.push(`${file}: ${id} shows scene '${past.scene}', which tools/storypaint has not painted`);
    }
  }
  for (const [id, { file, entry }] of story.prologue) {
    ids(entry.cultures, cultures, file, "culture");
    if ((entry.scope ?? "world") === "culture" && !(entry.cultures ?? []).length) errors.push(`${file}: culture prologue ${id} names no culture`);
    if (fs.existsSync(storyArt)) {
      for (const panel of entry.panels) {
        if (!fs.existsSync(path.join(storyArt, `${panel.scene}.png`))) errors.push(`${file}: ${id} shows scene '${panel.scene}', which tools/storypaint has not painted`);
      }
    }
  }
  for (const [qid, { file, quest }] of quests) {
    known(story.lore, quest.destinationLostLore, file, "lore");
    if (quest.destinationLostLore && !quest.destinationTollWrit) {
      errors.push(file + ": " + qid + " needs a toll writ to record destination loss");
    }
    if (quest.story && ![...story.saga.values()].some(({ entry }) => entry.quest === qid)) errors.push(`${file}: story quest ${qid} is named by no saga beat`);
  }
  const shards = [...regions.values()].filter(({ region }) => region.shard);
  for (const { file, region } of shards) if (!region.capital) errors.push(`${file}: a star shard rests only in a capital's great vein (${region.id})`);
}

// The action menu: built-in actions run a verb or press a registered key; intents link only to things that exist.
{
  const hotkeys = new Set([...fs.readFileSync(path.join(toolDir, "../../client/src/KeyMap/HotkeyTable.cs"), "utf8")
    .matchAll(/new\("([a-z]+\.[a-z0-9_]+)"/g)].map((m) => m[1]));
  for (const [id, { file, entry }] of menu.action) {
    if (!entry.verb === !entry.hotkey) errors.push(`${file}: ${id} needs exactly one of verb and hotkey`);
    if (entry.hotkey && !hotkeys.has(entry.hotkey)) errors.push(`${file}: ${id} presses unknown hotkey ${entry.hotkey}`);
    if (entry.verb === "gamble" && !["odd_even", "high_low", "cards"].includes(entry.arg)) errors.push(`${file}: ${id} gambles at an unknown game ${entry.arg}`);
  }
  const effectKinds = new Set(["silver", "fame", "stress", "ability", "skill", "heat", "relation", "prestige", "item", "busy", "jail", "encounter",
    "rumor", "bribe", "companion", "other_silver", "other_stress", "other_fame", "relation_ruler", "cache", "reveal", "order", "chart", "cure", "lore"]);
  const venues = new Set([...life.activity.values()].map(({ entry }) => entry.venue));
  {
    const tags = new Set();
    for (const { entry } of temper.quirk.values()) for (const t of [...(entry.likes ?? []), ...(entry.dislikes ?? [])]) tags.add(t);
    for (const { file, entry } of temper.habit.values()) {
      if (!temper.quirk.has(entry.quirk)) errors.push(`${file}: habit names unknown quirk ${entry.quirk}`);
    }
    const lifestyleNames = new Set([...temper.lifestyle.keys()].map((id) => id.split("/")[1]));
    const voiceNames = new Set([...temper.voice.keys()].map((id) => id.split("/")[1]));
    const interactionNames = new Set([...life.interaction.keys()].map((id) => id.split("/").pop()));
    const topicNames = new Set([...topics.keys()].map((id) => id.split("/").pop()));
    const aimNames = new Set([...aims.keys()].map((id) => id.split("/").pop()));
    for (const name of topicNames) if (interactionNames.has(name)) errors.push(`topic ${name} shares its name with an interaction`);
    for (const { file, topic } of topics.values()) {
      const name = topic.id.split("/").pop();
      if (topic.interaction && !interactionNames.has(topic.interaction)) errors.push(`${file}: leads to unknown interaction ${topic.interaction}`);
      if (![...replies.values()].some(({ reply }) => (reply.on ?? []).includes(name))) errors.push(`${file}: no reply answers topic ${name}`);
    }
    for (const { file, reply } of replies.values()) {
      for (const v of reply.voices ?? []) if (!voiceNames.has(v)) errors.push(`${file}: unknown voice ${v}`);
      for (const o of reply.on ?? []) if (!interactionNames.has(o) && !topicNames.has(o)) errors.push(`${file}: answers unknown interaction or topic ${o}`);
      for (const a of reply.aims ?? []) if (!aimNames.has(a)) errors.push(`${file}: unknown aim ${a}`);
      for (const c of reply.cultures ?? []) if (!cultures.has(c)) errors.push(`${file}: unknown culture ${c}`);
      for (const l of reply.lifestyles ?? []) if (!lifestyleNames.has(l)) errors.push(`${file}: unknown lifestyle ${l}`);
    }
    for (const { file, talk } of talks.values()) {
      for (const v of talk.voices ?? []) if (!voiceNames.has(v)) errors.push(`${file}: unknown voice ${v}`);
      for (const c of talk.cultures ?? []) if (!cultures.has(c)) errors.push(`${file}: unknown culture ${c}`);
      for (const l of talk.lifestyles ?? []) if (!lifestyleNames.has(l)) errors.push(`${file}: unknown lifestyle ${l}`);
    }
    for (const { file, talk } of talks.values()) {
      if ((talk.tone === "taste") !== ((talk.likes ?? []).length > 0)) errors.push(`${file}: a taste talk names what is liked, and only a taste talk does`);
      for (const t of talk.likes ?? []) if (!tags.has(t)) errors.push(`${file}: no quirk likes ${t}`);
    }
  }
  for (const [id, { file, entry }] of menu.intent) {
    const l = entry.links;
    for (const e of l.effects ?? []) if (!/^[a-z_]+[+-]$/.test(e) || !effectKinds.has(e.slice(0, -1))) errors.push(`${file}: ${id} links unknown effect ${e}`);
    for (const v of l.venues ?? []) if (!venues.has(v)) errors.push(`${file}: ${id} links venue ${v} where nothing is done`);
    for (const k of l.skills ?? []) if (!life.skill.has(k)) errors.push(`${file}: ${id} links unknown skill ${k}`);
    for (const a of l.activities ?? []) if (!life.activity.has(a)) errors.push(`${file}: ${id} links unknown activity ${a}`);
    for (const a of l.interactions ?? []) if (!life.interaction.has(a)) errors.push(`${file}: ${id} links unknown interaction ${a}`);
    for (const a of l.actions ?? []) if (!menu.action.has(a)) errors.push(`${file}: ${id} links unknown action ${a}`);
    for (const k of l.kinds ?? []) if (!["gamble", "venture", "activity", "interaction", "builtin"].includes(k)) errors.push(`${file}: ${id} links unknown kind ${k}`);
    for (const k of l.specials ?? []) if (!["spar", "duel", "death_duel", "teach"].includes(k)) errors.push(`${file}: ${id} links unknown special ${k}`);
    for (const n of entry.needs ?? []) if (n.below === undefined && n.above === undefined) errors.push(`${file}: ${id} has a ${n.stat} need with neither below nor above`);
  }
}

if (errors.length > 0) {
  console.error(`content-check: ${errors.length} problem(s) in ${fileCount} file(s)`);
  for (const e of errors) console.error("  - " + e);
  process.exit(1);
}
console.log(`content-check: ok (${fileCount} files, ${cultures.size} cultures, ${peoples.size} peoples, ${units.size} units, ${regions.size} regions, ${scenarios.size} scenarios, ${calendars.size} calendars, ${items.size} items, ${itemSets.size} item sets, ${backgrounds.size} backgrounds, ${aims.size} aims, ${rumours.size} rumour lines, ${rumourTwists.size} rumour twists, ${stratagems.size} stratagems, ${talks.size} talks, ${replies.size} reply sets, ${topics.size} free-talk topics, ${temper.facet.size} facets, ${temper.quirk.size} quirks, ${temper.voice.size} voices, ${temper.reaction.size} reactions, ${temper.habit.size} habits, ${temper.ambition.size} ambitions, ${temper.lifestyle.size} lifestyles, ${temper.aspiration.size} life goals, ${oaths.size} oaths, ${skillPaths.size} skill paths, ${achievements.size} achievements, ${festivals.size} festivals, ${feasts.size} feasts, ${stories.size} companion stories, ${legendKinds.size} legends, ${rivals.size} card players, ${wanted.size} wanted notices, ${breeds.size} horse lines, ${omens.size} fortunes, ${quarries.size} quarries, ${dojos.size} training halls, ${fowls.size} fighting-cock lines, ${campGames.size} camp games, ${poems.size} poetry themes, ${wrestlers.size} wrestling champions, ${proclamations.size} war proclamations, ${revels.size} spoils customs, ${kindnesses.size} good turns, ${rites.size} memorial rites, ${treasures.size} treasures, ${crafts.size} crafts, ${relicTitles.size} relic titles, ${incidents.size} feast incidents, ${monsters.size} monsters, ${continents.size} continents, ${goods.size} goods, ${events.size} court events, ${bloods.size} blood traits, ${quests.size} quests, ${life.skill.size} skills, ${life.activity.size} activities, ${life.encounter.size} encounters, ${life.interaction.size} interactions, ${life.venture.size} ventures, ${life.calling.size} callings, ${life.hardship.size} hardships, ${explore.sitekind.size} site kinds, ${explore.landmark.size} landmarks, ${explore.feat.size} feats, ${manor.ware.size} wares, ${manor.estate.size} estate buildings, ${city.commodity.size} commodities, ${city.class.size} classes, ${city.district.size} districts, ${city.workshop.size} workshops, ${city.office.size} offices, ${city.policy.size} policies, ${city.guild.size} guilds, ${city.tax.size} taxes, ${city.tier.size} tiers, ${city.specialty.size} specialties, ${city.shock.size} market shocks, ${town.structure.size} structures, ${town.townstyle.size} town styles, ${town.chatter.size} street talk lines, ${menu.intent.size} intents, ${menu.action.size} menu actions, ${story.lore.size} lore, ${story.saga.size} saga beats, ${story.prologue.size} prologues, ${story.chain.size} story chains, ${story.era.size} eras, ${story.book.size} books, ${story.bookset.size} book sets, ${realm.seat.size} council seats, ${realm.law.size} laws, ${realm.bloc.size} blocs, ${realm.faith.size} faiths, ${realm.tenet.size} tenets, ${realm.age.size} ages, ${realm.tradition.size} traditions)`);

function listJson(dir) {
  if (!fs.existsSync(dir)) return [];
  return fs.readdirSync(dir).filter((f) => f.endsWith(".json")).sort().map((f) => path.join(dir, f));
}

function readJson(file) {
  return JSON.parse(fs.readFileSync(file, "utf8"));
}

function validateFile(file, schema) {
  fileCount++;
  let value;
  try {
    value = readJson(file);
  } catch (e) {
    errors.push(`${file}: invalid JSON (${e.message})`);
    return null;
  }
  const before = errors.length;
  validate(schema, value, "$", schema, file);
  return errors.length === before ? value : null;
}

function checkId(file, id, ns, category) {
  const expectedPrefix = `${ns}:${category}/`;
  if (!id.startsWith(expectedPrefix)) {
    errors.push(`${file}: id '${id}' must start with '${expectedPrefix}'`);
    return;
  }
  const name = id.slice(expectedPrefix.length);
  if (path.basename(file, ".json") !== name) {
    errors.push(`${file}: file name must be '${name}.json' to match id ${id}`);
  }
}

function resolveRef(ref, rootSchema) {
  if (!ref.startsWith("#/")) throw new Error(`unsupported $ref ${ref}`);
  let node = rootSchema;
  for (const part of ref.slice(2).split("/")) node = node[part];
  if (!node) throw new Error(`unresolved $ref ${ref}`);
  return node;
}

function typeOf(value) {
  if (value === null) return "null";
  if (Array.isArray(value)) return "array";
  if (typeof value === "number") return Number.isInteger(value) ? "integer" : "number";
  return typeof value;
}

function validate(schema, value, where, rootSchema, file) {
  if (schema.$ref) {
    validate(resolveRef(schema.$ref, rootSchema), value, where, rootSchema, file);
    return;
  }
  const fail = (msg) => errors.push(`${file}: ${where} ${msg}`);
  const actual = typeOf(value);
  if (schema.type) {
    const allowed = Array.isArray(schema.type) ? schema.type : [schema.type];
    const ok = allowed.includes(actual) || (allowed.includes("number") && actual === "integer");
    if (!ok) {
      fail(`should be ${allowed.join("|")}, got ${actual}`);
      return;
    }
  }
  if (schema.enum && !schema.enum.includes(value)) fail(`must be one of ${schema.enum.join(", ")}`);
  if (actual === "string") {
    if (schema.pattern && !new RegExp(schema.pattern).test(value)) fail(`'${value}' does not match ${schema.pattern}`);
    if (schema.minLength !== undefined && value.length < schema.minLength) fail(`shorter than ${schema.minLength}`);
  }
  if (actual === "integer" || actual === "number") {
    if (schema.minimum !== undefined && value < schema.minimum) fail(`must be >= ${schema.minimum}`);
    if (schema.maximum !== undefined && value > schema.maximum) fail(`must be <= ${schema.maximum}`);
  }
  if (actual === "array") {
    if (schema.minItems !== undefined && value.length < schema.minItems) fail(`needs at least ${schema.minItems} items`);
    if (schema.maxItems !== undefined && value.length > schema.maxItems) fail(`allows at most ${schema.maxItems} items`);
    if (schema.items) value.forEach((item, i) => validate(schema.items, item, `${where}[${i}]`, rootSchema, file));
  }
  if (actual === "object") {
    for (const key of schema.required ?? []) {
      if (!(key in value)) fail(`missing required property '${key}'`);
    }
    for (const [key, child] of Object.entries(value)) {
      const propSchema = schema.properties?.[key];
      if (propSchema) {
        validate(propSchema, child, `${where}.${key}`, rootSchema, file);
      } else if (schema.additionalProperties === false) {
        fail(`has unknown property '${key}'`);
      } else if (typeof schema.additionalProperties === "object") {
        validate(schema.additionalProperties, child, `${where}.${key}`, rootSchema, file);
      }
    }
  }
}
