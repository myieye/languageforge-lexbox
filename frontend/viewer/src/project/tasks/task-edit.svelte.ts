import type {IEntry, IExampleSentence, ISense} from '$lib/dotnet-types';
import type {ReadonlyDeep} from 'type-fest';
import type {TaskSubject} from './subject.svelte';

type Entry = ReadonlyDeep<IEntry>;
/** What a task edits: an entry, a sense or an example. */
export type SubjectObject = IEntry | ISense | IExampleSentence;

export function objectOf(subject: TaskSubject): SubjectObject {
  return subject.exampleSentence ?? subject.sense ?? subject.entry;
}

/** The subject's object as it is in `entry`; undefined for a new sense or example that isn't in there yet. */
export function findObject(entry: Entry, {sense, exampleSentence}: TaskSubject): ReadonlyDeep<SubjectObject> | undefined {
  if (!sense) return entry;
  const found = entry.senses.find((s) => s.id === sense.id);
  return exampleSentence ? found?.exampleSentences.find((e) => e.id === exampleSentence.id) : found;
}

/** `entry` with the subject as it is on screen. */
export function withSubject(entry: Entry, subject: TaskSubject): Entry {
  const {sense, exampleSentence} = subject;
  if (!sense) return $state.snapshot(subject.entry);
  if (!exampleSentence) return {...entry, senses: put(entry.senses, $state.snapshot(sense))};
  return {
    ...entry,
    senses: entry.senses.map((s) =>
      s.id === sense.id ? {...s, exampleSentences: put(s.exampleSentences, $state.snapshot(exampleSentence))} : s,
    ),
  };
}

function put<T extends {id: string}>(list: readonly T[], item: T): T[] {
  return list.some(({id}) => id === item.id) ? list.map((i) => (i.id === item.id ? item : i)) : [...list, item];
}
