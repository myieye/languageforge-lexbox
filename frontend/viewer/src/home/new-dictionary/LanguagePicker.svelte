<script lang="ts">
  import type {ILanguageSuggestion} from '$lib/dotnet-types';
  import {Button, XButton} from '$lib/components/ui/button';
  import {Command, CommandGroup, CommandInput, CommandItem, CommandList} from '$lib/components/ui/command';
  import {Drawer, DrawerContent, DrawerHeader, DrawerTitle, DrawerTrigger} from '$lib/components/ui/drawer';
  import {Icon} from '$lib/components/ui/icon';
  import Input from '$lib/components/ui/input/input.svelte';
  import Label from '$lib/components/ui/label/label.svelte';
  import {Popover, PopoverContent, PopoverTrigger} from '$lib/components/ui/popover';
  import {OPEN_CHEVRON, OPEN_TRIGGER, OPTION_ROW} from '$lib/components/ui/select/select-list';
  import {IsMobile} from '$lib/hooks/is-mobile.svelte';
  import {onErrorEvent} from '$lib/errors/global-errors';
  import {cn} from '$lib/utils';
  import {useBackHandler} from '$lib/utils/back-handler.svelte';
  import {resource, watch} from 'runed';
  import {tick} from 'svelte';
  import {plural, t} from 'svelte-i18n-lingui';
  import {unlistedLanguageCode, type ChosenLanguage} from './new-dictionary';

  interface Props {
    id: string;
    title: string;
    value?: ChosenLanguage;
    /** Shown until something is typed */
    suggestions?: ChosenLanguage[];
    /** Whether a language without a code can be named instead */
    allowUnlisted?: boolean;
    search: (query: string) => Promise<ILanguageSuggestion[]>;
    invalid?: boolean;
    describedby?: string;
    disabled?: boolean;
  }

  let {
    id,
    title,
    value = $bindable(),
    suggestions = [],
    allowUnlisted = false,
    search,
    invalid = false,
    describedby,
    disabled = false,
  }: Props = $props();

  const MIN_QUERY_LENGTH = 2;

  let open = $state(false);
  let query = $state('');
  let naming = $state(false);
  let unlistedName = $state('');
  let triggerRef = $state<HTMLButtonElement | null>(null);
  let searchInput = $state<HTMLInputElement | null>(null);
  let nameInput = $state<HTMLInputElement | null>(null);
  // Decided when it opens, or the on-screen keyboard could swap them
  let useDrawer = $state(IsMobile.value);
  const uid = $props.id();

  useBackHandler({addToStack: () => open && !useDrawer, onBack: () => open = false, key: `language-picker-${uid}`});

  watch(() => open, () => {
    query = '';
    naming = false;
  });
  $effect.pre(() => {
    if (!open) useDrawer = IsMobile.value;
  });

  const typed = $derived(query.trim());
  // One character can be a whole word in some scripts
  const canSearch = $derived(typed.length >= MIN_QUERY_LENGTH || /[^\p{ASCII}]/u.test(typed));
  const results = resource(() => canSearch ? typed : '', async (text, _prev, {signal}) => {
    if (!text) return {text, languages: []};
    const languages = await search(text);
    // Searches can't be cancelled, so drop the result if a newer one has started
    signal.throwIfAborted();
    return {text, languages};
  }, {debounce: 200});
  $effect(() => {
    if (results.error) onErrorEvent(results.error);
  });
  const languages = $derived<(ChosenLanguage & {matchedName?: string})[]>(canSearch ? results.current?.languages ?? [] : typed ? [] : suggestions);
  const upToDate = $derived(results.current?.text === typed && !results.loading);

  function choose(language: ChosenLanguage) {
    value = {code: language.code, name: language.name, country: language.country, moreCountries: language.moreCountries};
    open = false;
  }

  async function nameUnlisted() {
    unlistedName = typed;
    naming = true;
    await tick();
    nameInput?.focus();
  }

  async function backToSearch() {
    naming = false;
    await tick();
    searchInput?.focus();
  }

  function useUnlisted(e: Event) {
    e.preventDefault();
    // Svelte events bubble through portals, and this isn't the form around the picker
    e.stopPropagation();
    const name = unlistedName.trim();
    if (name) choose({code: unlistedLanguageCode(name), name});
  }

  function countries(language: ChosenLanguage): string {
    if (!language.country) return '';
    return language.moreCountries ? $t`${language.country} and ${language.moreCountries} more` : language.country;
  }
</script>

