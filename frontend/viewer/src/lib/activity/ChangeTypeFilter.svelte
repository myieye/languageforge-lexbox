<script lang="ts">
  import {t} from 'svelte-i18n-lingui';
  import type {IActivityChangeType} from '$lib/dotnet-types';
  import ResponsivePopup from '$lib/components/responsive-popup/responsive-popup.svelte';
  import {Button} from '$lib/components/ui/button';
  import {Input} from '$lib/components/ui/input';
  import {Icon} from '$lib/components/ui/icon';
  import {SvelteSet} from 'svelte/reactivity';
  import {watch} from 'runed';
  import {IsMobile} from '$lib/hooks/is-mobile.svelte';
  import OptionIndicator from '$lib/components/ui/select/option-indicator.svelte';
  import {DONE_LABEL, LONG_LIST, OPEN_MULTI_TRIGGER, OPEN_TRIGGER, OPTION_ROW} from '$lib/components/ui/select/select-list';
  import {cn} from '$lib/utils';
  import {pt} from '$lib/views/view-text';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {changeTypeSection, changeLabelOverrides, CHANGE_TYPE_SECTIONS, type ChangeTypeSection} from './change-type-groups';

  // Grouped tri-state filter over the generated change types (NN/g filter-hierarchy + PatternFly grouped
  // checkbox select). Selection semantics: empty = no filter (everything shows); a non-empty set narrows
  // the feed. Toggles apply instantly — the caller debounces the query, not this component.
  let {changeTypes, selected, onSelectionChange}: {
    changeTypes: readonly IActivityChangeType[];
    selected: readonly string[];
    onSelectionChange: (keys: string[]) => void;
  } = $props();

  const viewService = useViewService();

  let open = $state(false);
  let search = $state('');
  const expanded = new SvelteSet<ChangeTypeSection>();

  function sectionLabel(section: ChangeTypeSection): string {
    const labels: Record<ChangeTypeSection, string> = {
      entry: pt($t`Entries`, $t`Words`, viewService.currentView),
      sense: pt($t`Senses`, $t`Meanings`, viewService.currentView),
      example: $t`Examples`,
      media: $t`Audio & media`,
      comments: $t`Comments`,
      vocabulary: $t`Lists & settings`,
    };
    return labels[section];
  }

  function typeLabel(ct: IActivityChangeType): string {
    const override = changeLabelOverrides[ct.key];
    return override ? $t(override) : ct.label;
  }

  type Section = {id: ChangeTypeSection; label: string; types: IActivityChangeType[]};
  const sections = $derived.by((): Section[] =>
    CHANGE_TYPE_SECTIONS.map((id) => ({
      id,
      label: sectionLabel(id),
      types: changeTypes
        .filter((ct) => changeTypeSection(ct.key) === id)
        .toSorted((a, b) => typeLabel(a).localeCompare(typeLabel(b))),
    })).filter((s) => s.types.length > 0));

  const selectedSet = $derived(new Set(selected));
  const query = $derived(search.trim().toLowerCase());

  function matches(ct: IActivityChangeType): boolean {
    return !query || typeLabel(ct).toLowerCase().includes(query);
  }
  function visibleTypes(section: Section): IActivityChangeType[] {
    return query ? section.types.filter(matches) : section.types;
  }
  function selectedCount(types: IActivityChangeType[]): number {
    return types.filter((ct) => selectedSet.has(ct.key)).length;
  }

  // Collapsed by default so ~6 header rows orient the eye; a group with a PARTIAL selection auto-expands
  // when the popover opens (active state must never hide), and searching shows every match regardless.
  function onOpenChange(nowOpen: boolean) {
    if (!nowOpen) return;
    search = '';
    expanded.clear();
    for (const section of sections) {
      const count = selectedCount(section.types);
      if (count > 0 && count < section.types.length) expanded.add(section.id);
    }
  }
  watch(() => open, onOpenChange);

  function isExpanded(section: Section): boolean {
    return !!query || expanded.has(section.id);
  }

  function apply(keys: Set<string>) {
    onSelectionChange([...keys]);
  }

  function toggleType(key: string) {
    // eslint-disable-next-line svelte/prefer-svelte-reactivity -- transient copy, applied and discarded
    const next = new Set(selectedSet);
    if (next.has(key)) next.delete(key);
    else next.add(key);
    apply(next);
  }

  function toggleSection(types: IActivityChangeType[]) {
    // eslint-disable-next-line svelte/prefer-svelte-reactivity -- transient copy, applied and discarded
    const next = new Set(selectedSet);
    const allSelected = selectedCount(types) === types.length;
    for (const ct of types) {
      if (allSelected) next.delete(ct.key);
      else next.add(ct.key);
    }
    apply(next);
  }

  function reset() {
    apply(new Set());
  }

  // The Reset button disappears once nothing is selected, so focus must move somewhere that stays
  function resetFromList() {
    reset();
    (searchRef ?? triggerRef)?.focus();
  }

  let triggerRef = $state<HTMLElement | null>(null);
  let searchRef = $state<HTMLElement | null>(null);
  let listRef = $state<HTMLElement | null>(null);
  const showSearch = $derived(changeTypes.length >= LONG_LIST);
  const rowClass = 'flex items-center gap-2 rounded-sm px-2 py-1.5 text-start text-sm hover:bg-accent focus-visible:bg-accent outline-none';

  // Up/Down step through rows like the other selects; Tab still works since every row is a button
  function moveFocus(e: KeyboardEvent, step: 1 | -1) {
    const rows = [...(listRef?.querySelectorAll<HTMLElement>('[data-row]') ?? [])];
    const index = rows.indexOf(e.target as HTMLElement);
    // From the search box (index -1) Down goes to the first row; Up from the first row goes back to it
    const next = index === -1 ? rows[0] : (rows[index + step] ?? (step === -1 ? searchRef : undefined));
    if (!next) return;
    e.preventDefault();
    next.focus();
  }
  function onListKeydown(e: KeyboardEvent) {
    if (e.key === 'ArrowDown') moveFocus(e, 1);
    else if (e.key === 'ArrowUp') moveFocus(e, -1);
  }

  // Trigger summary: nothing selected → plain label; exactly one leaf (or exactly one whole group) → its
  // name; anything else → a count. Never truncated name lists.
  const triggerLabel = $derived.by(() => {
    if (selected.length === 0) return $t`Activity type`;
    if (selected.length === 1) {
      const single = changeTypes.find((ct) => ct.key === selected[0]);
      return single ? typeLabel(single) : selected[0];
    }
    const fullSection = sections.find(
      (s) => s.types.length === selected.length && s.types.every((ct) => selectedSet.has(ct.key)));
    if (fullSection) return fullSection.label;
    return $t`${selected.length} activity types`;
  });
  const active = $derived(selected.length > 0);
