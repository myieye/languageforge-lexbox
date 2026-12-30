<script lang="ts">
  import EntryOrSensePicker, { type EntrySenseSelection } from '../EntryOrSensePicker.svelte';
  import { randomId } from '$lib/utils';
  import EntryOrSenseItemList from '../EntryOrSenseItemList.svelte';
  import {Button} from '$lib/components/ui/button';
  import type { IEntry, ISense, IComplexFormComponent } from '$lib/dotnet-types';
  import {useWritingSystemService} from '$project/data';
  import {t} from 'svelte-i18n-lingui';
  import {pt} from '$lib/views/view-text';
  import {useViewService} from '$lib/views/view-service.svelte';
  import type {ReadonlyDeep} from 'type-fest';
  import {useLinkedEntries} from '../linked-entries.svelte';
  import {linkLabel, senseLabelInEntry} from '../sense-ref';

  type Props = {
    value: IComplexFormComponent[];
    readonly: boolean;
    entry: ReadonlyDeep<IEntry>;
    onchange: (value: IComplexFormComponent[]) => void;
  }

  let {
    value = $bindable(),
    readonly,
    entry,
    onchange,
  }: Props = $props();

  const writingSystemService = useWritingSystemService();
  const viewService = useViewService();
  const linkedEntries = useLinkedEntries(() => value.map(c => c.componentEntryId));

  function componentLabel(component: IComplexFormComponent): string | undefined {
    const componentEntry = linkedEntries.get(component.componentEntryId);
    if (!componentEntry) return component.componentHeadword;
    return linkLabel(
      writingSystemService.viewBestHeadwordWithHomograph(componentEntry, viewService.currentView),
      senseLabelInEntry(writingSystemService, viewService.currentView, componentEntry, component.componentSenseId),
    );
  }

  function addComponent(selection: EntrySenseSelection) {
    const component: IComplexFormComponent = {
      id: randomId(),
      complexFormEntryId: entry.id,
      complexFormHeadword: writingSystemService.firstHeadword(entry),
      componentEntryId: selection.entry.id,
      componentSenseId: selection.sense?.id,
      componentHeadword: writingSystemService.firstHeadword(selection.entry),
    };
    value = [...value, component];
    onchange?.(value);
  }

  function disableEntry(e: IEntry): false | { disableSenses?: true, reason: string } {
    if (e.id === entry.id) return { reason: pt($t`Current entry`, $t`Current word`, viewService.currentView), disableSenses: true };
    if (entry.components.some((c) => c.componentEntryId === e.id && !c.componentSenseId)) return { reason: $t`Component` };
    if (entry.complexForms.some((cf) => cf.complexFormEntryId === e.id)) return { reason: pt($t`Complex form`, $t`Whole word`, viewService.currentView), disableSenses: true };
    return false;
  }

  function disableSense(s: ISense, e: IEntry): false | string {
    if (entry.components.some((c) => c.componentEntryId === e.id && c.componentSenseId === s.id)) return $t`Component`;
    return false;
  }

  const title = $derived($t`Link a component`);
  const pickerDescription = $derived.by(() => {
    const view = viewService.currentView;
    const headword = writingSystemService.viewBestHeadwordWithHomograph(entry, view) || $t`Untitled`;
    return pt($t`The entry or sense you select becomes a component of ${headword}.`, $t`The word or meaning you select becomes part of ${headword}.`, view);
  });
</script>

<EntryOrSenseItemList bind:items={value} {readonly} orderable {onchange} getEntryId={(e) => e.componentEntryId} getHeadword={componentLabel}>
  {#snippet actions()}
    <EntryOrSensePicker {title} description={pickerDescription} pick={(e) => addComponent(e)}
      {disableEntry} {disableSense}>
      {#snippet trigger({ props })}
        <Button {...props} icon="i-mdi-plus" size="xs">
          {title}
        </Button>
      {/snippet}
    </EntryOrSensePicker>
  {/snippet}
</EntryOrSenseItemList>
