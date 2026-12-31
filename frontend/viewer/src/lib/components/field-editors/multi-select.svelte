<script lang="ts" generics="MutableValue">
  import {Button, XButton} from '$lib/components/ui/button';
  import {Popover, PopoverContent, PopoverTrigger} from '$lib/components/ui/popover';
  import {IsMobile} from '$lib/hooks/is-mobile.svelte';
  import {t} from 'svelte-i18n-lingui';
  import {
    Command,
    CommandEmpty,
    CommandGroup,
    CommandInput,
    CommandItem,
    CommandList,
    CommandSeparator,
  } from '../ui/command';
  import {Drawer, DrawerContent, DrawerDescription, DrawerHeader, DrawerTitle, DrawerTrigger} from '../ui/drawer';
  import {Icon} from '../ui/icon';
  import type {ConditionalKeys, Primitive, ReadonlyDeep} from 'type-fest';
  import {cn} from '$lib/utils';
  import DrawerFooter from '../ui/drawer/drawer-footer.svelte';
  import {watch} from 'runed';
  import {computeCommandScore} from 'bits-ui';
  import BadgeList from './badge-list.svelte';
  import MatchReason from '../ui/select/match-reason.svelte';
  import OptionPath from '../ui/select/option-path.svelte';
  import TreeExpander from '../ui/select/tree-expander.svelte';
  import {ancestorsOf, groupByParent, visibleRows, type OptionTree, type TreeRow} from '../ui/select/option-tree';
  import ReadonlyField from './readonly-field.svelte';
  import {tryUseFieldBody, useFieldReadonly} from '../editor/field/field-root.svelte';
  import OptionIndicator from '../ui/select/option-indicator.svelte';
  import LoadMoreTrigger from '../ui/select/load-more-trigger.svelte';
  import {useKeepHighlight, watchLateResults} from '../ui/select/keep-highlight.svelte';
  import {useTypeToFilter} from '../ui/select/type-to-filter.svelte';
  import {
    DONE_LABEL,
    LONG_LIST,
    OPEN_TRIGGER,
    OPTION_ROW,
    tabWithinFilter,
    trackActiveDescendant,
    type OptionMatch,
  } from '../ui/select/select-list';
  import {useOpenedEmpty} from '../ui/select/opened-empty.svelte';
  import {onDestroy, tick} from 'svelte';
  import {SvelteMap, SvelteSet} from 'svelte/reactivity';
  import {StompGuard} from '../stomp/stomp-guard.svelte';
  import {useIdleService} from '$lib/services/idle-service.svelte';
  import {onEditorCommit} from '../editor/editor-root.svelte';

  type Value = ReadonlyDeep<MutableValue>;

  const labelId = tryUseFieldBody()?.labelId;

  let {
    values = $bindable(),
    ...constProps
  }: {
    values: Value[];
    options: ReadonlyArray<Value>;
    /** Replaces the default filter, which only looks at the label */
    search?: (filter: string) => OptionMatch<Value>[];
    /** Shows the options as a tree until something is typed, and the path to them in search results */
    tree?: OptionTree<Value>;
    readonly?: boolean;
    idSelector: ConditionalKeys<Value, Primitive> | ((value: Value) => Primitive);
    labelSelector: ConditionalKeys<Value, string> | ((value: Value) => string);
    placeholder?: string;
    filterPlaceholder?: string;
    emptyResultsPlaceholder?: string;
    drawerTitle?: string;
    sortValuesBy?: 'selectionOrder' | 'optionOrder' | NonNullable<Parameters<Array<Value>['sort']>[0]>;
    showSelectedGroup?: boolean;
    onchange?: (value: Value[]) => void;
  } = $props();

  const {
    options,
    search,
    tree,
    idSelector,
    labelSelector,
    placeholder,
    filterPlaceholder,
    emptyResultsPlaceholder,
    drawerTitle,
    sortValuesBy = 'selectionOrder',
    showSelectedGroup = true,
    onchange,
  } = $derived(constProps);
  const fieldReadonly = useFieldReadonly(() => constProps.readonly);
  const readonly = $derived(fieldReadonly.current);

  function getId(value: Value): Primitive {
    if (typeof idSelector === 'function') return idSelector(value);
    return value[idSelector] as Primitive;
  }

  const optionsById = $derived(new Map(options.map((option) => [getId(option), option])));

  // A word keeps its own copies of its values, which stay as they were when the item is renamed.
  function getLabel(copy: Value): string {
    const value = optionsById.get(getId(copy)) ?? copy;
    if (typeof labelSelector === 'function') return labelSelector(value);
    return value[labelSelector] as string;
  }

  // A wrapper for caching calculated values
  type DecoratedValue = {
    value: Value;
    optionIndex: number;
    id: Primitive;
    label: string;
  };

  // Like text fields: each toggle reaches the bound value at once, but onchange (the save) waits until the list closes.
  // Unlike them, a change that arrives meanwhile is kept: only the unsaved toggles are redone on top of it.
  const added = new SvelteMap<Primitive, Value>();
  const removed = new SvelteSet<Primitive>();
  const guard = new StompGuard(
    () => values,
    (newValues) => (values = newValues),
    (incoming) =>
      sorted([...incoming.filter((v) => !removed.has(getId(v)) && !added.has(getId(v))), ...added.values()]),
  );

  function commitAnyChanges() {
    if (guard.isDirty) {
      guard.commitAndUnlock();
      added.clear();
      removed.clear();
      onchange?.(values);
    }
  }

  useIdleService().onLeaving(commitAnyChanges);
  onDestroy(commitAnyChanges);
  onEditorCommit(() => {
    open = false;
    commitAnyChanges();
  });

  let open = $state(false);
  let filterValue = $state('');
  let decoratedValues = $derived(decorateAndSort([...guard.value]));
  // Frozen at open so newly selected items stay in place until the picker is reopened.
  let selectedGroupSnapshot = $state<DecoratedValue[]>([]);
  let triggerRef = $state<HTMLButtonElement | null>(null);
  const hintId = $props.id();
  let commandRef = $state<HTMLElement | null>(null);
  let filterInput = $state<HTMLInputElement | null>(null);
  const typeToFilter = useTypeToFilter({
    isOpen: () => open,
    onType: (character) => {
      filterValue += character;
      open = true;
    },
    filterInput: () => filterInput,
  });

  function clearFilter() {
    filterValue = '';
    filterInput?.focus();
  }
  let listRef = $state<HTMLElement | null>(null);
  $effect(() => {
    if (listRef && (filterInput || !showFilter)) return trackActiveDescendant(listRef, filterInput ?? undefined);
  });

  watch(
    () => open,
    () => {
      if (!typeToFilter.active) filterValue = '';
      renderLimit = PAGE_SIZE;
      expandedIds.clear();
      if (open) selectedGroupSnapshot = decorateAndSort([...guard.value]);
      else {
        // Its row may not be there when the list opens again
        highlighted = '';
        commitAnyChanges();
      }
    },
  );

  watch(
    () => readonly,
    () => {
      if (readonly) open = false;
    },
  );

  function decorateAndSort(values: Value[]): DecoratedValue[] {
    var decoratedValues = values.map(decorateValue);
    sortValues(decoratedValues);
    return decoratedValues;
  }

  function sorted(values: Value[]): Value[] {
    return decorateAndSort(values).map((v) => v.value);
  }

  function decorateValue(value: Value): DecoratedValue {
    const id = getId(value);
    const label = getLabel(value);
    const optionIndex = options.findIndex((option) => getId(option) === id);
    return {value, optionIndex, id, label};
  }

  function sortValues(values: DecoratedValue[]): void {
    if (sortValuesBy === 'selectionOrder') {
      // happens automatically
    } else if (sortValuesBy === 'optionOrder') {
      values.sort((a, b) => a.optionIndex - b.optionIndex);
    } else {
      values.sort((a, b) => sortValuesBy(a.value, b.value));
    }
  }

  function dismiss() {
    open = false;
    void tick().then(() => triggerRef?.focus());
  }

  function toggleSelected(value: Value) {
    const id = getId(value);
    const current = guard.value;
    const selected = current.some((v) => getId(v) === id);
    if (!selected) added.set(id, value);
    else if (!added.delete(id)) removed.add(id);
    guard.value = sorted(selected ? current.filter((v) => getId(v) !== id) : [...current, value]);
  }

  // In a tree, a pinned option is also at its place below, so the two need different values
  function itemValue(value: Value, pinned = false): string {
    return (pinned ? 'selected:' : '') + getLabel(value).toLocaleLowerCase() + String(getId(value));
  }

  // Tab closes and moves on from the trigger, since the list is portalled away from the form.
  function tabOut(e: KeyboardEvent) {
    e.stopPropagation();
    open = false;
    triggerRef?.focus();
  }

  // Space toggles like Enter unless there's a filter box to type into; Ctrl+Enter toggles and closes.
  function onkeydown(e: KeyboardEvent) {
    if (e.key === 'Tab' && !tabWithinFilter(e)) {
      tabOut(e);
      return;
    }
    if (showTree && (e.key === 'ArrowLeft' || e.key === 'ArrowRight')) {
      moveInTree(e);
      return;
    }
    const toggleAndClose = e.key === 'Enter' && (e.ctrlKey || e.metaKey);
    if (!toggleAndClose && !(e.key === ' ' && !showFilter)) return;
    const value = renderedOptions.find((option, i) => itemValue(option, i < pinnedCount) === highlighted);
    if (!value) return;
    e.preventDefault();
    e.stopPropagation();
    toggleSelected(value);
    if (toggleAndClose) dismiss();
  }

  // Left and Right open and close as in any tree. Nothing is typed yet, so they aren't needed to move the caret.
  function moveInTree(e: KeyboardEvent) {
    if (e.ctrlKey || e.metaKey || e.altKey || e.shiftKey || e.isComposing) return;
    const row = renderedTreeRows.find(({option}) => itemValue(option) === highlighted);
    if (!row) return;
    e.preventDefault();
    e.stopPropagation();
    const isRtl = !!listRef && getComputedStyle(listRef).direction === 'rtl';
    const inwards = (e.key === 'ArrowRight') !== isRtl;
    if (inwards ? row.expanded === false : row.expanded) toggleExpanded(row);
    else if (!inwards) highlight(tree?.parent(row.option));
    else if (row.expanded) highlight(childrenByParent?.get(row.option)?.[0]);
  }

  function highlight(option: Value | undefined) {
    if (!option) return;
    highlighted = itemValue(option);
    void tick().then(() =>
      commandRef?.querySelector('[data-command-item][data-selected]')?.scrollIntoView({block: 'nearest'}),
    );
  }

  function toggleExpanded({option, expanded}: TreeRow<Value>) {
    highlighted = itemValue(option);
    let addedRows = 0;
    keepHighlight(() => {
      const rowsBefore = treeRows.length;
      if (expanded) expandedIds.delete(getId(option));
      else expandedIds.add(getId(option));
      addedRows = Math.max(0, treeRows.length - rowsBefore);
      // So the rows that were below stay rendered
      renderLimit += addedRows;
    });
    // After keepHighlight has restored the scroll position
    if (addedRows) requestAnimationFrame(() => showRowsBelowHighlight(addedRows));
  }

  // As many as fit. Below the last visible row, nothing would seem to happen otherwise.
  function showRowsBelowHighlight(count: number) {
    const items = [...(listRef?.querySelectorAll('[data-command-item]') ?? [])];
    const index = items.findIndex((item) => item.hasAttribute('data-selected'));
    items[index + count]?.scrollIntoView({block: 'nearest'});
    items[index]?.scrollIntoView({block: 'nearest'});
  }

  const searchMatches = $derived(filterValue ? search?.(filterValue) : undefined);
  const matchReasons = $derived(new Map(searchMatches?.map(({option, reason}) => [getId(option), reason])));
  const filteredOptions = $derived.by(() => {
    if (searchMatches) return searchMatches.map(({option}) => option);
    const filterValueLower = filterValue.toLocaleLowerCase();
    return options
      .map((option) => ({option, rank: computeCommandScore(getLabel(option).toLocaleLowerCase(), filterValueLower)}))
      .filter((result) => result.rank > 0)
      .sort((a, b) => b.rank - a.rank)
      .map((result) => result.option);
  });

  const openedEmpty = useOpenedEmpty(
    () => open,
    () => options.length,
  );
  const isLong = $derived(options.length >= LONG_LIST || openedEmpty.current);
  const showFilter = $derived(isLong || typeToFilter.active);
  // Phones always get the drawer: its Done button is the one visible way out of a list that stays open.
  const useDrawer = $derived(IsMobile.value);
  // The list stays open after a pick, so the open trigger says how to finish.
  const doneCue = $derived(open && !useDrawer);
  const pinSelectedAtTop = $derived(isLong && showSelectedGroup && !filterValue && selectedGroupSnapshot.length > 0);

  const childrenByParent = $derived(tree && groupByParent(options, tree.parent));
  // A list without any nesting is no tree. A short list doesn't pin what is picked, so a closed level could hide it.
  // Its own length counts, not isLong, which can also mean that a list still has to load.
  const showTree = $derived(
    options.length >= LONG_LIST && !filterValue && !!childrenByParent && childrenByParent.size > 1,
  );
  const expandedIds = new SvelteSet<Primitive>();
  const treeRows = $derived(
    showTree && childrenByParent ? visibleRows(childrenByParent, (option) => expandedIds.has(getId(option))) : [],
  );

  const orderedOptions = $derived.by(() => {
    if (showTree) {
      const rest = treeRows.map(({option}) => option);
      return pinSelectedAtTop ? [...selectedGroupSnapshot.map((s) => s.value), ...rest] : rest;
    }
    if (!pinSelectedAtTop) return filteredOptions;
    const pinnedIds = new Set(selectedGroupSnapshot.map((s) => s.id));
    const pinned = selectedGroupSnapshot.map((s) => s.value);
    const rest = filteredOptions.filter((option) => !pinnedIds.has(getId(option)));
    return [...pinned, ...rest];
  });

  const pinnedCount = $derived(pinSelectedAtTop ? selectedGroupSnapshot.length : 0);

  const PAGE_SIZE = 30;
  let renderLimit = $state(PAGE_SIZE);
  let highlighted = $state('');
  const keepHighlight = useKeepHighlight(
    () => listRef,
    () => highlighted,
    (value) => (highlighted = value),
  );
  watch(
    () => filterValue,
    () => {
      renderLimit = PAGE_SIZE;
    },
  );
  watchLateResults(
    () => filterValue,
    () => filteredOptions,
    () => highlighted,
    itemValue,
    (index) => {
      renderLimit = Math.max(renderLimit, index + 1);
      keepHighlight(undefined, false);
    },
  );
  const renderedOptions = $derived(orderedOptions.slice(0, renderLimit));
  const renderedTreeRows = $derived(treeRows.slice(0, Math.max(0, renderLimit - pinnedCount)));
  const showSelectedDivider = $derived(pinSelectedAtTop && pinnedCount > 0 && pinnedCount < renderedOptions.length);
