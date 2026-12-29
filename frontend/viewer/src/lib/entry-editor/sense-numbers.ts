export type NumberedSense = {id: string; parentSenseId?: string};

/**
 * The numbers of an entry's senses, in the given order: 1, 1.1, 1.2, 2, as in FieldWorks.
 * A parent only counts if its subsenses directly follow it. FW Lite can move and delete senses before FieldWorks' tree
 * is copied again, so any other sense is numbered as a top level sense. SenseNumbers.cs does the same.
 */
export function senseNumbers(senses: readonly NumberedSense[]): string[] {
  const path: {id: string; number: string; children: number}[] = [];
  let topLevelCount = 0;
  return senses.map(sense => {
    while (path.length && path[path.length - 1].id !== sense.parentSenseId) path.pop();
    const parent = path.at(-1);
    const number = parent ? `${parent.number}.${++parent.children}` : `${++topLevelCount}`;
    path.push({id: sense.id, number, children: 0});
    return number;
  });
}

/** How many senses the numbered sense is under: 0 for "2", 1 for "2.1". */
export function senseDepth(number: string): number {
  return number.split('.').length - 1;
}
