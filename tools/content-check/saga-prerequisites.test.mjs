import test from "node:test";
import assert from "node:assert/strict";
import { sagaPrerequisiteErrors } from "./saga-prerequisites.mjs";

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
