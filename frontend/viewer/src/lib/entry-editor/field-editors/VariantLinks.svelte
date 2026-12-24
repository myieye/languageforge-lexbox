<script lang="ts">
  import EntryOrSenseItemList from '../EntryOrSenseItemList.svelte';
  import type {IEntry, IVariant} from '$lib/dotnet-types';
  import {useVariantTypeNames, useWritingSystemService} from '$project/data';
  import {t} from 'svelte-i18n-lingui';
  import {pt} from '$lib/views/view-text';
  import {useViewService} from '$lib/views/view-service.svelte';
  import type {ReadonlyDeep} from 'type-fest';
  import {useLinkedEntries} from '../linked-entries.svelte';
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
</script>

<EntryOrSenseItemList bind:items={() => shown, setShown} {readonly} onchange={() => onchange(value)}
  getKey={variantKey} getEntryId={linkedEntryId} getHeadword={label} getDetail={detail} />
