/**
 * A small model of how the backend's changes are replayed, to try out the rules for merging before they are written in C#.
 * It is NOT Harmony: it only has the parts that decide who keeps a meaning, an example, a link or a comment.
 * The rules of the existing changes are copied by hand from backend/FwLite/LcmCrdt/Changes and the models' RemoveReference.
 */

export interface Rules {
  /**
   * A move or delete that belongs to a merge does nothing when the other word or meaning is gone, and nothing is
   * deleted that still holds something the merge did not know about
   */
  safe: boolean;
  /** Something that is added to a merged word or meaning goes to where that was merged */
  forward: boolean;
}

interface Part {id: string; deleted: boolean}
export interface Entry extends Part {mergedInto?: string}
export interface Sense extends Part {entryId: string; mergedInto?: string; gloss: string}
export interface Example extends Part {senseId: string}
/** A component or variant link: `from` is the complex form or variant, `to` the component or main entry */
export interface Link extends Part {from: string; to: string; toSense?: string; duplicateOf?: string}
export interface Thread extends Part {subject: string}

export interface State {
  entries: Map<string, Entry>;
  senses: Map<string, Sense>;
  examples: Map<string, Example>;
  links: Map<string, Link>;
  threads: Map<string, Thread>;
}

export type Change =
  // Existing types
  | {type: 'createEntry'; id: string}
  | {type: 'createSense'; id: string; entryId: string; gloss: string}
  | {type: 'createExample'; id: string; senseId: string}
  | {type: 'addLink'; id: string; from: string; to: string; toSense?: string}
  | {type: 'createThread'; id: string; subject: string}
  | {type: 'setGloss'; id: string; gloss: string}
  | {type: 'moveSense'; id: string; entryId: string}
  | {type: 'moveExample'; id: string; senseId: string}
  | {type: 'delete'; id: string}
  /** Undelete also clears where it was merged */
  | {type: 'undelete'; id: string; parent?: string}
  // New types
  /** `links`: all that the merge knew of. One that is still there after the moves is between the two, and goes with the merge. */
  | {type: 'mergeEntry'; id: string; into: string; links: string[]}
  | {type: 'mergeSense'; id: string; into: string; links: string[]}
  /** Changes whichever end is `old`. The other end stays as it is by then. */
  | {type: 'repointLink'; id: string; old: string; into: string}
  | {type: 'moveMergedSense'; id: string; entryId: string}
  | {type: 'moveMergedExample'; id: string; senseId: string}
  | {type: 'moveThread'; id: string; subject: string};

export interface Commit {time: number; device: string; changes: Change[]}

const isLive = (part: Part | undefined): boolean => !!part && !part.deleted;

export function follow(parts: ReadonlyMap<string, Part & {mergedInto?: string}>, id: string): string {
  const seen = new Set<string>();
  let current = id;
  for (;;) {
    const part = parts.get(current);
    if (!part?.deleted || !part.mergedInto || seen.has(current)) return current;
    seen.add(current);
    current = part.mergedInto;
  }
}

