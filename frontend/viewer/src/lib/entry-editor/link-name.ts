import {homographSubscript} from '$lib/components/dictionary/homograph-subscript';
import type {IEntry, ISense} from '$lib/dotnet-types';
import {showsField} from '$lib/views/view-data';
import {useViewService} from '$lib/views/view-service.svelte';
import {usePartsOfSpeech, useWritingSystemService} from '$project/data';
import type {ReadonlyDeep} from 'type-fest';
import {senseInEntry} from './sense-ref';

/** What a link to an entry or sense shows. Always read from the linked entry as it is now, never stored on the link. */
export type LinkName = {
  headword?: string;
  /** In subscript digits */
  homograph?: string;
  /** Only when the entry has several senses */
  senseNumber?: number;
  partOfSpeech?: string;
  gloss?: string;
};

export type LinkSegment = {text: string; kind: 'headword' | 'partOfSpeech' | 'gloss' | 'fixed'};

/** "nyumba₂ (2 · Noun · house)", or whichever parts exist, cut into pieces that LinkLabel.svelte styles */
export function linkSegments(name: LinkName): LinkSegment[] {
  const {headword, homograph, senseNumber, partOfSpeech, gloss} = name;
  const sense: LinkSegment[] = [
    {text: senseNumber?.toString() ?? '', kind: 'fixed' as const},
    {text: partOfSpeech ?? '', kind: 'partOfSpeech' as const},
    {text: gloss ?? '', kind: 'gloss' as const},
  ].filter(({text}) => text).flatMap((part, i) => i ? [{text: ' · ', kind: 'fixed'}, part] : [part]);
  if (!headword) return sense;
  return [
    {text: headword, kind: 'headword'},
    ...(homograph ? [{text: homograph, kind: 'fixed' as const}] : []),
    ...(sense.length ? [{text: ' (', kind: 'fixed' as const}, ...sense, {text: ')', kind: 'fixed' as const}] : []),
  ];
}

export function linkText(name: LinkName): string {
  return linkSegments(name).map(({text}) => text).join('');
}

/** Names the entries and senses that links point to. Call during component init. */
export function useLinkNames() {
  const writingSystemService = useWritingSystemService();
  const viewService = useViewService();
  const partsOfSpeech = usePartsOfSpeech();

  function partOfSpeech({partOfSpeechId, partOfSpeech}: ReadonlyDeep<ISense>): string | undefined {
    if (!partOfSpeechId || !showsField(viewService.currentView, 'partOfSpeechId')) return undefined;
    // The sense's own copy covers one that a sync brought after the list was loaded
    return partsOfSpeech.current.find(({id}) => id === partOfSpeechId)?.label
      ?? (partOfSpeech && partsOfSpeech.getLabel(partOfSpeech));
  }

  function senseName(entry: ReadonlyDeep<IEntry>, senseId: string | undefined): LinkName {
    const found = senseInEntry(entry, senseId);
    if (typeof found !== 'object') return {};
    return {
      senseNumber: found.number,
      partOfSpeech: partOfSpeech(found.sense),
      gloss: writingSystemService.viewFirstGlossOrDef(found.sense, viewService.currentView),
    };
  }

  function linkName(entry: ReadonlyDeep<IEntry>, senseId?: string): LinkName {
    const headword = writingSystemService.viewBestHeadword(entry, viewService.currentView);
    return {
      headword,
      homograph: headword && homographSubscript(entry.homographNumber),
      ...senseName(entry, senseId),
    };
  }

  return {linkName, senseName};
}
