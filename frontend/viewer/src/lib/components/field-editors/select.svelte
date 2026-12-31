<script lang="ts" generics="MutableValue">
  import {Button, XButton} from '$lib/components/ui/button';
  import {Popover, PopoverContent, PopoverTrigger} from '$lib/components/ui/popover';
  import {IsMobile} from '$lib/hooks/is-mobile.svelte';
  import {t} from 'svelte-i18n-lingui';
  import {Command, CommandEmpty, CommandGroup, CommandInput, CommandItem, CommandList} from '../ui/command';
  import {Drawer, DrawerContent, DrawerFooter, DrawerHeader, DrawerTitle, DrawerTrigger} from '../ui/drawer';
  import {Icon} from '../ui/icon';
  import type {ConditionalKeys, Primitive, ReadonlyDeep} from 'type-fest';
  import {cn} from '$lib/utils';
  import {watch} from 'runed';
  import {tick} from 'svelte';
  import {computeCommandScore} from 'bits-ui';
  import CommandSeparator from '../ui/command/command-separator.svelte';
  import MatchReason from '../ui/select/match-reason.svelte';
  import type {IconClass} from '$lib/icon-class';
  import OptionPath from '../ui/select/option-path.svelte';
  import {ancestorsOf, type OptionTree} from '../ui/select/option-tree';
  import ReadonlyField from './readonly-field.svelte';
  import {tryUseFieldBody, useFieldReadonly} from '../editor/field/field-root.svelte';
  import OptionIndicator from '../ui/select/option-indicator.svelte';
  import LoadMoreTrigger from '../ui/select/load-more-trigger.svelte';
  import {useKeepHighlight, watchLateResults} from '../ui/select/keep-highlight.svelte';
  import {useTypeToFilter} from '../ui/select/type-to-filter.svelte';
  import {
    LONG_LIST,
    OPEN_CHEVRON,
    OPEN_TRIGGER,
    OPTION_ROW,
    tabWithinFilter,
    trackActiveDescendant,
    type OptionMatch,
  } from '../ui/select/select-list';
  import {useOpenedEmpty} from '../ui/select/opened-empty.svelte';

  type Value = ReadonlyDeep<MutableValue>;

  const fieldLabelId = tryUseFieldBody()?.labelId;

  let {
    value = $bindable(),
    ...constProps
  }: {
    value?: Value;
    options: ReadonlyArray<Value>;
    /** Replaces the default filter, which only looks at the label */
    search?: (filter: string) => OptionMatch<Value>[];
    /** Shows the path to the options in search results */
    tree?: OptionTree<Value>;
    readonly?: boolean;
    clearable?: boolean | 'row' | 'button';
    idSelector: ConditionalKeys<Value, Primitive> | ((value: Value) => Primitive);
    labelSelector: ConditionalKeys<Value, string> | ((value: Value) => string);
    groupSelector?: (value: Value) => string;
    /** Options with a reason are shown with it, but can't be picked */
    disabledReason?: (value: Value) => string | undefined;
    placeholder?: string;
    filterPlaceholder?: string;
    emptyResultsPlaceholder?: string;
    drawerTitle?: string;
    /** Id of the label, when it isn't in a field */
    labelledBy?: string;
    onchange?: (value: Value | undefined) => void;
    class?: string;
    /** A last row that does something else than choosing a value; it gets what was typed in the filter */
    action?: {label: string; icon: IconClass; onSelect: (filter: string) => void};
  } = $props();

  const {
    options,
    search,
    tree,
    clearable = false,
    idSelector,
    labelSelector,
    groupSelector,
    disabledReason,
    placeholder,
    filterPlaceholder,
    emptyResultsPlaceholder,
    drawerTitle,
    labelledBy,
    onchange,
    class: className,
    action,
  } = $derived(constProps);
  const labelId = $derived(labelledBy ?? fieldLabelId);
  const fieldReadonly = useFieldReadonly(() => constProps.readonly);
  const readonly = $derived(fieldReadonly.current);

  function getId(value: Value): Primitive {
    if (typeof idSelector === 'function') return idSelector(value);
    return value[idSelector] as Primitive;
  }

  function getLabel(value: Value): string {
    if (typeof labelSelector === 'function') return labelSelector(value);
    return value[labelSelector] as string;
  }

  let open = $state(false);
  let filterValue = $state('');
  let triggerRef = $state<HTMLButtonElement | null>(null);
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

  let highlighted = $state('');
  const keepHighlight = useKeepHighlight(
    () => listRef,
    () => highlighted,
    (value) => (highlighted = value),
  );

  watch(
    () => open,
    () => {
      if (!typeToFilter.active) filterValue = '';
      extraPages = 0;
      if (open && value && !typeToFilter.active) {
        const current = itemValue(value);
        // After mount: the command list highlights its first item once the items register
        requestAnimationFrame(() => {
          if (typeToFilter.active) return;
          highlighted = current;
          void tick().then(() =>
            commandRef?.querySelector('[data-command-item][data-selected]')?.scrollIntoView({block: 'nearest'}),
          );
        });
      }
    },
  );

  function itemValue(option: Value): string {
    return getLabel(option).toLocaleLowerCase() + String(getId(option));
  }

  const openedEmpty = useOpenedEmpty(
    () => open,
    () => options.length,
  );
  const isLong = $derived(options.length >= LONG_LIST || openedEmpty.current);
  const showFilter = $derived(isLong || typeToFilter.active);
  // Going back to a popover would replace the trigger just when it gets the focus back
  const useDrawer = $derived(IsMobile.value && (isLong || openedEmpty.ever));
  const showNoneRow = $derived(clearable === true || clearable === 'row');

  function dismiss() {
    open = false;
  }

  // Tab closes and moves on from the trigger, since the list is portalled away from the form.
  function onkeydown(e: KeyboardEvent) {
    if (e.key !== 'Tab' || tabWithinFilter(e)) return;
    e.stopPropagation();
    open = false;
    triggerRef?.focus();
  }

  function selectValue(newValue: Value | undefined) {
    if ((newValue && getId(newValue)) === (value && getId(value))) {
      open = false;
      return;
    }
    value = newValue;
    onchange?.(newValue);
    open = false;
  }

  const searchMatches = $derived(filterValue ? search?.(filterValue) : undefined);
  const matchReasons = $derived(new Map(searchMatches?.map(({option, reason}) => [getId(option), reason])));
  const filteredOptions = $derived.by(() => {
    if (searchMatches) return searchMatches.map(({option}) => option);
    const filterValueLower = filterValue.toLocaleLowerCase();
    return options
      .map((option) => ({
        option,
        rank: computeCommandScore(getLabel(option).toLocaleLowerCase(), filterValueLower),
      }))
      .filter((result) => result.rank > 0)
      .sort((a, b) => b.rank - a.rank)
      .map((result) => result.option);
  });

  // Without a filter, the window starts a little above the current value so it's rendered and can be highlighted.
  const PAGE_SIZE = 30;
  const ROWS_ABOVE_VALUE = 20;
  let extraPages = $state(0);
  watch(
    () => filterValue,
    () => {
      extraPages = 0;
    },
  );
  watchLateResults(
    () => filterValue,
    () => filteredOptions,
    () => highlighted,
    itemValue,
    (index) => {
      extraPages = Math.max(extraPages, Math.floor(index / PAGE_SIZE));
      keepHighlight(undefined, false);
    },
  );
  const valueIndex = $derived.by(() => {
    if (filterValue || !value) return -1;
    const currentId = getId(value);
    return filteredOptions.findIndex((option) => getId(option) === currentId);
  });
  const renderStart = $derived(Math.max(0, valueIndex - ROWS_ABOVE_VALUE));
  const renderEnd = $derived(valueIndex + 1 + PAGE_SIZE * (1 + extraPages));
  const renderedOptions = $derived(filteredOptions.slice(renderStart, renderEnd));
  const renderedGroups = $derived.by(() => {
    if (!groupSelector) return [{heading: undefined, options: renderedOptions}];
    const groups: {heading: string; options: Value[]}[] = [];
    for (const option of renderedOptions) {
      const heading = groupSelector(option);
      const group = groups.find((g) => g.heading === heading);
      if (group) group.options.push(option);
      else groups.push({heading, options: [option]});
    }
    return groups;
  });