export function replay(commits: readonly Commit[], rules: Rules): State {
  const state: State = {entries: new Map(), senses: new Map(), examples: new Map(), links: new Map(), threads: new Map()};
  const {entries, senses, examples, links, threads} = state;
  const entryFor = (id: string) => rules.forward ? follow(entries, id) : id;
  const senseFor = (id: string) => rules.forward ? follow(senses, id) : id;
  const sensesOf = (entryId: string) => [...senses.values()].filter(sense => sense.entryId === entryId && !sense.deleted);
  const examplesOf = (senseId: string) => [...examples.values()].filter(example => example.senseId === senseId && !example.deleted);

  /** Links and comments that the merge did not know about. That includes a new link between the two: whoever made it saw two different words. */
  const hasUnknown = (id: string, known: readonly string[]) =>
    [...links.values()].some(link => !link.deleted && [link.from, link.toSense ?? link.to].includes(id) && !known.includes(link.id))
    || [...threads.values()].some(thread => !thread.deleted && thread.subject === id);

  const duplicateOf = (link: Link) => [...links.values()]
    .find(other => !other.deleted && other.id !== link.id && other.from === link.from && other.to === link.to && other.toSense === link.toSense)?.id;

  function deleteSense(sense: Sense): void {
    sense.deleted = true;
    examplesOf(sense.id).forEach(example => { example.deleted = true; });
    links.forEach(link => { if (link.toSense === sense.id) link.deleted = true; });
  }
  function deleteEntry(entry: Entry): void {
    entry.deleted = true;
    sensesOf(entry.id).forEach(deleteSense);
    links.forEach(link => { if (link.from === entry.id || link.to === entry.id) link.deleted = true; });
  }

  function apply(change: Change): void {
    switch (change.type) {
      case 'createEntry':
        entries.set(change.id, {id: change.id, deleted: false});
        return;
      case 'createSense': {
        const entryId = entryFor(change.entryId);
        senses.set(change.id, {id: change.id, entryId, gloss: change.gloss, deleted: !isLive(entries.get(entryId))});
        return;
      }
      case 'createExample': {
        const senseId = senseFor(change.senseId);
        examples.set(change.id, {id: change.id, senseId, deleted: !isLive(senses.get(senseId))});
        return;
      }
      case 'addLink': {
        const from = entryFor(change.from);
        const toSense = change.toSense && senseFor(change.toSense);
        // As in AddEntryComponentChange, the entry is that of the sense
        const to = (toSense && senses.get(toSense)?.entryId) ?? entryFor(change.to);
        if (isLive(links.get(change.id))) return;
        const isDead = !isLive(entries.get(from)) || !isLive(entries.get(to)) || (!!toSense && !isLive(senses.get(toSense)));
        const link: Link = {id: change.id, from, to, toSense, deleted: false};
        link.duplicateOf = duplicateOf(link);
        link.deleted = isDead || from === to || !!link.duplicateOf;
        links.set(change.id, link);
        return;
      }
      case 'repointLink': {
        const link = links.get(change.id);
        if (!link || link.deleted) return;
        const {from, to, toSense} = link;
        const before = {...link};
        if (toSense === change.old) {
          const into = senseFor(change.into);
          if (rules.safe && !isLive(senses.get(into))) return;
          link.toSense = into;
          link.to = senses.get(into)?.entryId ?? to;
        } else {
          const into = entryFor(change.into);
          if (rules.safe && !isLive(entries.get(into))) return;
          if (from === change.old) link.from = into;
          if (to === change.old && !toSense) link.to = into;
        }
        // Between the two words: left as it is, so that it is still there if the merge can't be done
        if (link.from === link.to) Object.assign(link, before);
        else if (!isLive(entries.get(link.from)) || !isLive(entries.get(link.to)) || (link.duplicateOf = duplicateOf(link))) link.deleted = true;
        return;
      }
      case 'createThread':
        threads.set(change.id, {id: change.id, subject: entries.has(change.subject) ? entryFor(change.subject) : senseFor(change.subject), deleted: false});
        return;
      case 'setGloss': {
        const sense = senses.get(change.id);
        if (sense) sense.gloss = change.gloss;
        return;
      }
      case 'moveSense':
      case 'moveMergedSense': {
        const sense = senses.get(change.id);
        const entryId = entryFor(change.entryId);
        if (!sense) return;
        if (change.type === 'moveMergedSense' && rules.safe && !isLive(entries.get(entryId))) return;
        sense.entryId = entryId;
        if (!sense.deleted && !isLive(entries.get(entryId))) deleteSense(sense);
        // MoveComponentWithSenseChange and MoveVariantWithSenseChange, which are in the same commit
        links.forEach(link => {
          if (link.deleted || link.toSense !== sense.id) return;
          link.to = entryId;
          if (link.from === entryId) link.deleted = true;
        });
        return;
      }
      case 'moveExample':
      case 'moveMergedExample': {
        const example = examples.get(change.id);
        const senseId = senseFor(change.senseId);
        if (!example) return;
        if (change.type === 'moveMergedExample' && rules.safe && !isLive(senses.get(senseId))) return;
        example.senseId = senseId;
        if (!isLive(senses.get(senseId))) example.deleted = true;
        return;
      }
      case 'moveThread': {
        const thread = threads.get(change.id);
        const subject = entries.has(change.subject) ? entryFor(change.subject) : senseFor(change.subject);
        if (thread && (isLive(entries.get(subject)) || isLive(senses.get(subject)))) thread.subject = subject;
        return;
      }
      case 'delete': {
        const entry = entries.get(change.id);
        const sense = senses.get(change.id);
        if (isLive(entry)) deleteEntry(entry!);
        else if (isLive(sense)) deleteSense(sense!);
        else {
          const other = examples.get(change.id) ?? links.get(change.id) ?? threads.get(change.id);
          if (other) other.deleted = true;
        }
        return;
      }
      case 'mergeEntry': {
        const entry = entries.get(change.id);
        const into = entryFor(change.into);
        if (!entry || entry.deleted) return;
        if (rules.safe && (into === entry.id || !isLive(entries.get(into)) || sensesOf(entry.id).length || hasUnknown(entry.id, change.links))) return;
        entry.mergedInto = into;
        deleteEntry(entry);
        return;
      }
      case 'mergeSense': {
        const sense = senses.get(change.id);
        const into = senseFor(change.into);
        if (!sense || sense.deleted) return;
        if (rules.safe && (into === sense.id || !isLive(senses.get(into)) || examplesOf(sense.id).length || hasUnknown(sense.id, change.links))) return;
        sense.mergedInto = into;
        deleteSense(sense);
        return;
      }
      case 'undelete': {
        const part = entries.get(change.id) ?? senses.get(change.id) ?? examples.get(change.id);
        if (!part) return;
        const sense = senses.get(change.id);
        if (sense && change.parent) {
          if (!isLive(entries.get(change.parent))) return;
          sense.entryId = change.parent;
        }
        part.deleted = false;
        delete (part as Entry).mergedInto;
        return;
      }
    }
  }

  for (const commit of [...commits].sort((a, b) => a.time - b.time || a.device.localeCompare(b.device))) commit.changes.forEach(apply);
  return state;
}

