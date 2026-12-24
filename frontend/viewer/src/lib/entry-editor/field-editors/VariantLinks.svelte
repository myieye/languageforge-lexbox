<script lang="ts">
  import EntryOrSensePicker, {type EntrySenseSelection} from '../EntryOrSensePicker.svelte';
  import EntryOrSenseItemList from '../EntryOrSenseItemList.svelte';
  import VariantTypesMenu from './VariantTypesMenu.svelte';
  import {Button} from '$lib/components/ui/button';
  import {randomId} from '$lib/utils';
  import type {IEntry, ISense, IVariant, IVariantTypeRef} from '$lib/dotnet-types';
  import {useDefaultVariantTypes, useVariantTypeNames, useWritingSystemService} from '$project/data';
  import {t} from 'svelte-i18n-lingui';
  import {pt} from '$lib/views/view-text';
  import {useViewService} from '$lib/views/view-service.svelte';
  import type {ReadonlyDeep} from 'type-fest';
  import {useLinkedEntries} from '../linked-entries.svelte';
  import {useRefuseLoop} from '../link-loops';
  import {linkLabel, senseLabelInEntry} from '../sense-ref';
  import {variantKey} from '../variant-links';

  type Props = {
    /** variantOf: what this entry is a variant of. variants: the variants of this entry and its senses. */
    field: 'variantOf' | 'variants';
    value: IVariant[];
    readonly: boolean;
    entry: ReadonlyDeep<IEntry>;
    onchange: (value: IVariant[]) => void;
  }

  let {
    field,
    value = $bindable(),
    readonly,
    entry,
    onchange,
  }: Props = $props();

  const writingSystemService = useWritingSystemService();
  const viewService = useViewService();
  const typeNames = useVariantTypeNames();
  const defaultVariantTypes = useDefaultVariantTypes();
  const refuseLoop = useRefuseLoop();
  const linkedEntries = useLinkedEntries(() => value.map(linkedEntryId));

  function linkedEntryId(variant: IVariant): string {
    return field === 'variantOf' ? variant.mainEntryId : variant.variantEntryId;
  }

  function label(variant: IVariant): string | undefined {
    const linkedEntry = linkedEntries.get(linkedEntryId(variant));
    if (!linkedEntry) return field === 'variantOf' ? variant.mainHeadword : variant.variantHeadword;
    return linkLabel(
      writingSystemService.viewBestHeadwordWithHomograph(linkedEntry, viewService.currentView),
      field === 'variantOf' ? senseLabelInEntry(writingSystemService, viewService.currentView, linkedEntry, variant.mainSenseId) : undefined,
    );
  }

  function detail(variant: IVariant): string {
    // "variantOf" names the sense with its entry
    const sense = field === 'variants'
      ? senseLabelInEntry(writingSystemService, viewService.currentView, entry, variant.mainSenseId) : undefined;
    return [
      ...typeNames(variant.types),
      sense && pt($t`of sense ${sense}`, $t`of meaning ${sense}`, viewService.currentView),
    ].filter(Boolean).join(', ');
  }

  // FieldWorks gives the links no order. Only the display is sorted, the stored list stays as it is.
  const shown = $derived(value.toSorted((a, b) => (label(a) ?? '').localeCompare(label(b) ?? '')));

  function setShown(newShown: IVariant[]) {
    const keys = new Set(newShown.map(variantKey));
    value = value.filter(v => keys.has(variantKey(v)));
  }

  function setTypes(variant: IVariant, types: IVariantTypeRef[]) {
    const key = variantKey(variant);
    value = value.map(v => variantKey(v) === key ? {...v, types} : v);
    onchange(value);
  }

  async function add({entry: picked, sense}: EntrySenseSelection): Promise<string | undefined> {
    const [variantEntry, mainEntry] = field === 'variantOf' ? [entry, picked] : [picked, entry];
    const refusal = await refuseLoop({fromId: variantEntry.id, toId: mainEntry.id, picked});
    if (refusal) return refusal;
    const variant: IVariant = {
      id: randomId(),
      variantEntryId: variantEntry.id,
      variantHeadword: writingSystemService.firstHeadword(variantEntry),
      mainEntryId: mainEntry.id,
      mainSenseId: sense?.id,
      mainHeadword: writingSystemService.firstHeadword(mainEntry),
      types: await defaultVariantTypes(),
      hideMinorEntry: false,
      comment: {},
    };
    value = [...value, variant];
    onchange(value);
  }

  // Not the only check: refuseLoop finds longer circles
  function disableEntry(e: IEntry): false | {reason: string, disableSenses?: true} {
    const view = viewService.currentView;
    if (e.id === entry.id) return {reason: pt($t`Current Entry`, $t`Current Word`, view), disableSenses: true};
    if (field === 'variantOf') {
      if (entry.variants.some(v => v.variantEntryId === e.id)) return {reason: $t`Variant`, disableSenses: true};
      if (entry.complexForms.some(cf => cf.complexFormEntryId === e.id)) return {reason: pt($t`Complex Form`, $t`Part of`, view), disableSenses: true};
      if (entry.variantOf.some(v => v.mainEntryId === e.id && !v.mainSenseId)) return {reason: $t`Already linked`};
    } else {
      if (entry.variantOf.some(v => v.mainEntryId === e.id)) return {reason: pt($t`Main entry`, $t`Main word`, view)};
      if (entry.components.some(c => c.componentEntryId === e.id)) return {reason: pt($t`Component`, $t`Part`, view)};
      if (entry.variants.some(v => v.variantEntryId === e.id && !v.mainSenseId)) return {reason: $t`Already linked`};
    }
    return false;
  }

  function disableSense(s: ISense): false | string {
    return entry.variantOf.some(v => v.mainSenseId === s.id) && $t`Already linked`;
  }

  // Which way the link goes is easy to get wrong, so the dialog says it
  const pickerDescription = $derived.by(() => {
    const view = viewService.currentView;
    const headword = writingSystemService.viewBestHeadwordWithHomograph(entry, view) || $t`Untitled`;
    return field === 'variantOf'
      ? pt($t`${headword} becomes a variant of the entry or sense you select.`, $t`${headword} becomes a variant of the word or meaning you select.`, view)
      : pt($t`The entry you select becomes a variant of ${headword}.`, $t`The word you select becomes a variant of ${headword}.`, view);
  });
</script>

<EntryOrSenseItemList bind:items={() => shown, setShown} {readonly} onchange={() => onchange(value)}
  getKey={variantKey} getEntryId={linkedEntryId} getHeadword={label} getDetail={detail}>
  {#snippet extraMenuItems(variant)}
    {#if !readonly}
      <VariantTypesMenu types={variant.types} onchange={(types) => setTypes(variant, types)} />
    {/if}
  {/snippet}
  {#snippet actions()}
    <EntryOrSensePicker title={field === 'variantOf' ? $t`Add variant of` : $t`Add variant`} description={pickerDescription}
      mode={field === 'variantOf' ? 'entries-and-senses' : 'only-entries'} pick={add} {disableEntry} {disableSense}>
      {#snippet trigger({props})}
        <Button {...props} icon="i-mdi-plus" size="xs">
          {field === 'variantOf' ? $t`Variant of` : $t`Variant`}
        </Button>
      {/snippet}
    </EntryOrSensePicker>
  {/snippet}
</EntryOrSenseItemList>
