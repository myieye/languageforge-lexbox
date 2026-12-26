/** How many of `types` are ticked, and what their group's checkbox shows. */
export function typeSelection(selected: readonly string[], types: readonly string[]): {count: number, state: boolean | 'some'} {
  const count = types.filter((type) => selected.includes(type)).length;
  return {count, state: count === 0 ? false : count === types.length ? true : 'some'};
}

/**
 * Ticks `types`, or unticks them if all are ticked. Ticking everything there is gives an empty selection, which means
 * no filter: otherwise changes of a type that isn't in the list yet would stay hidden.
 */
export function toggleTypes(selected: readonly string[], types: readonly string[], allTypes: readonly string[]): string[] {
  const untick = typeSelection(selected, types).state === true;
  const others = selected.filter((type) => !types.includes(type));
  const next = untick ? others : [...others, ...types];
  return typeSelection(next, allTypes).state === true ? [] : next;
}
