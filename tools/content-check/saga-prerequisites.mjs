// Keep the offline content checker aligned with ContentDatabase.Saga.cs.
export function sagaPrerequisiteErrors(id, file, entry, saga) {
  const when = entry.when ?? {};
  const errors = [];
  for (const prior of [...(when.after ?? []), ...(when.afterAny ?? []), ...(when.afterDays ?? []).map(delay => delay.beat)]) {
    const other = saga.get(prior);
    if (!other || prior === id) errors.push(`${file}: ${id} waits for unknown beat ${prior}`);
    else if ((other.entry.scope ?? "world") !== "world" && (other.entry.scope ?? "world") !== (entry.scope ?? "world")) {
      errors.push(`${file}: ${id} waits for ${prior}, which its scope cannot see`);
    }
  }
  return errors;
}

// The runtime accepts all defined ChildhoodExample values, including HouseholdLedger.
export function isInheritedChildhoodExample(example) {
  return ["relief", "smithing", "waterJourney", "householdLedger"].includes(example);
}

// A delayed return to the same region may carry the subject of the chosen invitation.
// The caller separately validates that the source scene can actually bind a subject.
export function promisedStoryActivityKeys(when, returnsToWorkshop) {
  const keys = new Set(["reach", "atRest", "after", "performedActivity", "chose"]);
  if (returnsToWorkshop) {
    keys.add("afterDays");
    if (when.subjectFrom && when.chose?.length === 1 && when.subjectFrom === when.after?.[0]
        && when.subjectFrom === when.chose[0].beat) keys.add("subjectFrom");
  }
  return keys;
}
