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
