import test from "node:test";
import assert from "node:assert/strict";
import { sagaPrerequisiteErrors, isInheritedChildhoodExample, promisedStoryActivityKeys, hasElapsedSagaChoiceRequirement, promisedInvitationVisitKeys } from "./saga-prerequisites.mjs";

const saga = new Map([
  ["world", { entry: {} }],
  ["hero", { entry: { scope: "hero" } }],
  ["court", { entry: { scope: "court" } }],
  ["current", { entry: { scope: "hero" } }],
]);

for (const field of ["after", "afterAny", "afterDays"]) {
  const check = (prior, scope = "hero") => sagaPrerequisiteErrors("current", "test.json", {
    scope, when: { [field]: field === "afterDays" ? [{ beat: prior, days: 3 }] : [prior] },
  }, saga);
  test(`${field}: accepts world and same-scope beats`, () => {
    assert.deepEqual(check("world"), []);
    assert.deepEqual(check("hero"), []);
    assert.deepEqual(check("court", "court"), []);
  });
  test(`${field}: rejects missing and self references`, () => {
    assert.deepEqual(check("missing"), ["test.json: current waits for unknown beat missing"]);
    assert.deepEqual(check("current"), ["test.json: current waits for unknown beat current"]);
  });
  test(`${field}: rejects invisible scopes`, () => {
    assert.deepEqual(check("court"), ["test.json: current waits for court, which its scope cannot see"]);
    assert.deepEqual(check("hero", "world"), ["test.json: current waits for hero, which its scope cannot see"]);
  });
}

test("no prerequisite is valid; mixed prerequisites all get checked", () => {
  assert.deepEqual(sagaPrerequisiteErrors("current", "test.json", {}, saga), []);
  assert.deepEqual(sagaPrerequisiteErrors("current", "test.json", { scope: "hero", when: {
    after: ["world"], afterAny: ["missing"], afterDays: [{ beat: "court", days: 3 }],
  } }, saga), ["test.json: current waits for unknown beat missing", "test.json: current waits for court, which its scope cannot see"]);
});

const ledgerReturn = {
  atRest: true, subjectFrom: "opening", after: ["opening"],
  afterDays: [{ beat: "opening", days: 4, sameRegion: true }],
  chose: [{ beat: "opening", option: 1 }], performedActivity: "audit",
};
const allowed = (when, returnsToWorkshop) => Object.keys(when)
  .every(key => promisedStoryActivityKeys(when, returnsToWorkshop).has(key));

test("childhood return accepts the authored examples, not unknown values", () => {
  for (const example of ["relief", "smithing", "waterJourney", "householdLedger", "housePeace"]) {
    assert.equal(isInheritedChildhoodExample(example), true);
  }
  assert.equal(isInheritedChildhoodExample("unknown"), false);
});
test("promised ledger audit can return to the chosen subject", () => {
  assert.equal(allowed(ledgerReturn, true), true);
  assert.equal(allowed({ atRest: true, reach: ["town"], after: ["opening"], performedActivity: "audit" }, false), true);
});
test("promised audit does not admit unrelated subjects or triggers", () => {
  assert.equal(allowed({ ...ledgerReturn, subjectFrom: "other" }, true), false);
  assert.equal(allowed({ ...ledgerReturn, chose: [{ beat: "other", option: 1 }] }, true), false);
  assert.equal(allowed({ ...ledgerReturn, chose: [] }, true), false);
  assert.equal(allowed(ledgerReturn, false), false);
  assert.equal(allowed({ ...ledgerReturn, tideSurvey: "low" }, true), false);
});

test("fixed-town repair returns to the subject of the chosen invitation", () => {
  const repair = { atRest: true, reach: ["town"], after: ["opening"],
    performedActivity: "repair", subjectFrom: "opening", chose: [{ beat: "opening", option: 1 }] };
  assert.equal(allowed(repair, false), true);
  assert.equal(allowed({ ...repair, subjectFrom: "stranger" }, false), false);
  assert.equal(allowed({ ...repair, chose: [] }, false), false);
  assert.equal(allowed({ ...repair, after: ["other"] }, false), false);
});
test("promised invitation can bind a local witness without allowing unrelated action gates", () => {
  const keys = promisedInvitationVisitKeys();
  assert.ok(["atRest", "reach", "afterAny", "localWitness"].every(key => keys.has(key)));
  assert.equal(keys.has("performedActivity"), false);
  assert.equal(keys.has("subjectFrom"), false);
});
test("remembered choice waits on every alternative, not only one", () => {
  const source = { id: "wages", scope: "hero", wait: 8 };
  const gate = (days, scope = "hero", id = "wages") => ({ entry: { scope,
    when: { afterDays: [{ beat: id, days }] } } });
  const branches = new Map([["paid", gate(15)], ["grain", gate(15)], ["reply", gate(20)]]);
  const beat = { scope: "hero", when: { afterAny: ["paid", "grain", "reply"] } };
  assert.equal(hasElapsedSagaChoiceRequirement(beat, source, branches), true);
  for (const invalid of [gate(7), gate(15, "court"), gate(15, "hero", "other")]) {
    branches.set("reply", invalid);
    assert.equal(hasElapsedSagaChoiceRequirement(beat, source, branches), false);
  }
  branches.delete("reply");
  assert.equal(hasElapsedSagaChoiceRequirement(beat, source, branches), false);
  assert.equal(hasElapsedSagaChoiceRequirement({ scope: "hero", when: {} }, source, branches), false);
  assert.equal(hasElapsedSagaChoiceRequirement({ scope: "hero", when: { afterDays: [{ beat: "wages", days: 8 }] } }, source, branches), true);
});
