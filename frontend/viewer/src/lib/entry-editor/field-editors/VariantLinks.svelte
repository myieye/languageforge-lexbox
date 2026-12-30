<script lang="ts">
  import EntryOrSensePicker, {type EntrySenseSelection} from '../EntryOrSensePicker.svelte';
  import EntryOrSenseItemList from '../EntryOrSenseItemList.svelte';
  import VariantTypesMenu from './VariantTypesMenu.svelte';
  import {useFieldReadonly} from '$lib/components/editor/field/field-root.svelte';
  import {onEditorCommit} from '$lib/components/editor/editor-root.svelte';
  import {Button} from '$lib/components/ui/button';
  import {useIdleService} from '$lib/services/idle-service.svelte';
  import {randomId} from '$lib/utils';
  import type {IEntry, ISense, IVariant} from '$lib/dotnet-types';
  import {useDefaultVariantTypes, useVariantTypeNames, useVariantTypes, useWritingSystemService} from '$project/data';
  import {t, T} from 'svelte-i18n-lingui';
  import {pt} from '$lib/views/view-text';
  import {useViewService} from '$lib/views/view-service.svelte';
  import type {ReadonlyDeep} from 'type-fest';
  import {useLinkedEntries} from '../linked-entries.svelte';
  import {useRefuseLink} from '../link-loops';
  import {linkLabel, linkLabelParts, senseLabelInEntry, type LinkLabelParts} from '../sense-ref';
  import {toggleTypes, variantKey, type TypeToggle} from '../variant-links';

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
    readonly: ownReadonly,
    entry,
    onchange,
  }: Props = $props();

  const fieldReadonly = useFieldReadonly(() => ownReadonly);
  const readonly = $derived(fieldReadonly.current);

  const writingSystemService = useWritingSystemService();
  const viewService = useViewService();
  const typeNames = useVariantTypeNames();
  const defaultVariantTypes = useDefaultVariantTypes();
  const refuseLink = useRefuseLink();
  const linkedEntries = useLinkedEntries(() => value.map(linkedEntryId));

  // Saved together when the menu closes, so that they are one change in the history
  let pending = $state<{key: string; toggles: TypeToggle[]}>();

  function typesOf(variant: IVariant): IVariant['types'] {
    return pending?.key === variantKey(variant) ? toggleTypes(variant.types, pending.toggles) : variant.types;
  }

  function toggleType(variant: IVariant, id: string, on: boolean) {
    const key = variantKey(variant);
    pending = {key, toggles: [...(pending?.key === key ? pending.toggles : []), {id, on}]};
  }

  function saveTypes() {
    const key = pending?.key;
    const removed = !value.some(v => variantKey(v) === key);
    if (!removed) value = value.map(v => variantKey(v) === key ? {...v, types: typesOf(v)} : v);
    pending = undefined;
    if (!removed) onchange(value);
  }

  // The menu may still be open then
  onEditorCommit(saveTypes);
  useIdleService().onLeaving(saveTypes);

  // A sync can bring a link whose type arrived after the list was loaded
  const variantTypes = useVariantTypes();
  // eslint-disable-next-line svelte/prefer-svelte-reactivity -- only keeps the effect from asking twice
  const askedFor = new Set<string>();
  $effect(() => {
    if (!variantTypes.loaded) return;
    const missing = value.flatMap(v => v.types).filter(({id}) => !askedFor.has(id) && !variantTypes.current.some(type => type.id === id));
    if (!missing.length) return;
    missing.forEach(({id}) => askedFor.add(id));
    void variantTypes.refetch();
  });

  function linkedEntryId(variant: IVariant): string {
    return field === 'variantOf' ? variant.mainEntryId : variant.variantEntryId;
  }

  function label(variant: IVariant): LinkLabelParts {
    const linkedEntry = linkedEntries.get(linkedEntryId(variant));
    if (!linkedEntry) return {headword: field === 'variantOf' ? variant.mainHeadword : variant.variantHeadword};
    return linkLabelParts(writingSystemService, viewService.currentView, linkedEntry, field === 'variantOf' ? variant.mainSenseId : undefined);
  }

  function detail(variant: IVariant): string {
    // "variantOf" names the sense with its entry
    const sense = field === 'variants'
      ? senseLabelInEntry(writingSystemService, viewService.currentView, entry, variant.mainSenseId) : undefined;
    return [
      ...typeNames(typesOf(variant)),
      sense && pt($t`of sense ${sense}`, $t`of meaning ${sense}`, viewService.currentView),
    ].filter(Boolean).join(', ');
  }

  // FieldWorks gives the links no order. Only the display is sorted, the stored list stays as it is.
  const shown = $derived(value.toSorted((a, b) => (linkLabel(label(a)) ?? '').localeCompare(linkLabel(label(b)) ?? '')));

  function setShown(newShown: IVariant[]) {
    const keys = new Set(newShown.map(variantKey));
    value = value.filter(v => keys.has(variantKey(v)));
  }

  function ends(picked: IEntry) {
    return field === 'variantOf' ? [entry, picked] as const : [picked, entry] as const;
  }

  let newLinkTypes: IVariant['types'] = [];

  async function refuse({entry: picked, sense}: EntrySenseSelection) {
    const [variantEntry, mainEntry] = ends(picked);
    const reason = await refuseLink({fromId: variantEntry.id, toId: mainEntry.id, picked, sense});
    // While the dialog is still open: a link added later could miss the entry, if the user has opened another one
    if (!reason) newLinkTypes = await defaultVariantTypes();
    return reason;
  }

  function add({entry: picked, sense}: EntrySenseSelection) {
    const [variantEntry, mainEntry] = ends(picked);
    const variant: IVariant = {
      id: randomId(),
      variantEntryId: variantEntry.id,
      variantHeadword: writingSystemService.firstHeadword(variantEntry),
      mainEntryId: mainEntry.id,
      mainSenseId: sense?.id,
      mainHeadword: writingSystemService.firstHeadword(mainEntry),
      types: newLinkTypes,
      hideMinorEntry: false,
      comment: {},
    };
    value = [...value, variant];
    onchange(value);
  }

  // Not the only check: refuseLink finds longer circles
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

  // Which way the link goes is easy to get wrong, so the button and the dialog say it
  const headword = $derived(writingSystemService.viewBestHeadwordWithHomograph(entry, viewService.currentView) || $t`Untitled`);
  const pickerDescription = $derived.by(() => {
    const view = viewService.currentView;
    return field === 'variantOf'
      ? pt($t`${headword} becomes a variant of the entry or sense you select.`, $t`${headword} becomes a variant of the word or meaning you select.`, view)
      : pt($t`The entry you select becomes a variant of ${headword}.`, $t`The word you select becomes a variant of ${headword}.`, view);
  });
