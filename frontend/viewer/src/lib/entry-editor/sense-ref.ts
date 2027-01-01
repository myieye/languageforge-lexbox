import type {IEntry, ISense} from '$lib/dotnet-types';
import type {WritingSystemService} from '$project/data';
import type {View} from '$lib/views/view-data';
import type {ReadonlyDeep} from 'type-fest';
import {gt} from 'svelte-i18n-lingui';
import {pt} from '$lib/views/view-text';
import {subscribeLanguageChange} from '$lib/i18n';
import {unwrittenKind, unwrittenKindName} from '$lib/components/dictionary/unwritten-word';
import {senseNumbers, type NumberedSense} from './sense-numbers';

/**
 * A sense of an entry, with its number like 2 or 1.2 (only when the entry has several).
 * 'deleted' when the entry is live but no longer has the sense; undefined when there's no sense id or the
 * entry is gone (a deleted entry's snapshot has no senses).
 */
export function senseInEntry<S extends NumberedSense>(
  entry: {deletedAt?: string; senses?: readonly S[]} | undefined,
  senseId: string | undefined,
): {sense: S; number?: string} | 'deleted' | undefined {
  if (!senseId || !entry || entry.deletedAt) return undefined;
  const senses = entry.senses ?? [];
  const index = senses.findIndex(s => s.id === senseId);
  if (index < 0) return 'deleted';
  return {sense: senses[index], number: senses.length > 1 ? senseNumbers(senses)[index] : undefined};
}

/**
 * How a sense is named everywhere: "2 · house", just "house" for an entry's only sense, just "2" without text.
 * The dot keeps the number apart from a gloss that starts with a digit ("2 · 2SG").
 */
export function formatSenseLabel(number: string | undefined, text: string | undefined): string | undefined {
  return [number, text].filter(Boolean).join(' · ') || undefined;
}

/** {@link formatSenseLabel} with the gloss or else the definition, preferring the view's. */
export function senseLabel(
  writingSystemService: WritingSystemService,
  view: View,
  {sense, number}: {sense: ReadonlyDeep<ISense>; number?: string},
): string | undefined {
  const text = writingSystemService.viewFirstGlossOrDef(sense, view);
  return formatSenseLabel(number, text);
}

/** The {@link senseLabel} of one of the entry's senses; undefined when the entry doesn't have it. */
export function senseLabelInEntry(
  writingSystemService: WritingSystemService,
  view: View,
  entry: {deletedAt?: string; senses?: readonly ReadonlyDeep<ISense>[]},
  senseId: string | undefined,
): string | undefined {
  const found = senseInEntry(entry, senseId);
  return typeof found === 'object' ? senseLabel(writingSystemService, view, found) : undefined;
}

export type LinkLabelParts = {headword?: string; number?: string; partOfSpeech?: string; text?: string};

/** {@link unwrittenKindName}, but nothing for a word that has neither a recording nor a photo */
function unwrittenLabel(entry: ReadonlyDeep<IEntry>, {vernacular}: WritingSystemService): string | undefined {
  const kind = unwrittenKind(entry, vernacular);
  return kind && unwrittenKindName(kind);
}

/** What a link to an entry, or to one of its senses, shows. The part of speech only if the view has that field. */
export function linkLabelParts(
  writingSystemService: WritingSystemService,
  view: View,
  entry: ReadonlyDeep<IEntry>,
  senseId: string | undefined,
): LinkLabelParts {
  const headword = writingSystemService.viewBestHeadwordWithHomograph(entry, view) || unwrittenLabel(entry, writingSystemService);
  const found = senseInEntry(entry, senseId);
  if (typeof found !== 'object') return {headword};
  const {sense, number} = found;
  const showPartOfSpeech = view.senseFields.some(f => f.fieldId === 'partOfSpeechId' && f.show);
  return {
    headword,
    number,
    partOfSpeech: showPartOfSpeech && sense.partOfSpeech
      ? writingSystemService.pickBestAlternative(sense.partOfSpeech.name, 'analysis').trim() || undefined
      : undefined,
    text: writingSystemService.viewFirstGlossOrDef(sense, view) || undefined,
  };
}

/** "nyumba₂ (2 · Noun · house)", or whichever parts exist. LinkLabel.svelte is the same with markup. */
export function linkLabel({headword, number, partOfSpeech, text}: LinkLabelParts): string | undefined {
  const sense = [number, partOfSpeech, text].filter(Boolean).join(' · ');
  return headword && sense ? `${headword} (${sense})` : headword || sense || undefined;
}

/** "Sense 2: house", numbered like the sense headers, for a dialog that adds something to the sense. */
export function senseDialogDescription(
  writingSystemService: WritingSystemService,
  view: View,
  entry: {senses: readonly ReadonlyDeep<ISense>[]},
  senseId: string | undefined,
): string | undefined {
  subscribeLanguageChange();
  const index = entry.senses.findIndex(s => s.id === senseId);
  if (index < 0) return undefined;
  const n = senseNumbers(entry.senses)[index];
  const gloss = writingSystemService.viewFirstGlossOrDef(entry.senses[index], view);
  return gloss
    ? pt(gt`Sense ${n}: ${gloss}`, gt`Meaning ${n}: ${gloss}`, view)
    : pt(gt`Sense ${n}`, gt`Meaning ${n}`, view);
}
