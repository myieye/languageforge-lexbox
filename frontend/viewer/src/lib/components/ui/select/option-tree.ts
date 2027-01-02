/** Describes how the options of a select are nested */
export interface OptionTree<T> {
  /** The option above this one, taken from the select's options. Must not go in circles. */
  parent: (option: T) => T | undefined;
  /** What to call an option in the path to the options below it */
  pathName: (option: T) => string;
}

export interface TreeRow<T> {
  option: T;
  /** From 1, as in aria-level */
  level: number;
  /** From 1, among the options with the same parent */
  position: number;
  setSize: number;
  /** Undefined if there is nothing below it */
  expanded: boolean | undefined;
}

type ChildrenByParent<T> = ReadonlyMap<T | undefined, T[]>;

/** The top level is under `undefined` */
export function groupByParent<T>(options: readonly T[], parent: (option: T) => T | undefined): ChildrenByParent<T> {
  const children = new Map<T | undefined, T[]>();
  for (const option of options) {
    const key = parent(option);
    const siblings = children.get(key);
    if (siblings) siblings.push(option);
    else children.set(key, [option]);
  }
  return children;
}

export function visibleRows<T>(children: ChildrenByParent<T>, isExpanded: (option: T) => boolean): TreeRow<T>[] {
  const rows: TreeRow<T>[] = [];
  function addBelow(parent: T | undefined, level: number) {
    const siblings = children.get(parent) ?? [];
    siblings.forEach((option, index) => {
      const expanded = children.has(option) ? isExpanded(option) : undefined;
      rows.push({option, level, position: index + 1, setSize: siblings.length, expanded});
      if (expanded) addBelow(option, level + 1);
    });
  }
  addBelow(undefined, 1);
  return rows;
}

/** From the top level down to the direct parent */
export function ancestorsOf<T>(option: T, parent: (option: T) => T | undefined): T[] {
  const ancestors: T[] = [];
  for (let next = parent(option); next !== undefined; next = parent(next)) ancestors.unshift(next);
  return ancestors;
}