</script>

{#snippet valueText()}
  {#if value}
    <span class="x-ellipsis mr-4 text-sm font-medium" dir="auto">
      {getLabel(value) || $t`Untitled`}
    </span>
  {:else}
    <span class="text-muted-foreground x-ellipsis mr-4 text-sm font-medium">
      {placeholder ?? $t`None`}
      <!-- ensures that baseline alignment works for consumers of this component -->
      &nbsp;
    </span>
  {/if}
{/snippet}

{#snippet trigger({props}: {props: Record<string, unknown>})}
  <!-- Labelled by the field's label plus itself, so the chosen value stays part of the name -->
  <!-- Pressed here, not on the Button, so the chevron overlay moves with it. -->
  <div class="relative w-full transition-transform has-[>[role=combobox]:active]:press-wide">
    <Button
      bind:ref={triggerRef}
      variant="outline"
      {...props}
      role="combobox"
      aria-labelledby={labelId && `${labelId} ${String(props.id)}`}
      aria-expanded={open}
      onkeydowncapture={typeToFilter.onkeydown}
      class={cn('w-full h-auto min-h-10 px-3 justify-between active:scale-100', OPEN_TRIGGER, className)}
    >
      {@render valueText()}
    </Button>
    <div class="absolute right-0 z-10 top-1/2 -translate-y-1/2 flex items-center gap-0.5 pointer-events-none">
      {#if clearable === true || clearable === 'button'}
        <XButton
          onclick={() => selectValue(undefined)}
          aria-label={$t`Clear`}
          class={cn('pointer-events-auto bg-transparent', value || 'invisible')}
        />
      {/if}
      <Icon
        icon="i-mdi-chevron-down"
        class={cn('mr-3 size-5 shrink-0 opacity-50', OPEN_CHEVRON, open && 'rotate-180')}
      />
    </div>
  </div>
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
    <CommandList
      bind:ref={listRef}
      tabindex={-1}
      class={cn(useDrawer ? 'h-75' : 'max-h-72', 'outline-none', action && 'scroll-pb-15')}
    >
      <!-- The action counts as an item, so without results the message needs a push -->
      <CommandEmpty forceMount={!!action && !!filterValue && !filteredOptions.length}
        >{emptyResultsPlaceholder ?? $t`No items found`}</CommandEmpty
      >
      {#if showNoneRow && !filterValue}
        <CommandGroup>
          <CommandItem
            onSelect={() => selectValue(undefined)}
            aria-checked={!value}
            class={cn(OPTION_ROW, 'text-muted-foreground')}
          >
            <span class="min-w-0 flex-1">{placeholder ?? $t`None`}</span>
            <OptionIndicator state={!value} />
          </CommandItem>
        </CommandGroup>
        <CommandSeparator />
      {/if}
      {#if renderStart > 0}
        <div class="text-muted-foreground text-sm px-2 py-1.5">
          {$t`Refine your filter to see more...`}
        </div>
      {/if}
      {#each renderedGroups as group, g (group.heading ?? '')}
        {#if g > 0}
          <CommandSeparator forceMount />
        {/if}
        <CommandGroup heading={group.heading}>
          {#each group.options as option (getId(option))}
            {@const label = getLabel(option)}
            {@const reason = matchReasons.get(getId(option))}
            {@const path = tree && filterValue ? ancestorsOf(option, tree.parent).map(tree.pathName) : []}
            {@const selected = !!value && getId(value) === getId(option)}
            {@const problem = disabledReason?.(option)}
            <CommandItem
              disabled={!!problem}
              keywords={[label.toLocaleLowerCase()]}
              value={itemValue(option)}
              onSelect={() => selectValue(option)}
              class={cn(OPTION_ROW, label || 'text-muted-foreground', 'data-disabled:opacity-100')}
              aria-label={[
                problem ? `${label} (${problem})` : label,
                reason,
                path.length && $t`below ${path.join(', ')}`,
              ]
                .filter(Boolean)
                .join(', ')}
              aria-checked={selected}
            >
              <span class="min-w-0 flex-1 break-words">
                <bdi class={cn(problem && 'opacity-50')}>{label || $t`Untitled`}</bdi>
                {#if problem}
                  <span class="block text-xs text-muted-foreground">{problem}</span>
                {/if}
                <OptionPath {path} />
                <MatchReason {reason} filter={filterValue} />
              </span>
              <OptionIndicator state={selected} />
            </CommandItem>
          {/each}
          {#if g === renderedGroups.length - 1 && renderEnd < filteredOptions.length}
            <LoadMoreTrigger root={listRef} rendered={extraPages} bind:highlighted onLoadMore={() => extraPages++} />
          {/if}
        </CommandGroup>
      {/each}
      {#if action}
        <CommandGroup class="sticky bottom-0 border-t bg-popover">
          <CommandItem
            value="action"
            onSelect={() => {
              const filter = filterValue;
              open = false;
              action.onSelect(filter);
            }}
            class={OPTION_ROW}
          >
            <Icon icon={action.icon} />
            <span class="min-w-0 flex-1">{action.label}</span>
          </CommandItem>
        </CommandGroup>
      {/if}
    </CommandList>
  </Command>
{/snippet}

{#if readonly}
  <ReadonlyField>
    {@render valueText()}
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
        if (!typeToFilter.active) return;
        e.preventDefault();
        typeToFilter.focusFilter();
      }}
    >
      <DrawerHeader class="text-left py-2">
        {#if drawerTitle}
          <DrawerTitle class="mb-2">{drawerTitle}</DrawerTitle>
        {/if}
      </DrawerHeader>
      {@render command()}
      <DrawerFooter>
        <Button variant="secondary" onclick={dismiss}>
          {$t`Cancel`}
        </Button>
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