</script>

{#snippet displayBadges()}
  <BadgeList items={decoratedValues} {placeholder} />
{/snippet}

{#snippet trigger({props}: {props: Record<string, unknown>})}
  <!-- Labelled by the field's label plus itself, so the chosen value stays part of the name -->
  <Button
    bind:ref={triggerRef}
    variant="outline"
    {...props}
    role="combobox"
    aria-labelledby={labelId && `${labelId} ${String(props.id)}`}
    aria-expanded={open}
    onkeydowncapture={typeToFilter.onkeydown}
    class={cn(
      'group w-full h-auto min-h-10 px-3 justify-between active:press-wide',
      OPEN_TRIGGER,
      doneCue && 'bg-primary/10 hover:bg-primary/20 dark:bg-primary/15 dark:hover:bg-primary/25',
    )}
  >
    {@render displayBadges()}
    {#if doneCue}
      <!-- A label on the trigger, not a button: clicking anywhere on the trigger closes the list. -->
      <span aria-hidden="true" class={cn('flex shrink-0', DONE_LABEL)}>
        {$t`Done`}<Icon icon="i-mdi-chevron-up" class="size-5" />
      </span>
    {:else}
      <Icon icon="i-mdi-chevron-down" class="size-5 shrink-0 opacity-50" />
    {/if}
  </Button>
{/snippet}

{#snippet command()}
  <Command
    shouldFilter={false}
    bind:ref={commandRef}
    bind:value={highlighted}
    class="outline-none"
    onkeydowncapture={(e) => {
      onkeydown(e);
      typeToFilter.onkeydown(e);
    }}
  >
    {#if showFilter}
      <CommandInput
        bind:ref={filterInput}
        bind:value={filterValue}
        autofocus
        aria-describedby={hintId}
        aria-haspopup={showTree ? 'tree' : 'listbox'}
        placeholder={filterPlaceholder ?? $t`Filter...`}
      >
        {#if filterValue}
          <XButton
            onclick={clearFilter}
            onkeydown={(e) => (e.key === 'Enter' || e.key === ' ') && e.stopPropagation()}
            aria-label={$t`Clear filter`}
          />
        {/if}
      </CommandInput>
    {/if}
    <span id={hintId} class="sr-only"
      >{$t`Ctrl+Enter or Cmd+Enter toggles the highlighted item and closes the list`}{#if showTree}. {$t`Left and Right arrow close and open a level`}{/if}</span
    >
    <CommandList
      bind:ref={listRef}
      tabindex={-1}
      class={cn(useDrawer && isLong ? 'h-75' : 'max-h-72', 'outline-none')}
      aria-multiselectable="true"
      aria-describedby={hintId}
    >
      {#snippet child({props})}
        <div {...props} role={showTree ? 'tree' : 'listbox'}>
          <CommandEmpty>{emptyResultsPlaceholder ?? $t`No items found`}</CommandEmpty>
          {#if pinnedCount > 0}
            <CommandGroup heading={$t`Selected`}>
              {#each renderedOptions.slice(0, pinnedCount) as value (getId(value))}
                {@render optionItem(value, true)}
              {/each}
            </CommandGroup>
          {/if}
          {#if showSelectedDivider}
            <CommandSeparator />
          {/if}
          <CommandGroup heading={showSelectedDivider ? $t`All` : undefined}>
            {#each renderedOptions.slice(pinnedCount) as value, i (getId(value))}
              {@render optionItem(value, false, renderedTreeRows[i])}
            {/each}
            {#if renderedOptions.length < orderedOptions.length}
              <LoadMoreTrigger
                root={listRef}
                rendered={renderLimit}
                bind:highlighted
                onLoadMore={() => (renderLimit += PAGE_SIZE)}
              />
            {/if}
          </CommandGroup>
        </div>
      {/snippet}
    </CommandList>
  </Command>
{/snippet}

{#snippet optionItem(value: Value, pinned: boolean, row?: TreeRow<Value>)}
  {@const label = getLabel(value)}
  {@const id = getId(value)}
  {@const reason = matchReasons.get(id)}
  {@const path = tree && (pinned || filterValue) ? ancestorsOf(value, tree.parent).map(tree.pathName) : []}
  {@const selected = decoratedValues.some((v) => v.id === id)}
  <CommandItem
    keywords={[label.toLocaleLowerCase()]}
    value={itemValue(value, pinned)}
    onSelect={() => toggleSelected(value)}
    class={cn(OPTION_ROW, label || 'text-muted-foreground')}
    aria-label={[label, reason, path.length && $t`below ${path.join(', ')}`].filter(Boolean).join(', ')}
    aria-checked={selected}
    aria-expanded={row?.expanded}
    aria-level={row?.level ?? (showTree ? 1 : undefined)}
    aria-posinset={row?.position}
    aria-setsize={row?.setSize}
  >
    {#snippet child({props})}
      <div {...props} role={showTree ? 'treeitem' : 'option'}>
        {#if row}
          <TreeExpander {row} {label} onclick={() => toggleExpanded(row)} />
        {/if}
        <span class="min-w-0 flex-1 break-words">
          <bdi>{label || $t`Untitled`}</bdi>
          <OptionPath {path} />
          <MatchReason {reason} filter={filterValue} />
        </span>
        <OptionIndicator state={selected} />
      </div>
    {/snippet}
  </CommandItem>
{/snippet}

{#if readonly}
  <ReadonlyField>
    {@render displayBadges()}
    <Icon icon="i-mdi-chevron-down" class="ms-auto size-5 shrink-0 opacity-25" aria-hidden="true" />
  </ReadonlyField>
{:else if useDrawer}
  <Drawer bind:open>
    <DrawerTrigger child={trigger} />
    <DrawerContent
      handle={true}
      class="overflow-hidden"
      {...drawerTitle ? {} : {'aria-labelledby': labelId}}
      onOpenAutoFocus={(e) => {
        if (isLong && !typeToFilter.active) return;
        e.preventDefault();
        if (typeToFilter.active) typeToFilter.focusFilter();
        else listRef?.focus();
      }}
    >
      <DrawerHeader class="text-left py-2">
        {#if drawerTitle}
          <DrawerTitle class="mb-2">{drawerTitle}</DrawerTitle>
        {/if}
        <DrawerDescription>
          {@render displayBadges()}
        </DrawerDescription>
      </DrawerHeader>
      {@render command()}
      <DrawerFooter>
        <Button onclick={dismiss}>{$t`Done`}</Button>
      </DrawerFooter>
    </DrawerContent>
  </Drawer>
{:else}
  <Popover bind:open>
    <PopoverTrigger child={trigger} />
    <PopoverContent
      class="p-0 w-(--bits-popover-anchor-width) min-w-64 max-w-[min(28rem,calc(100vw-1rem))]"
      align="start"
      sticky="always"
      side="bottom"
      avoidCollisions
      onOpenAutoFocus={(e) => {
        if (isLong && !typeToFilter.active) return;
        e.preventDefault();
        if (typeToFilter.active) typeToFilter.focusFilter();
        else listRef?.focus();
      }}
    >
      {@render command()}
    </PopoverContent>
  </Popover>
{/if}