</script>

{#snippet sectionRows(section: Section)}
  {@const types = visibleTypes(section)}
  {@const count = selectedCount(types)}
  {@const state = count === 0 ? false : count === types.length ? true : 'some'}
  {#if types.length}
    <div class="flex items-center">
      <button type="button" class="flex w-11 md:w-9 shrink-0 self-stretch items-center justify-center rounded-sm text-muted-foreground hover:bg-accent hover:text-foreground"
        aria-label={$t`Show ${section.label} types`}
        aria-expanded={isExpanded(section)}
        onclick={() => expanded.has(section.id) ? expanded.delete(section.id) : expanded.add(section.id)}>
        <Icon icon={isExpanded(section) ? 'i-mdi-chevron-down' : 'i-mdi-chevron-right'} class="size-4" />
      </button>
      <button type="button" role="checkbox" aria-checked={state === 'some' ? 'mixed' : state}
        class={cn(OPTION_ROW, rowClass, 'grow font-medium')} data-row onkeydown={onListKeydown}
        onclick={() => toggleSection(types)}>
        <span class="grow">{section.label}</span>
        {#if state === 'some'}
          <span class="text-xs font-normal text-muted-foreground">{count}/{types.length}</span>
        {/if}
        <OptionIndicator {state} />
      </button>
    </div>
    {#if isExpanded(section)}
      {#each types as ct (ct.key)}
        <button type="button" role="checkbox" aria-checked={selectedSet.has(ct.key)}
          class={cn(OPTION_ROW, rowClass, 'w-full ps-16 md:ps-14')} data-row onkeydown={onListKeydown}
          onclick={() => toggleType(ct.key)}>
          <span class="grow">{typeLabel(ct)}</span>
          <OptionIndicator state={selectedSet.has(ct.key)} />
        </button>
      {/each}
    {/if}
  {/if}
{/snippet}

<div class="flex w-44 max-w-full grow items-center">
  <!-- The popover's trigger already names it; only the full-width drawer needs a title -->
  <ResponsivePopup bind:open title={IsMobile.value ? $t`Activity type` : undefined}
    contentProps={IsMobile.value ? undefined : {class: 'w-80 p-0', align: 'start'}}>
    {#snippet trigger({props})}
      <Button {...props} bind:ref={triggerRef} variant="outline"
        class={cn('group min-w-0 grow justify-between font-normal', OPEN_TRIGGER, OPEN_MULTI_TRIGGER,
          active && 'rounded-e-none border-e-0 border-primary/50 font-medium')}>
        <span class="truncate">{triggerLabel}</span>
        <span aria-hidden="true" class={cn('hidden text-sm group-aria-expanded:flex', DONE_LABEL)}>
          {$t`Done`}<Icon icon="i-mdi-chevron-up" class="size-5" />
        </span>
        <Icon icon="i-mdi-chevron-down" class="size-4 shrink-0 opacity-50 group-aria-expanded:hidden" />
      </Button>
    {/snippet}
    <div class="flex flex-col {IsMobile.value ? 'max-h-[70vh]' : 'max-h-96'}">
      {#if showSearch}
        <div class="p-2 pb-1">
          <Input bind:ref={searchRef} type="search" placeholder={$t`Search activity types`} bind:value={search}
            onkeydown={(e) => { if (e.key === 'ArrowDown') moveFocus(e, 1); }} />
        </div>
      {/if}
      <div bind:this={listRef} class="min-h-0 grow overflow-y-auto p-1" role="group" aria-label={$t`Activity type`}>
        {#each sections as section (section.id)}
          {@render sectionRows(section)}
        {/each}
        {#if query && sections.every((s) => visibleTypes(s).length === 0)}
          <div class="p-3 text-center text-sm text-muted-foreground">{$t`No matching activity types`}</div>
        {/if}
      </div>
      {#if IsMobile.value}
        <div class="flex gap-2 border-t pt-3">
          {#if active}
            <Button variant="ghost" onclick={resetFromList}>{$t`Reset`}</Button>
          {/if}
          <Button class="grow" onclick={() => open = false}>{$t`Done`}</Button>
        </div>
      {:else if active}
        <div class="border-t p-1">
          <Button variant="ghost" size="sm" class="w-full" onclick={resetFromList}>{$t`Reset`}</Button>
        </div>
      {/if}
    </div>
  </ResponsivePopup>
  {#if active}
    <!-- Clear the whole filter without opening the popover (PatternFly active-filter convention). -->
    <Button variant="outline" size="icon" class="shrink-0 rounded-s-none border-primary/50"
      aria-label={$t`Clear activity type filter`} onclick={() => { reset(); triggerRef?.focus(); }}>
      <Icon icon="i-mdi-close" class="size-4" />
    </Button>
  {/if}
</div>
