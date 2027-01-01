import type {IEntry, IWritingSystem} from '$lib/dotnet-types';
import {gt} from 'svelte-i18n-lingui';
import type {ReadonlyDeep} from 'type-fest';

type Word = ReadonlyDeep<Pick<IEntry, 'lexemeForm' | 'citationForm' | 'senses'>>;
type Vernacular = readonly Pick<IWritingSystem, 'wsId' | 'isAudio'>[];

export function recordingsOf(entry: Word, vernacular: Vernacular): string[] {
  const audio = vernacular.filter((ws) => ws.isAudio);
  return [...new Set(audio.flatMap((ws) => [entry.citationForm[ws.wsId], entry.lexemeForm[ws.wsId]]))].filter(Boolean);
}

/** What a word without any text has instead. A recording says more than a photo. */
export function unwrittenKind(entry: Word, vernacular: Vernacular): 'recording' | 'photo' | undefined {
  if (recordingsOf(entry, vernacular).length) return 'recording';
  return entry.senses.some((sense) => sense.pictures?.length) ? 'photo' : undefined;
}

/** The photo that a row shows for the word */
export function photoOf(entry: Word): string | undefined {
  return entry.senses.flatMap((sense) => sense.pictures ?? []).find((picture) => picture.mediaUri)?.mediaUri;
}

/** For a message, which can't show the photo */
export function unwrittenName(entry: Word, vernacular: Vernacular): string {
  return unwrittenKindName(unwrittenKind(entry, vernacular));
}

export function unwrittenKindName(kind: 'recording' | 'photo' | undefined): string {
  return kind === 'recording' ? gt`Recorded word` : kind === 'photo' ? gt`Photo without a word` : gt`Untitled`;
}
