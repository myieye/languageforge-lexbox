import {useMorphTypesService, morphTypeLabel} from '$project/data/morph-types.svelte';
import {usePartsOfSpeech, useWritingSystemService} from '$project/data';
import type {IEntry, MorphTypeKind} from '$lib/dotnet-types';
import {entityConfig, type FieldData} from '$lib/views/entity-config';
import {useViewService} from '$lib/views/view-service.svelte';
import {pt, tvt} from '$lib/views/view-text';
import {gt} from 'svelte-i18n-lingui';
import {get} from 'svelte/store';
import {isAudio, type MergeConflict} from './merge-plan';

/** How the merge screens name words, fields and values. Reads runes, so use it in markup or $derived. */
export function useMergeLabels() {
  const writingSystemService = useWritingSystemService();
  const viewService = useViewService();
  const partsOfSpeech = usePartsOfSpeech();
  const morphTypes = useMorphTypesService();

  return {
    word(entry: IEntry): string {
      return writingSystemService.viewBestHeadwordWithHomograph(entry, viewService.currentView) || gt`Untitled`;
    },
    field(conflict: MergeConflict): string {
      if (conflict.field === 'customField') return gt`Custom field`;
      const fields = {...entityConfig.entry, ...entityConfig.sense} as unknown as Record<string, FieldData>;
      return pt(get(tvt)(fields[conflict.field].label), viewService.currentView);
    },
    writingSystem(wsId: string | undefined): string {
      if (!wsId) return '';
      const ws = writingSystemService.allWritingSystems().find(other => other.wsId === wsId);
      return ws?.name || ws?.abbreviation || wsId;
    },
    value(conflict: MergeConflict, side: 'target' | 'source'): string {
      const value = conflict[side];
      if (!value) return gt`Leave blank`;
      if (conflict.field === 'partOfSpeechId') return partsOfSpeech.current.find(pos => pos.id === value)?.label ?? gt`Unknown`;
      if (conflict.field === 'morphType') {
        const type = morphTypes.byKind(value as MorphTypeKind);
        return type ? morphTypeLabel(type, writingSystemService) : value;
      }
      return conflict.wsId && isAudio(conflict.wsId) ? gt`Recording` : value;
    },
  };
}