</script>

<EntryOrSenseItemList bind:items={() => shown, setShown} {readonly} onchange={() => onchange(value)}
  getKey={variantKey} getEntryId={linkedEntryId} getLabel={label} getDetail={detail} onMenuClose={saveTypes}>
  {#snippet extraMenuItems(variant)}
    {#if !readonly}
      <VariantTypesMenu types={typesOf(variant)} ontoggle={(id, on) => toggleType(variant, id, on)} />
    {/if}
  {/snippet}
  {#snippet actions()}
    <EntryOrSensePicker title={field === 'variantOf' ? $t`Add variant of` : $t`Add variant`} description={pickerDescription}
      mode={field === 'variantOf' ? 'entries-and-senses' : 'only-entries'} {refuse} pick={(e) => add(e)} {disableEntry} {disableSense}>
      {#snippet trigger({props})}
        <!-- Wraps, so that a long word doesn't hide which way the link goes -->
        <Button {...props} icon="i-mdi-plus" size="xs" class="h-auto min-h-8 max-w-full shrink py-1 whitespace-normal text-start">
          <span class="min-w-0 wrap-anywhere">
            {#if field === 'variantOf'}
              <T msg="# is a variant of…"><bdi>{headword}</bdi></T>
            {:else}
              <T msg="Add a variant of #…"><bdi>{headword}</bdi></T>
            {/if}
          </span>
        </Button>
      {/snippet}
    </EntryOrSensePicker>
  {/snippet}
</EntryOrSenseItemList>
