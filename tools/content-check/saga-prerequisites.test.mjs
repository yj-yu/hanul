import test from "node:test";
import assert from "node:assert/strict";
import { sagaPrerequisiteErrors, isInheritedChildhoodExample, promisedStoryActivityKeys } from "./saga-prerequisites.mjs";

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

test("childhood return accepts all four authored examples, not unknown values", () => {
  for (const example of ["relief", "smithing", "waterJourney", "householdLedger"]) {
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
