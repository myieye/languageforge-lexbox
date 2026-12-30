export type NumberedSense = {id: string; parentSenseId?: string};

/**
 * The index of each sense's parent in the list, or -1. A parent only counts if its subsenses directly follow it. FW Lite can move and
 * delete senses before FieldWorks' tree is copied again, so any other sense is a top level sense. SenseNumbers.cs does the same.
 */
function parentIndexes(senses: readonly NumberedSense[]): number[] {
  const path: number[] = [];
  return senses.map((sense, i) => {
    while (path.length && senses[path[path.length - 1]].id !== sense.parentSenseId) path.pop();
    const parent = path.at(-1) ?? -1;
    path.push(i);
    return parent;
  });
}

/** The numbers of an entry's senses, in the given order: 1, 1.1, 1.2, 2, as in FieldWorks. */
export function senseNumbers(senses: readonly NumberedSense[]): string[] {
  const numbers: string[] = [];
  const childCounts = new Map<number, number>();
  for (const parent of parentIndexes(senses)) {
    const count = (childCounts.get(parent) ?? 0) + 1;
    childCounts.set(parent, count);
    numbers.push(parent < 0 ? `${count}` : `${numbers[parent]}.${count}`);
  }
  return numbers;
}

/** How many senses the numbered sense is under: 0 for "2", 1 for "2.1". */
export function senseDepth(number: string): number {
  return number.split('.').length - 1;
}

/** The senses with the same parent, itself included. It can only be moved among these: FieldWorks owns the tree. */
export function senseSiblings<T extends NumberedSense>(senses: readonly T[], sense: T): T[] {
  const parents = parentIndexes(senses);
  const parent = parents[senses.indexOf(sense)];
  return senses.filter((_, i) => parents[i] === parent);
}

/** The senses in their new order after moving one, with its subsenses, to a place among its siblings. */
export function moveSenseTo<T extends NumberedSense>(senses: readonly T[], sense: T, siblingIndex: number): T[] {
  const parents = parentIndexes(senses);
  const parent = parents[senses.indexOf(sense)];
  const siblings = senseSiblings(senses, sense).filter(s => s !== sense);
  siblings.splice(siblingIndex, 0, sense);

  function withSubsenses(index: number): T[] {
    return [senses[index], ...senses.flatMap((_, i) => parents[i] === index ? withSubsenses(i) : [])];
  }
  const moved = siblings.flatMap(s => withSubsenses(senses.indexOf(s)));
  return [...senses.slice(0, parent + 1), ...moved, ...senses.slice(parent + 1 + moved.length)];
}
