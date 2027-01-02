import type {IEntry, IExampleSentence, ISense} from '$lib/dotnet-types';
import type {IEntryComments} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IEntryComments';
import {SubjectType} from '$lib/dotnet-types/generated-types/MiniLcm/Models/SubjectType';
import {hasFlag} from '$lib/feature-flags/feature-flags.svelte';
import type {WritingSystemService} from '$project/data';
import type {View} from '$lib/views/view-data';
import {subscribeLanguageChange} from '$lib/i18n';
import {pt} from '$lib/views/view-text';
import {gt} from 'svelte-i18n-lingui';
import {senseDialogDescription} from '../sense-ref';
import {senseNumbers} from '../sense-numbers';

/** What a conversation is about: a word, or one of its meanings or examples. */
export type CommentSubject = {
  type: SubjectType;
  id: string;
  /** As it is now, so it follows edits and a new order. */
  label: string;
  deleted?: boolean;
};

/**
 * Apps from before comments on meanings and examples count those as unread, but can't show them.
 * So an app that reads them is released first. Delete the flag one release later.
 */
export function canStartAbout(type: SubjectType): boolean {
  return type === SubjectType.Entry || hasFlag('comment-on-meaning');
}

/** Everything in the entry that can be commented on, in the order of the page. */
export function entrySubjects(writingSystemService: WritingSystemService, view: View, entry: IEntry): CommentSubject[] {
  subscribeLanguageChange();
  const numbers = senseNumbers(entry.senses);
  const senses = entry.senses.flatMap((sense, i): CommentSubject[] => [
    {type: SubjectType.Sense, id: sense.id, label: senseDialogDescription(writingSystemService, view, entry, sense.id)!},
    ...sense.exampleSentences.map((example, j) => ({
      type: SubjectType.ExampleSentence,
      id: example.id,
      label: exampleLabel(numbers[i], j + 1, writingSystemService.firstSentenceOrTranslationVal(example)),
    })),
  ]);
  return [{type: SubjectType.Entry, id: entry.id, label: pt(gt`Whole entry`, gt`Whole word`, view)}, ...senses];

  function exampleLabel(n: string, exampleNumber: number, text: string): string {
    return text
      ? pt(gt`Sense ${n}, example ${exampleNumber}: ${text}`, gt`Meaning ${n}, example ${exampleNumber}: ${text}`, view)
      : pt(gt`Sense ${n}, example ${exampleNumber}`, gt`Meaning ${n}, example ${exampleNumber}`, view);
  }
}

export function deletedSense(writingSystemService: WritingSystemService, view: View, sense: ISense): CommentSubject {
  return deletedSubject(view, SubjectType.Sense, sense.id, writingSystemService.viewFirstGlossOrDef(sense, view));
}

export function deletedExample(writingSystemService: WritingSystemService, view: View, example: IExampleSentence): CommentSubject {
  return deletedSubject(view, SubjectType.ExampleSentence, example.id, writingSystemService.firstSentenceOrTranslationVal(example));
}

/** For what nothing more is known about */
export function deletedSubject(view: View, type: SubjectType, id: string, text?: string): CommentSubject {
  subscribeLanguageChange();
  const label = type === SubjectType.ExampleSentence
    ? text ? gt`Deleted example: ${text}` : gt`Deleted example`
    : text
      ? pt(gt`Deleted sense: ${text}`, gt`Deleted meaning: ${text}`, view)
      : pt(gt`Deleted sense`, gt`Deleted meaning`, view);
  return {type, id, label, deleted: true};
}

/** The subjects of the entry, then those that are gone but still have conversations. */
export function commentSubjects(
  writingSystemService: WritingSystemService,
  view: View,
  entry: IEntry,
  {threads, deletedSenses, deletedExamples}: IEntryComments,
): CommentSubject[] {
  const subjects = entrySubjects(writingSystemService, view, entry);
  const known = new Set(subjects.map(({id}) => id));
  for (const subject of [
    ...deletedSenses.map(sense => deletedSense(writingSystemService, view, sense)),
    ...deletedExamples.map(example => deletedExample(writingSystemService, view, example)),
    // Deleted just now, so the list of threads is from before that
    ...threads.map(({subjectType, subjectId}) => deletedSubject(view, subjectType, subjectId)),
  ]) {
    if (known.has(subject.id)) continue;
    known.add(subject.id);
    subjects.push(subject);
  }
  return subjects;
}
