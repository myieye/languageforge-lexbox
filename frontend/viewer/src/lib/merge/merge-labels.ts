import {unwrittenName} from '$lib/components/dictionary/unwritten-word';
import {useMorphTypesService, morphTypeLabel} from '$project/data/morph-types.svelte';
import {hasSentence} from '$lib/utils/example-sentence';
import {asString, useCustomFieldDefinitions, usePartsOfSpeech, useWritingSystemService} from '$project/data';
import type {IEntry, ISense, MorphTypeKind} from '$lib/dotnet-types';
import {entityConfig} from '$lib/views/entity-config';
import {useViewService} from '$lib/views/view-service.svelte';
import {pt, tvt} from '$lib/views/view-text';
import {gPlural, gt} from 'svelte-i18n-lingui';
import {get} from 'svelte/store';
import {isAudioWs} from '$lib/utils/media-filename';
import {directionFor, type TextDirection} from '$lib/writing-system/text-direction';
import type {Keep, MergeConflict} from './merge-plan';

/** The writing system of one of the two values */
export function wsIdOf(conflict: MergeConflict, side: Keep): string | undefined {
  return side === 'source' ? conflict.sourceWsId ?? conflict.wsId : conflict.wsId;
}

/** How the merge screens name words, fields and values. Reads runes, so use it in markup or $derived. */
export function useMergeLabels() {
  const writingSystemService = useWritingSystemService();
  const viewService = useViewService();
  const partsOfSpeech = usePartsOfSpeech();
  const morphTypes = useMorphTypesService();
  const customFields = useCustomFieldDefinitions();

  return {
    word(entry: IEntry): string {
      return writingSystemService.viewBestHeadwordWithHomograph(entry, viewService.currentView) || unwrittenName(entry, writingSystemService.vernacular);
    },
    /** How much a word holds */
    sizes({senses, components, complexForms, variantOf, variants}: IEntry): string {
      const examples = senses.reduce((sum, sense) => sum + sense.exampleSentences.filter(hasSentence).length, 0);
      const pictures = senses.reduce((sum, sense) => sum + (sense.pictures?.length ?? 0), 0);
      const links = components.length + complexForms.length + variantOf.length + variants.length;
      return [
        pt(gPlural(senses.length, {one: '# sense', other: '# senses'}), gPlural(senses.length, {one: '# meaning', other: '# meanings'}), viewService.currentView),
        examples && gPlural(examples, {one: '# example', other: '# examples'}),
        pictures && gPlural(pictures, {one: '# picture', other: '# pictures'}),
        links && gPlural(links, {one: '# linked word', other: '# linked words'}),
      ].filter(Boolean).join(' · ');
    },
    field(conflict: Pick<MergeConflict, 'field' | 'customFieldId'>): string {
      if (conflict.field === 'customField') return customFields.current.find(({id}) => id === conflict.customFieldId)?.label ?? gt`Custom field`;
      const fields = {...entityConfig.entry, ...entityConfig.sense};
      return pt(get(tvt)(fields[conflict.field].label), viewService.currentView);
    },
    /** The value that wasn't chosen */
    notChosen(conflict: MergeConflict): {text: string; wsId?: string} {
      const side = conflict.keep === 'target' ? 'source' : 'target';
      return {text: this.value(conflict, side), wsId: wsIdOf(conflict, side)};
    },
    /** What an entry or sense has in its custom fields */
    customTexts(of: Pick<IEntry | ISense, 'customFields'>) {
      return Object.entries(of.customFields?.texts ?? {}).flatMap(([customFieldId, texts]) => Object.entries(texts)
        .map(([wsId, text]) => ({field: 'customField' as const, customFieldId, wsId, text: isAudioWs(wsId) ? gt`Recording` : asString(text)}))
        .filter(({text}) => text));
    },
    writingSystem(wsId: string | undefined): string {
      if (!wsId) return '';
      const ws = writingSystemService.allWritingSystems().find(other => other.wsId === wsId);
      return ws?.name || ws?.abbreviation || wsId;
    },
    direction(wsId: string | undefined): TextDirection {
      return directionFor(writingSystemService.allWritingSystems().find(ws => ws.wsId === wsId));
    },
    value(conflict: MergeConflict, side: 'target' | 'source'): string {
      const value = conflict[side];
      if (!value) return gt`Leave blank`;
      if (conflict.field === 'partOfSpeechId') return partsOfSpeech.current.find(pos => pos.id === value)?.label ?? gt`Unknown`;
      if (conflict.field === 'morphType') {
        const type = morphTypes.byKind(value as MorphTypeKind);
        return type ? morphTypeLabel(type, writingSystemService) : value;
      }
      const wsId = wsIdOf(conflict, side);
      return wsId && isAudioWs(wsId) ? gt`Recording` : value;
    },
  };
}
