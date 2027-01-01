<script lang="ts" module>
  type Step = FindProjectState | 'Checking';
</script>

<script lang="ts">
  import ResponsiveDialog from '$lib/components/responsive-dialog/responsive-dialog.svelte';
  import {Button} from '$lib/components/ui/button';
  import {DotnetService, LoginResult, type ILexboxServer} from '$lib/dotnet-types';
  import {FwEventType} from '$lib/dotnet-types/generated-types/FwLiteShared/Events/FwEventType';
  import {FindProjectState} from '$lib/dotnet-types/generated-types/FwLiteShared/Projects/FindProjectState';
  import type {IFindProjectResult} from '$lib/dotnet-types/generated-types/FwLiteShared/Projects/IFindProjectResult';
  import type {IOpenProjectRequest} from '$lib/dotnet-types/generated-types/FwLiteShared/Projects/IOpenProjectRequest';
  import {useEventBus} from '$lib/services/event-bus';
  import {tryUseService, useAuthService, useProjectsService} from '$lib/services/service-provider';
  import {watch} from 'runed';
  import {onMount} from 'svelte';
  import {navigate} from 'svelte-routing';
  import {t} from 'svelte-i18n-lingui';
  import {downloadProject, projectDownloads} from './project-downloads.svelte';
  import {hasUnsavedText} from './unsaved-text';

  // Any app or web page can send a link to a project. So nothing is downloaded, opened or logged in to
  // until the user says so, except that a project on this device opens when there's no page to lose.

  const CHECKING_DELAY = 300;
  const ONLY_EXPLAINED = [
    FindProjectState.Downloading, FindProjectState.NotAMember, FindProjectState.NotSetUpForFwLite,
    FindProjectState.CodeInUse, FindProjectState.LocalProjectUnreadable,
  ];

  let request = $state.raw<IOpenProjectRequest>();
  let result = $state.raw<IFindProjectResult>();
  let open = $state(false);
  let unsavedText = $state(false);
  let loggingIn = $state(false);
  let loginCancelled = $state(false);
  let server = $state('');
  let content = $state<HTMLElement>();

  const project = $derived(result?.project);
  const name = $derived(project?.name ?? '');
  const account = $derived(result?.loggedInAs ?? '');
  const step = $derived<Step>(result?.state ?? 'Checking');
  const title = $derived(step === FindProjectState.CanDownload ? $t`Download project`
    : step === FindProjectState.NotAvailable || step === FindProjectState.NotAMember ? $t`Project not available`
    : $t`Open project`);

  onMount(() => void receive({atStart: true}));
  useEventBus().onEventType(FwEventType.OpenProjectRequested, () => void receive());

  watch(() => projectDownloads.finished, () => {
    if (step === FindProjectState.Downloading) void find({ask: true});
  }, {lazy: true});

  $effect(() => {
    void step; // the button that had the focus may be gone
    if (open && document.activeElement === document.body) content?.focus();
  });

  async function receive({atStart = false, onlyNewer = false} = {}): Promise<void> {
    if (loggingIn && open) return; // looked for again once that's done
    const next = await tryUseService(DotnetService.OpenProjectService)?.pendingRequest();
    if (!next) return;
    if (next.link === request?.link) {
      // they may have joined since the last answer
      if (result && !onlyNewer) await find({ask: true});
      return;
    }
    request = next;
    server = next.server.displayName;
    loginCancelled = false;
    await find({atStart});
  }

  async function find({atStart = false, ask = false} = {}): Promise<void> {
    const current = request;
    if (!current) return;
    result = undefined;
    const showChecking = setTimeout(() => open = true, CHECKING_DELAY);
    try {
      const found = await tryUseService(DotnetService.OpenProjectService)!.findProject(current);
      if (current !== request) return; // closed, or a newer link arrived
      result = found;
      unsavedText = hasUnsavedText(ownDialog());
      if (found.state === FindProjectState.OnThisDevice && !ask && canOpenWithoutAsking(found.project!.code, atStart)) openProject();
      else open = true;
    } catch (error) {
      if (current === request) close();
      throw error;
    } finally {
      clearTimeout(showChecking);
    }
  }

  function canOpenWithoutAsking(code: string, atStart: boolean): boolean {
    return isOpen(code) || (!unsavedText && (atStart || location.pathname === '/'));
  }

  function isOpen(code: string): boolean {
    const page = `/project/${encodeURIComponent(code)}`;
    return location.pathname === page || location.pathname.startsWith(`${page}/`);
  }

  function ownDialog(): HTMLElement | null | undefined {
    return content?.closest<HTMLElement>('[role=dialog]');
  }

  function openProject(): void {
    const code = project!.code;
    close();
    if (!isOpen(code)) navigate(`/project/${encodeURIComponent(code)}`);
  }

  function download(): void {
    const downloaded = project!;
    const answered = request!;
    close();
    void downloadProject(useProjectsService(), downloaded, () => {
      if (request) return; // busy with another link
      request = answered;
      result = {state: FindProjectState.OnThisDevice, project: downloaded};
      unsavedText = hasUnsavedText();
      if (canOpenWithoutAsking(downloaded.code, false)) openProject();
      else open = true;
    }).then(() => projectDownloads.refreshHome());
  }

  function close(): void {
    const answered = request;
    const duringLogin = loggingIn;
    open = false;
    request = undefined;
    loggingIn = false; // the browser may never come back
    if (!answered) return;
    const finished = tryUseService(DotnetService.OpenProjectService)?.finishRequest(answered);
    if (duringLogin) void finished?.then(() => receive()); // a link that arrived meanwhile hasn't been shown
  }

  async function logIn(signIn: (server: ILexboxServer) => Promise<LoginResult>): Promise<void> {
    const asked = request!;
    loggingIn = true;
    loginCancelled = false;
    let loginResult: LoginResult;
    try {
      loginResult = await signIn(asked.server);
    } finally {
      if (request === asked) loggingIn = false;
    }
    if (loginResult === LoginResult.Success) projectDownloads.refreshHome();
    await receive({onlyNewer: true});
    if (request !== asked) return; // closed, or a newer link arrived
    if (loginResult === LoginResult.Success) await find();
    else if (loginResult === LoginResult.Offline) result = {state: FindProjectState.Offline};
    else loginCancelled = true;
  }
