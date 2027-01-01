<script lang="ts">
  import {locale, t} from 'svelte-i18n-lingui';
  import {navigate} from 'svelte-routing';
  import {tick} from 'svelte';
  import {Button} from '$lib/components/ui/button';
  import * as Dialog from '$lib/components/ui/dialog';
  import Input, {inputVariants} from '$lib/components/ui/input/input.svelte';
  import Label from '$lib/components/ui/label/label.svelte';
  import {Icon} from '$lib/components/ui/icon';
  import {cn} from '$lib/utils';
  import {useBackHandler} from '$lib/utils/back-handler.svelte';
  import {useProjectsService} from '$lib/services/service-provider';
  import {usePlatformFeaturesService} from '$lib/services/platform-features-service';
  import NameDialog from '$lib/author/NameDialog.svelte';
  import Select from '$lib/components/field-editors/select.svelte';
  import {DotnetService, type IServerStatus} from '$lib/dotnet-types';
  import {useLocalAuthorName} from '$lib/author/local-author-name.svelte';
  import {hasFlag} from '$lib/feature-flags/feature-flags.svelte';
  import LanguagePicker from './LanguagePicker.svelte';
  import {appLanguage, appLanguages, type ChosenLanguage} from './new-dictionary';

  const projectsService = useProjectsService();
  const platformFeatures = usePlatformFeaturesService();
  const localAuthorName = useLocalAuthorName();
  let nameDialog = $state<NameDialog>();

  let open = $state(false);
  let loading = $state(false);
  let submitted = $state(false);
  let form = $state<HTMLFormElement>();
  useBackHandler({addToStack: () => open && !loading, onBack: () => open = false, key: 'new-dictionary-dialog'});

  let words = $state<ChosenLanguage>();
  let meanings = $state<ChosenLanguage>();
  // undefined until the user types a name of their own
  let typedName = $state<string>();
  const name = $derived(typedName ?? words?.name ?? '');
  let askForAuthorName = $state(false);
  let authorName = $state('');
  let accounts = $state<IServerStatus[]>([]);
  // undefined while loading; null when we don't know their Lexbox account, so they're credited by a local name
  let account = $state<IServerStatus | null>();
  let accountsLoaded: Promise<void> | undefined;

  const wordsError = $derived(submitted && !words ? $t`Select the language of the words` : undefined);
  const meaningsError = $derived(submitted && !meanings ? $t`Select the language of the meanings` : undefined);
  const nameError = $derived(submitted && !name.trim() ? $t`Enter a name for the dictionary` : undefined);
  const authorNameMissing = $derived(askForAuthorName && account === null && !authorName.trim());
  const authorNameError = $derived(submitted && authorNameMissing ? $t`Enter your name` : undefined);
  const showFolderHint = $derived(platformFeatures.features.supportsFolderSync && hasFlag('folder-sync'));

  export function openDialog() {
    submitted = false;
    loading = false;
    words = undefined;
    meanings = appLanguage($locale);
    typedName = undefined;
    askForAuthorName = !localAuthorName.current;
    authorName = '';
    accounts = [];
    account = undefined;
    accountsLoaded = loadLexboxAccounts();
    void projectsService.searchLanguages(''); // loads the languages, so that the first search is fast
    if (askForAuthorName) void platformFeatures.service.suggestedAuthorName().then(suggested => { if (!authorName && suggested) authorName = suggested; });
    open = true;
  }

  async function loadLexboxAccounts() {
    // Hosts without Lexbox login (e.g. Storybook) have no auth service
    const authService = window.lexbox.ServiceProvider.tryGetService(DotnetService.AuthService);
    try {
      const servers = await authService?.servers() ?? [];
      accounts = servers.filter(s => s.loggedIn);
      account = accounts[0] ?? await projectsService.knownLexboxAccount() ?? null;
    } catch (e) {
      account = null;
      throw e;
    }
  }

  async function create(e: Event) {
    e.preventDefault();
    if (loading) return;
    submitted = true;
    if (askForAuthorName) {
      // Only then is it known whether to ask for their name
      loading = true;
      await accountsLoaded?.catch(() => {});
      loading = false;
    }
    if (!words || !meanings || !name.trim() || authorNameMissing) {
      await tick();
      form?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus();
      return;
    }
    loading = true;
    try {
      if (account === null && askForAuthorName) await localAuthorName.set(authorName.trim());
      const code = await projectsService.createProject(name.trim(),
        {code: words.code, name: words.name},
        {code: meanings.code, name: meanings.name},
        account?.loggedIn ? account.server : undefined);
      open = false;
      await tick(); // the back handler removes its history entry first
      navigate(`/project/${code}/browse`);
    } finally {
      loading = false;
    }
  }

  function accountLabel(account: IServerStatus): string {
    return `${account.loggedInAs ?? ''} (${account.displayName})`;
  }

  function countries(language: ChosenLanguage): string {
    return language.moreCountries ? $t`${language.country ?? ''} and ${language.moreCountries} more` : language.country ?? '';
  }
</script>