let nextId = 0;
export const newId = (prefix: string): string => `${prefix}${++nextId}`;

/** What the app writes, in one commit, when someone merges `source` into `target` as they see them now */
export function mergeChanges(state: State, source: string, target: string, combine: ReadonlyMap<string, string> = new Map()): Change[] {
  const live = <T extends Part>(parts: Map<string, T>) => [...parts.values()].filter(part => !part.deleted);
  const threadsOn = (subject: string) => live(state.threads).filter(thread => thread.subject === subject);
  const changes: Change[] = [];
  for (const sense of live(state.senses).filter(({entryId}) => entryId === source)) {
    const into = combine.get(sense.id);
    // Moved first in any case, so that it is with the target if the combining can't be done
    changes.push({type: 'moveMergedSense', id: sense.id, entryId: target});
    if (!into) continue;
    for (const example of live(state.examples).filter(({senseId}) => senseId === sense.id)) changes.push({type: 'moveMergedExample', id: example.id, senseId: into});
    for (const link of live(state.links).filter(({toSense}) => toSense === sense.id)) changes.push({type: 'repointLink', id: link.id, old: sense.id, into});
    for (const thread of threadsOn(sense.id)) changes.push({type: 'moveThread', id: thread.id, subject: into});
    changes.push({type: 'setGloss', id: into, gloss: `${state.senses.get(into)!.gloss}+${sense.gloss}`});
    changes.push({type: 'mergeSense', id: sense.id, into, links: live(state.links).filter(({toSense}) => toSense === sense.id).map(({id}) => id)});
  }
  for (const link of live(state.links)) {
    if (link.from === source || (link.to === source && !link.toSense)) changes.push({type: 'repointLink', id: link.id, old: source, into: target});
  }
  for (const thread of threadsOn(source)) changes.push({type: 'moveThread', id: thread.id, subject: target});
  changes.push({type: 'mergeEntry', id: source, into: target, links: live(state.links).filter(link => link.from === source || link.to === source).map(({id}) => id)});
  return changes;
}

/** Undo from what the merge's commit says, how it was before that commit, and how it is now. Later edits stay. */
export function undoChanges(state: State, before: State, merge: readonly Change[]): Change[] {
  const last = merge.at(-1);
  if (last?.type !== 'mergeEntry') throw new Error('Not a merge');
  const entry = state.entries.get(last.id);
  if (!entry?.deleted || !entry.mergedInto) return [];
  const changes: Change[] = [{type: 'undelete', id: entry.id}];
  for (const change of merge) {
    if (change.type === 'moveMergedSense') {
      const sense = state.senses.get(change.id);
      if (!sense) continue;
      if (!sense.deleted) changes.push({type: 'moveMergedSense', id: sense.id, entryId: entry.id});
      else if (sense.mergedInto) changes.push({type: 'undelete', id: sense.id, parent: entry.id});
    } else if (change.type === 'moveMergedExample') {
      const from = merge.find(other => other.type === 'mergeSense' && other.into === change.senseId)?.id;
      // Of several meanings that were combined into one, the history says which one an example is from; the model leaves it at the first
      if (from && isLive(state.examples.get(change.id))) changes.push({type: 'moveMergedExample', id: change.id, senseId: from});
    }
  }
  // Also links that the merge did not know: the history knows them by now
  const combined = new Map(merge.flatMap(change => change.type === 'mergeSense' ? [[change.id, change.into] as const] : []));
  for (const old of [...before.links.values()].filter(link => !link.deleted)) {
    const sense = old.toSense && combined.has(old.toSense) ? old.toSense : undefined;
    if (!sense && old.from !== entry.id && old.to !== entry.id) continue;
    // Adding a deleted link again under its own id brings it back
    if (!isLive(state.links.get(old.id))) changes.push({type: 'addLink', id: old.id, from: old.from, to: old.to, toSense: old.toSense});
    else {
      if (sense) changes.push({type: 'repointLink', id: old.id, old: combined.get(sense)!, into: sense});
      if (old.from === entry.id || (old.to === entry.id && !old.toSense)) changes.push({type: 'repointLink', id: old.id, old: last.into, into: entry.id});
    }
  }
  return changes;
}