</script>

<!-- The text gets the focus, not a button: someone may be typing when this opens -->
<ResponsiveDialog
  bind:open={() => open, (value) => { if (!value) close(); }}
  {title}
  contentProps={{
    class: 'sm:min-w-0 sm:w-[min(calc(100%-32px),30rem)]',
    onOpenAutoFocus: (e) => { e.preventDefault(); content?.focus(); },
  }}
>
  <div bind:this={content} tabindex="-1" role="status" class="outline-none space-y-2 break-words">
    {#if step === 'Checking'}
      <p>{$t`Looking for the project...`}</p>
    {:else if step === FindProjectState.Downloading}
      <p>{$t`"${name}" is already being downloaded.`}</p>
    {:else if step === FindProjectState.OnThisDevice}
      {#if unsavedText}
        <p>{$t`You have something open that may have unsaved text. If you open "${name}" now, that text may be lost.`}</p>
      {:else}
        <p>{$t`"${name}" is on this device.`}</p>
      {/if}
    {:else if step === FindProjectState.CanDownload}
      <p>{$t`"${name}" isn't on this device yet.`}</p>
      <p class="text-muted-foreground text-sm">{$t`Logged in as ${account}`}</p>
    {:else if step === FindProjectState.NotLoggedIn}
      <p>{$t`Log in to ${server} to see this project.`}</p>
    {:else if step === FindProjectState.NotAvailable}
      <p>{$t`${account} can't open this project on ${server}. You may need a different account, or a project manager may still need to add you.`}</p>
      <p class="text-muted-foreground text-sm">{$t`If you change the account, your projects from ${server} on this device will use the new account too. Projects that it can't open won't sync until you log in with the old account again.`}</p>
    {:else if step === FindProjectState.NotAMember}
      <p>{$t`You aren't a member of this project. You can still download it with its code: choose "Download unlisted project" on the home screen.`}</p>
    {:else if step === FindProjectState.NotSetUpForFwLite}
      <p>{$t`"${name}" is not yet set up for FieldWorks Lite. Ask a project manager to set it up on ${server}.`}</p>
    {:else if step === FindProjectState.CodeInUse}
      <p>{$t`Another project on this device uses the same code, so "${name}" can't be downloaded.`}</p>
    {:else if step === FindProjectState.LocalProjectUnreadable}
      <p>{$t`A project with the same code is on this device, but it can't be read. It may be the same project, so don't delete it. Restart the app and try again.`}</p>
    {:else if step === FindProjectState.Offline}
      <p>{$t`This project isn't on this device. To download it, check your internet connection, then try again.`}</p>
    {:else}
      <p>{$t`Something went wrong on ${server}. Please try again later.`}</p>
    {/if}
    {#if loginCancelled}
      <p>{$t`Login cancelled.`}</p>
    {/if}
  </div>
  <div class="flex flex-wrap justify-end gap-2 max-sm:pt-4">
    {#if step === FindProjectState.OnThisDevice && unsavedText}
      <Button variant="secondary" onclick={openProject}>{$t`Discard and open`}</Button>
      <Button onclick={close}>{$t`Keep editing`}</Button>
    {:else}
      {@const canAct = step !== 'Checking' && !ONLY_EXPLAINED.includes(step)}
      <Button variant="secondary" onclick={close}>{canAct || step === 'Checking' ? $t`Cancel` : $t`Close`}</Button>
      {#if step === FindProjectState.OnThisDevice}
        <Button onclick={openProject}>{$t`Open project`}</Button>
      {:else if step === FindProjectState.CanDownload}
        <Button icon="i-mdi-book-arrow-down-outline" onclick={download}>{$t`Download`}</Button>
      {:else if step === FindProjectState.NotLoggedIn}
        <Button icon="i-mdi-login" loading={loggingIn} onclick={() => logIn(s => useAuthService().signInWebView(s))}>{$t`Log in`}</Button>
      {:else if step === FindProjectState.NotAvailable}
        <Button loading={loggingIn} onclick={() => logIn(s => useAuthService().signInWithAnotherAccount(s))}>{$t`Use a different account`}</Button>
      {:else if canAct}
        <Button onclick={() => find()}>{$t`Try again`}</Button>
      {/if}
    {/if}
  </div>
</ResponsiveDialog>