{#snippet fieldError(id: string, error: string | undefined)}
  {#if error}
    <p {id} class="text-destructive text-sm">{error}</p>
  {/if}
{/snippet}

<Dialog.Root bind:open>
  <Dialog.DialogContent
    class="sm:min-w-0 sm:w-[32rem] content-start"
    hideClose={loading}
    interactOutsideBehavior={loading ? 'ignore' : 'close'}
    escapeKeydownBehavior={loading ? 'ignore' : 'close'}>
    <form bind:this={form} onsubmit={create} novalidate class="contents">
      <Dialog.DialogHeader>
        <Dialog.DialogTitle>{$t`New dictionary`}</Dialog.DialogTitle>
        <Dialog.DialogDescription>
          {$t`Does your team already have a dictionary on Lexbox, the website for sharing dictionaries? Then log in and download that one. The two can't be combined later.`}
        </Dialog.DialogDescription>
      </Dialog.DialogHeader>
      <div class="flex flex-col gap-1.5">
        <Label for="new-dictionary-words">{$t`Language of the words`}</Label>
        <LanguagePicker id="new-dictionary-words" title={$t`Language of the words`} bind:value={words} allowUnlisted disabled={loading}
          search={query => projectsService.searchLanguages(query)} invalid={!!wordsError}
          describedby={cn('new-dictionary-words-help', wordsError && 'new-dictionary-words-error')} />
        {@render fieldError('new-dictionary-words-error', wordsError)}
        <p id="new-dictionary-words-help" class="text-sm text-muted-foreground">
          {#if words}
            {#if words.country}<span class="block">{countries(words)}</span>{/if}
            {$t`Check that this is right: you can't change the language later.`}
          {:else}
            {$t`The language your dictionary is about.`}
          {/if}
        </p>
      </div>
      <div class="flex flex-col gap-1.5">
        <Label for="new-dictionary-meanings">{$t`Language of the meanings`}</Label>
        <LanguagePicker id="new-dictionary-meanings" title={$t`Language of the meanings`} bind:value={meanings} suggestions={appLanguages()} disabled={loading}
          search={query => projectsService.searchLanguages(query)} invalid={!!meaningsError}
          describedby={cn('new-dictionary-meanings-help', meaningsError && 'new-dictionary-meanings-error')} />
        {@render fieldError('new-dictionary-meanings-error', meaningsError)}
        <p id="new-dictionary-meanings-help" class="text-sm text-muted-foreground">{$t`The language you explain the words in.`}</p>
      </div>
      <div class="flex flex-col gap-1.5">
        <Label for="new-dictionary-name">{$t`Dictionary name`}</Label>
        <Input id="new-dictionary-name" bind:value={() => name, value => typedName = value} maxlength={100} autocapitalize="sentences" autocomplete="off" disabled={loading}
          aria-invalid={!!nameError} aria-describedby={nameError ? 'new-dictionary-name-error' : undefined} />
        {@render fieldError('new-dictionary-name-error', nameError)}
      </div>
      <!-- waits for the Lexbox account, so the row can't turn from an input into plain text while the user types -->
      {#if accounts.length > 1}
        <Label class="flex flex-col items-stretch gap-1.5">
          {$t`Author`}
          <Select options={accounts} bind:value={() => account ?? undefined, a => account = a} idSelector={a => a.server.id} labelSelector={accountLabel} />
        </Label>
      {:else if account === null && askForAuthorName}
        <div class="flex flex-col gap-1.5">
          <Label for="new-dictionary-author">{$t`Your name`}</Label>
          <Input id="new-dictionary-author" bind:value={authorName} maxlength={60} autocomplete="name" autocapitalize="words" disabled={loading}
            aria-invalid={!!authorNameError} aria-describedby={cn('new-dictionary-author-help', authorNameError && 'new-dictionary-author-error')} />
          {@render fieldError('new-dictionary-author-error', authorNameError)}
          <p id="new-dictionary-author-help" class="text-sm text-muted-foreground">{$t`This lets others see which changes you made.`}</p>
        </div>
      {:else if account === null}
        <div class="flex flex-col gap-1.5">
          <span class="text-sm leading-none font-medium">{$t`Your name`}</span>
          <button type="button" class={cn(inputVariants({variant: 'shell'}), 'px-3 bg-muted dark:bg-muted hover:bg-input dark:hover:bg-muted/50 cursor-pointer focus-visible:border-ring focus-visible:ring-ring/50 focus-visible:ring-[3px]')}
            onclick={() => void nameDialog?.ask()}>
            <span class="truncate">{localAuthorName.current}</span>
            <span class="flex items-center gap-1.5 shrink-0 font-medium"><Icon icon="i-mdi-pencil" class="size-4" />{$t`Change`}</span>
          </button>
        </div>
      {/if}
      <div class="rounded-md border p-3 text-sm flex gap-3">
        <Icon icon="i-mdi-information-outline" class="size-5 shrink-0" />
        <div class="space-y-1">
          <p class="font-medium">{$t`This dictionary is only on this device`}</p>
          <p>{$t`It isn't backed up: if this device is lost or broken, the dictionary is lost too. You can't share it through Lexbox or open it in FieldWorks Classic yet.`}</p>
          {#if showFolderHint}
            <p>{$t`You can keep a copy on a USB drive: open "Sync changes" in the dictionary and choose "USB drive / folder".`}</p>
          {/if}
        </div>
      </div>
      <Dialog.DialogFooter>
        <Button type="button" onclick={() => open = false} variant="secondary" disabled={loading}>{$t`Cancel`}</Button>
        <Button type="submit" disabled={loading} {loading}>{$t`Create dictionary`}</Button>
      </Dialog.DialogFooter>
    </form>
  </Dialog.DialogContent>
</Dialog.Root>
<NameDialog bind:this={nameDialog} />