{#snippet trigger({props}: {props: Record<string, unknown>})}
  <Button
    {...props}
    {id}
    bind:ref={triggerRef}
    {disabled}
    variant="outline"
    role="combobox"
    aria-expanded={open}
    aria-invalid={invalid}
    aria-describedby={describedby}
    class={cn('w-full h-auto min-h-10 px-3 justify-between whitespace-normal text-start aria-invalid:border-destructive', OPEN_TRIGGER)}
  >
    {#if value}
      <span class="min-w-0 break-words"><bdi>{value.name}</bdi> <span class="text-muted-foreground font-normal">({value.code})</span></span>
    {:else}
      <span class="text-muted-foreground">{$t`Select a language`}</span>
    {/if}
    <Icon icon="i-mdi-chevron-down" class={cn('size-5 shrink-0 opacity-50', OPEN_CHEVRON, open && 'rotate-180')} />
  </Button>
{/snippet}

{#snippet picker()}
  {#if naming}
    <form class="p-4 space-y-3" onsubmit={useUnlisted}>
      <div class="flex items-center gap-1 -ms-2">
        <Button variant="ghost" size="icon" icon="i-mdi-arrow-left" iconProps={{class: 'rtl:rotate-180'}} title={$t`Back`} onclick={() => void backToSearch()} />
        <span class="font-medium">{$t`My language isn't listed`}</span>
      </div>
      <div class="space-y-1.5">
        <Label for="{uid}-name">{$t`Language name`}</Label>
        <Input id="{uid}-name" bind:ref={nameInput} bind:value={unlistedName} maxlength={100} autocapitalize="words" autocomplete="off" aria-describedby="{uid}-code" />
      </div>
      <p id="{uid}-code" class="text-sm text-muted-foreground">
        {$t`Every language has a short code. Yours will be ${unlistedLanguageCode(unlistedName)}, and you can't change it later. If others work on this language too, ask them for their code first. If it is another one, go back and search for it. If you can't find it, work in their dictionary instead of starting a new one.`}
      </p>
      <Button type="submit" class="w-full" disabled={!unlistedName.trim()}>{$t`Use this language`}</Button>
    </form>
  {:else}
    <Command shouldFilter={false} class="h-auto min-h-0 flex-1 outline-none">
      <CommandInput bind:ref={searchInput} bind:value={query} autofocus placeholder={$t`Search by language name or code`} aria-label={$t`Search by language name or code`}>
        {#if query}
          <XButton
            onclick={() => { query = ''; searchInput?.focus(); }}
            onkeydown={(e: KeyboardEvent) => (e.key === 'Enter' || e.key === ' ') && e.stopPropagation()}
            aria-label={$t`Clear`} />
        {/if}
      </CommandInput>
      <CommandList class={cn('flex-1 max-h-none transition-opacity', canSearch && !upToDate && 'opacity-60')}>
        <CommandGroup>
          {#each languages as language (language.code)}
            <CommandItem value={language.code} onSelect={() => choose(language)} class={OPTION_ROW} aria-checked={value?.code === language.code}>
              <span class="min-w-0 flex-1">
                <span class="flex justify-between gap-3">
                  <bdi class="break-words min-w-0">{language.name}</bdi>
                  <span class="text-muted-foreground shrink-0">{language.code}</span>
                </span>
                {#if language.country || language.matchedName}
                  <span class="block text-xs text-muted-foreground break-words">
                    {countries(language)}
                    {#if language.matchedName}
                      <span>{language.country ? '· ' : ''}{$t`Also called ${language.matchedName}`}</span>
                    {/if}
                  </span>
                {/if}
              </span>
            </CommandItem>
          {/each}
        </CommandGroup>
        <p role="status" class={cn('px-4 text-sm text-muted-foreground', languages.length ? 'sr-only' : 'py-4')}>
          {#if !canSearch}
            {#if typed || !suggestions.length}{$t`Type at least 2 letters.`}{/if}
          {:else if results.error}
            {$t`Couldn't search the languages.`}
            <Button variant="link" size="sm" onclick={() => void results.refetch()}>{$t`Try again`}</Button>
          {:else if !upToDate}
            {$t`Searching...`}
          {:else if !languages.length}
            {$t`No languages found. Try another spelling, or another name for the language.`}
          {:else}
            {$plural(languages.length, {one: '# language found', other: '# languages found'})}
          {/if}
        </p>
      </CommandList>
    </Command>
    {#if allowUnlisted}
      <div class="border-t p-1">
        <Button variant="ghost" class="w-full justify-start" icon="i-mdi-plus" onclick={() => void nameUnlisted()}>{$t`My language isn't listed`}</Button>
      </div>
    {/if}
  {/if}
{/snippet}

{#if useDrawer}
  <Drawer bind:open>
    <DrawerTrigger child={trigger} />
    <DrawerContent handle={true} class="overflow-hidden">
      <DrawerHeader class="text-start py-2">
        <DrawerTitle>{title}</DrawerTitle>
      </DrawerHeader>
      <div class="flex h-[55dvh] flex-col overflow-y-auto pb-2">
        {@render picker()}
      </div>
    </DrawerContent>
  </Drawer>
{:else}
  <Popover bind:open>
    <PopoverTrigger child={trigger} />
    <PopoverContent class="p-0 w-(--bits-popover-anchor-width) min-w-64" align="start" side="bottom" aria-label={title}>
      <!-- A fixed height, so that it doesn't jump while the results change -->
      <div class="flex h-80 max-h-(--bits-popover-content-available-height) flex-col overflow-y-auto">
        {@render picker()}
      </div>
    </PopoverContent>
  </Popover>
{/if}
