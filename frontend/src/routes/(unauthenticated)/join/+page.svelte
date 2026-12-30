<script lang="ts">
  import {replaceState} from '$app/navigation';
  import {resolve} from '$app/paths';
  import {page} from '$app/state';
  import OpenInFwLite from '$lib/components/OpenInFwLite.svelte';
  import {Button} from '$lib/forms';
  import {ProjectRole} from '$lib/gql/types';
  import t from '$lib/i18n';
  import {TitlePage} from '$lib/layout';
  import {joinProject, lastOpenedLink, openLink, pendingKey, type ProjectLinkView} from '$lib/project-link';
  import type {LexAuthUser} from '$lib/user';
  import {returnUrlQuery} from '$lib/util/returnUrl';
  import {onMount} from 'svelte';

  // the key stays behind, it never goes into a return url
  const returnHere = returnUrlQuery('/join');

  const user = $derived(page.data.user as LexAuthUser | null);
  // logs out first: the login page sends people who are logged in straight back here
  const loginUrl = $derived(user ? resolve(`/logout${returnHere}`) : resolve(`/login${returnHere}`));

  let key: string | undefined;
  let view = $state<ProjectLinkView>();
  let joining = $state(false);
  let opening = $state(false);

  const code = $derived(view?.projectCode ?? '');
  const project = $derived($t('join_project.project', {code, project: view?.projectName ?? ''}));

  onMount(load);

  async function tryAgain(): Promise<void> {
    opening = true;
    try {
      await load();
    } finally {
      opening = false;
    }
  }

  async function load(): Promise<void> {
    const keyInAddress = window.location.hash.slice(1);
    key = keyInAddress || pendingKey.get();
    if (key) {
      view = await openLink(key);
      // back in the address, so that the page can still be opened in another browser
      if (!keyInAddress) replaceState(resolve(`/join#${key}`), {});
      if (view.answer === 'LOGIN_REQUIRED' || view.answer === 'TOO_MANY_TRIES') pendingKey.set(key);
      else pendingKey.clear();
    } else {
      view = user ? await lastOpenedLink() : {answer: 'LINK_NOT_FOUND'};
    }
  }

  function keepKey(): void {
    if (key) pendingKey.set(key);
  }

  async function join(): Promise<void> {
    if (!view?.linkId) return;
    joining = true;
    try {
      const answer = await joinProject(key, view.linkId);
      view = {...view, answer};
      if (answer === 'JOINED' || answer === 'ALREADY_MEMBER') {
        key = undefined;
        replaceState(resolve('/join'), {});
      }
    } finally {
      joining = false;
    }
  }
</script>

<svelte:window onhashchange={() => window.location.hash && load()} />

<svelte:head>
  <meta name="robots" content="noindex" />
</svelte:head>

{#snippet invitation()}
  {#if view?.projectName}
    <p class="text-lg">
      {#if view.invitedBy}
        {$t('join_project.invited_by', {manager: view.invitedBy})}
      {/if}
      <strong>{project}</strong>
    </p>
    <p>
      {view.role === ProjectRole.Observer ? $t('join_project.role_viewer') : $t('join_project.role_editor_lite')}
    </p>
  {:else}
    <p>{$t('join_project.log_in_to_see')}</p>
  {/if}
{/snippet}

{#snippet logInOrRegister()}
  <div class="flex flex-wrap gap-4">
    <!-- eslint-disable-next-line svelte/no-navigation-without-resolve -->
    <a class="btn btn-primary" href={loginUrl} data-sveltekit-reload>{$t('login.button_login')}</a>
    <a class="btn btn-primary" href={resolve(`/register${returnHere}`)}>{$t('register.title')}</a>
  </div>
{/snippet}

<TitlePage title={$t('join_project.title')}>
  <div class="space-y-4">
    {#if !view}
      <span class="loading loading-spinner"></span>
    {:else if view.answer === 'LOGIN_REQUIRED'}
      {@render invitation()}
      <p>{$t('join_project.account_needed')}</p>
      {@render logInOrRegister()}
    {:else if view.answer === 'TOO_MANY_TRIES'}
      <p>{$t('join_project.too_many_tries')}</p>
      <Button variant="btn-primary" loading={opening} onclick={tryAgain}>{$t('join_project.try_again')}</Button>
      {#if !user}
        <p>{$t('join_project.too_many_tries_log_in')}</p>
        {@render logInOrRegister()}
      {/if}
    {:else if view.answer === 'CAN_JOIN' || view.answer === 'EMAIL_NOT_VERIFIED'}
      {@render invitation()}
      <p>
        {$t('join_project.joining_as', {name: user?.name ?? '', login: user?.emailOrUsername ?? ''})}
        <!-- eslint-disable-next-line svelte/no-navigation-without-resolve -->
        <a class="link" href={loginUrl} data-sveltekit-reload onclick={keepKey}>{$t('join_project.not_you')}</a>
      </p>
      {#if view.answer === 'EMAIL_NOT_VERIFIED'}
        <p>{$t('join_project.verify_email')}</p>
        <Button variant="btn-primary" onclick={load}>{$t('join_project.check_again')}</Button>
      {:else}
        {#if view.requiresApproval}
          <p>{$t('join_project.needs_approval')}</p>
        {/if}
        <Button variant="btn-primary" loading={joining} onclick={join}>
          {view.requiresApproval ? $t('join_project.ask_button') : $t('join_project.join_button')}
        </Button>
      {/if}
    {:else if view.answer === 'JOINED' || view.answer === 'ALREADY_MEMBER'}
      <p class="text-lg">
        {view.answer === 'JOINED' ? $t('join_project.joined') : $t('join_project.already_member')}
        <strong>{project}</strong>
      </p>
      {#if view.projectId}
        <OpenInFwLite projectId={view.projectId} />
      {/if}
      <a class="btn" href={resolve(`/project/${code}`)}>{$t('join_project.open_project')}</a>
    {:else if view.answer === 'WAITING'}
      {@render invitation()}
      <p>{$t('join_project.waiting')}</p>
    {:else if view.answer === 'DECLINED'}
      <p>{$t('join_project.declined')}</p>
    {:else if view.answer === 'REMOVED_BY_MANAGER'}
      <p>{$t('join_project.removed')}</p>
    {:else}
      <p class="text-lg">{$t('join_project.dead_link')}</p>
      {#if view.answer === 'FULL'}
        <p>{$t('join_project.full')}</p>
      {:else if view.answer === 'EXPIRED'}
        <p>{$t('join_project.expired')}</p>
      {/if}
      <p>{$t('join_project.ask_for_new_link')}</p>
    {/if}
  </div>
</TitlePage>
