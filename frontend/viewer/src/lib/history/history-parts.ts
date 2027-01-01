import type {IDeletedParts, IEntry} from '$lib/dotnet-types';
import type {View} from '$lib/views/view-data';
import {pt} from '$lib/views/view-text';
import type {WritingSystemService} from '$project/data';
import {gt} from 'svelte-i18n-lingui';

export interface HistoryPart {
  id: string;
  label: string;
  text: string;
  isExample?: boolean;
  isDeleted?: boolean;
}

/** What belongs to a word but has a history of its own */
export function historyParts(entry: IEntry, writingSystems: WritingSystemService, view: View): HistoryPart[] {
  return entry.senses.flatMap((sense, i) => {
    const number = i + 1;
    return [
      {id: sense.id, label: pt(gt`Sense ${number}`, gt`Meaning ${number}`, view), text: writingSystems.firstDefOrGlossVal(sense)},
      ...sense.exampleSentences.map((example, j) => {
        const exampleNumber = j + 1;
        return {id: example.id, label: gt`Example ${exampleNumber}`, text: writingSystems.firstSentenceOrTranslationVal(example), isExample: true};
      }),
    ];
  });
}

/** What was deleted from a word. It has no number any more */
export function deletedHistoryParts({senses, exampleSentences}: IDeletedParts, writingSystems: WritingSystemService, view: View): HistoryPart[] {
  return [
    ...senses.map(sense => ({id: sense.id, label: pt(gt`Sense`, gt`Meaning`, view), text: writingSystems.firstDefOrGlossVal(sense), isDeleted: true})),
    ...exampleSentences.map(example => ({id: example.id, label: gt`Example`, text: writingSystems.firstSentenceOrTranslationVal(example), isExample: true, isDeleted: true})),
  ];
}
