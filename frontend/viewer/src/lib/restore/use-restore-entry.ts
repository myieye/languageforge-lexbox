import {gt} from 'svelte-i18n-lingui';
import {createEntryOptions} from '$lib/create-entry-options';
import type {IEntry, ILeftOutPart, IRestoredEntry} from '$lib/dotnet-types';
import {LeftOutPartKind} from '$lib/dotnet-types';
import {AppNotification} from '$lib/notifications/notifications';
import {useHistoryService} from '$lib/services/history-service';
import {useViewService} from '$lib/views/view-service.svelte';
import {asString, useWritingSystemService} from '$project/data';
import {useProjectContext} from '$project/project-context.svelte';
import {useOpenNotice} from './open-notice';
import {pt} from '$lib/views/view-text';

function notIn<T extends {id: string}>(restored: T[], parts: T[]): T[] {
  return parts.filter(({id}) => !restored.some(p => p.id === id));
}

/**
 * Restores a deleted entry and tells the user about anything that could not come back.
 * A project without a history (FieldWorks) adds `known` again, the entry as it was last seen.
 */
export function useRestoreEntry(): (entryId: string, known?: IEntry) => Promise<IEntry> {
  const projectContext = useProjectContext();
  const historyService = useHistoryService();
  const viewService = useViewService();
  const writingSystemService = useWritingSystemService();
  const openNotice = useOpenNotice();

  function describe({kind, name}: ILeftOutPart): string {
    const view = viewService.currentView;
    const labels: Record<LeftOutPartKind, string> = {
      [LeftOutPartKind.PartOfSpeech]: pt(gt`Grammatical info.`, gt`Part of speech`, view),
      [LeftOutPartKind.SemanticDomain]: gt`Semantic domain`,
      [LeftOutPartKind.Publication]: gt`Publication`,
      [LeftOutPartKind.ComplexFormType]: gt`Complex form type`,
      [LeftOutPartKind.Component]: gt`Component`,
      [LeftOutPartKind.ComplexForm]: pt(gt`Complex form`, gt`Part of`, view),
      [LeftOutPartKind.VariantOf]: gt`Variant of`,
      [LeftOutPartKind.Variant]: gt`Variant`,
    };
    return line(labels[kind], name);
  }

  function line(label: string, text: string | undefined): string {
    return `${label}: ${text || gt`Untitled`}`;
  }

  /** What was moved or merged into another entry before this one was deleted. It stays there. */
  function describeMoved(known: IEntry, restored: IEntry): string[] {
    const view = viewService.currentView;
    return known.senses.flatMap(sense => {
      const restoredSense = restored.senses.find(({id}) => id === sense.id);
      if (!restoredSense) return line(pt(gt`Sense`, gt`Meaning`, view), writingSystemService.viewFirstGlossOrDef(sense, view));
      return [
        ...notIn(restoredSense.exampleSentences, sense.exampleSentences)
          .map(example => line(gt`Example sentence`, writingSystemService.firstSentenceOrTranslationVal(example))),
        ...notIn(restoredSense.pictures, sense.pictures).map(({caption}) => line(gt`Picture`, Object.values(caption).map(asString).find(Boolean))),
      ];
    });
  }

  /** The backend refuses an entry with a link to something that is gone, so such links stay out. */
  async function recreate(known: IEntry): Promise<IRestoredEntry & {moved?: string[]}> {
    const {api} = projectContext;
    const live = await api.getEntry(known.id);
    if (live) return {entry: live, leftOut: []};

    const linkedIds = [
      ...known.components.map(c => c.componentEntryId),
      ...known.complexForms.map(c => c.complexFormEntryId),
      ...known.variantOf.map(v => v.mainEntryId),
      ...known.variants.map(v => v.variantEntryId),
    ];
    const linked = new Map(await Promise.all([...new Set(linkedIds)].map(async id => [id, await api.getEntry(id)] as const)));
    const exists = (entryId: string, senseId?: string) => {
      const entry = linked.get(entryId);
      return !!entry && (!senseId || entry.senses.some(({id}) => id === senseId));
    };
    const components = known.components.filter(c => exists(c.componentEntryId, c.componentSenseId));
    const complexForms = known.complexForms.filter(c => exists(c.complexFormEntryId));
    const variantOf = known.variantOf.filter(v => exists(v.mainEntryId, v.mainSenseId));
    const variants = known.variants.filter(v => exists(v.variantEntryId));
    const entry = await api.createEntry({...known, components, complexForms, variantOf, variants}, createEntryOptions.restore);
    return {entry, moved: describeMoved(known, entry), leftOut: [
      ...known.components.filter(c => !components.includes(c)).map(c => ({kind: LeftOutPartKind.Component, name: c.componentHeadword})),
      ...known.complexForms.filter(c => !complexForms.includes(c)).map(c => ({kind: LeftOutPartKind.ComplexForm, name: c.complexFormHeadword})),
      ...known.variantOf.filter(v => !variantOf.includes(v)).map(v => ({kind: LeftOutPartKind.VariantOf, name: v.mainHeadword})),
      ...known.variants.filter(v => !variants.includes(v)).map(v => ({kind: LeftOutPartKind.Variant, name: v.variantHeadword})),
    ]};
  }

  return async (entryId, known) => {
    const {entry, leftOut, moved}: Awaited<ReturnType<typeof recreate>> = known && !historyService.loaded ? await recreate(known) : await historyService.restoreEntry(entryId);
    openNotice.dismiss(entryId);
    if (leftOut.length) {
      AppNotification.display(gt`Restored without these, because they no longer exist:`, {
        type: 'warning',
        timeout: 'long',
        description: leftOut.map(describe).join('\n'),
      });
    }
    if (moved?.length) {
      AppNotification.display(pt(gt`Restored without these, because they are in another entry now:`, gt`Restored without these, because they are in another word now:`, viewService.currentView), {
        type: 'warning',
        timeout: 'long',
        description: moved.join('\n'),
      });
    }
    return entry;
  };
}
