import type {DuplicateSet} from './duplicate-sets';

/** 'different': somebody said that they aren't duplicates */
export type DuplicateStatus = 'check' | 'later' | 'different';
type Marks = Pick<DuplicateSet, 'marks'>;

const prefixes = {different: 'd:', later: 'l:'};

export function toDecision({marks}: Marks, status: keyof typeof prefixes): string {
  return prefixes[status] + marks.join('.');
}

function marksOf(decision: string): string[] {
  return decision.slice(2).split('.');
}

/** Also a decision about a larger set, from before one of its words was deleted or merged */
export function isAbout(decision: string, {marks}: Marks): boolean {
  const decided = marksOf(decision);
  return marks.every(mark => decided.includes(mark));
}

/** Finds the decision about a set without going through all of them each time */
export function readDecisions(decisions: readonly string[]): (set: Marks) => DuplicateStatus {
  const byMark = new Map<string, string[]>();
  for (const decision of decisions) {
    for (const mark of marksOf(decision)) byMark.set(mark, [...byMark.get(mark) ?? [], decision]);
  }
  return set => {
    const found = byMark.get(set.marks[0])?.filter(decision => isAbout(decision, set)) ?? [];
    if (found.some(decision => decision.startsWith(prefixes.different))) return 'different';
    return found.length ? 'later' : 'check';
  };
}
