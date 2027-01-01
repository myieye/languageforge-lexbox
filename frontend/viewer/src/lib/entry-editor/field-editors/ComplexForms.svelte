<script lang="ts">
  import {unwrittenName} from '$lib/components/dictionary/unwritten-word';
  import EntryOrSensePicker, {type EntrySenseSelection} from '../EntryOrSensePicker.svelte';
  import {randomId} from '$lib/utils';
  import EntryOrSenseItemList from '../EntryOrSenseItemList.svelte';
  import type {IEntry, IComplexFormComponent, ISense} from '$lib/dotnet-types';
  import {useWritingSystemService} from '$project/data';
  import {Button} from '$lib/components/ui/button';
  import {t} from 'svelte-i18n-lingui';
  import {pt} from '$lib/views/view-text';
  import {useViewService} from '$lib/views/view-service.svelte';
  import type {ReadonlyDeep} from 'type-fest';
  import {linkLabel, linkLabelParts} from '../sense-ref';
  import {useLinkedEntries} from '../linked-entries.svelte';
  import {useRefuseLink} from '../link-loops';

  type Props = {
    /** All of the entry's complex forms; only the ones linked to `sense` (or, without it, to the whole entry) are shown */
    value: IComplexFormComponent[];
    readonly: boolean;
    entry: ReadonlyDeep<IEntry>;
    sense?: ReadonlyDeep<ISense>;
    onchange: (value: IComplexFormComponent[]) => void;
  }

  let {
    value = $bindable(),
    readonly,
    entry,
    sense,
    onchange,
  }: Props = $props();

  let writingSystemService = useWritingSystemService();
  const viewService = useViewService();
  const refuseLink = useRefuseLink();
  const linkedEntries = useLinkedEntries(() => value.map(cf => cf.complexFormEntryId));

  function isShownHere(cf: IComplexFormComponent): boolean {
    return sense ? cf.componentSenseId === sense.id : !cf.componentSenseId;
  }

  const shown = $derived(value.filter(isShownHere));

  function setShown(newShown: IComplexFormComponent[]) {
    value = [...value.filter(cf => !isShownHere(cf)), ...newShown];
  }

  function refuse({entry: picked}: EntrySenseSelection) {
    return refuseLink({fromId: picked.id, toId: entry.id, picked});
  }

  function addComplexForm(selection: EntrySenseSelection) {
    const complexForm: IComplexFormComponent = {
      id: randomId(),
      complexFormEntryId: selection.entry.id,
      complexFormHeadword: writingSystemService.firstHeadword(selection.entry),
      componentEntryId: entry.id,
      componentSenseId: sense?.id,
      componentHeadword: writingSystemService.firstHeadword(entry),
    };
    value = [...value, complexForm];
    onchange?.(value);
  }

  function complexFormHeadword(cf: IComplexFormComponent): string | undefined {
    const complexForm = linkedEntries.get(cf.complexFormEntryId);
    return complexForm
      ? linkLabelParts(writingSystemService, viewService.currentView, complexForm, undefined).headword
      : cf.complexFormHeadword;
  }

  const title = $derived(pt($t`Link a complex form`, $t`Link a whole word`, viewService.currentView));
  // The dialog covers the sense, so it says which one the complex form will use
  const pickerDescription = $derived.by(() => {
    const view = viewService.currentView;
    const parts = linkLabelParts(writingSystemService, view, entry, sense?.id);
    // An only sense without text would look like the whole entry
    if (sense && !parts.number && !parts.partOfSpeech && !parts.text) parts.number = '1';
    const component = linkLabel(parts) || unwrittenName(entry, writingSystemService.vernacular);
    return pt($t`${component} becomes a component of the entry you select.`, $t`${component} becomes part of the word you select.`, view);
  });

  function disableEntry(e: IEntry): false | { reason: string } {
    if (e.id === entry.id) return { reason: pt($t`Current entry`, $t`Current word`, viewService.currentView) };
    if (entry.components.some((c) => c.componentEntryId === e.id)) return { reason: $t`Component` };
    // Linking the same complex form to the whole entry and to a sense (or to several senses) is allowed, like for components
    if (shown.some((cf) => cf.complexFormEntryId === e.id)) return { reason: pt($t`Complex form`, $t`Whole word`, viewService.currentView) };
    return false;
  }
</script>

<EntryOrSenseItemList bind:items={() => shown, setShown} {readonly} onchange={() => onchange?.(value)}
  getEntryId={(e) => e.complexFormEntryId} getLabel={(cf) => ({headword: complexFormHeadword(cf)})}>
  {#snippet actions()}
    <EntryOrSensePicker {title} description={pickerDescription}
      mode="only-entries" {refuse} pick={(e) => addComplexForm(e)} {disableEntry}>
      {#snippet trigger({ props })}
        <Button {...props} icon="i-mdi-plus" size="xs">
          {title}
        </Button>
      {/snippet}
    </EntryOrSensePicker>
  {/snippet}
</EntryOrSenseItemList>
