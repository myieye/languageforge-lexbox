<script lang="ts">
  import {page} from '$app/state';
  import {BadgeButton} from '$lib/components/Badges';
  import CopyToClipboardButton from '$lib/components/CopyToClipboardButton.svelte';
  import {Modal} from '$lib/components/modals';
  import {Button, Checkbox, Select} from '$lib/forms';
  import {ProjectRole} from '$lib/gql/types';
  import t, {date} from '$lib/i18n';
  import {
    approvePerson,
    createProjectLink,
    declinePerson,
    getProjectLink,
    getWaitingPeople,
    turnProjectLink,
    type ManagedProjectLink,
    type WaitingPerson,
  } from '$lib/project-link';
  import type {LexAuthUser} from '$lib/user';
  import {onMount} from 'svelte';
  import {renderSVG} from 'uqr';
  import {_refreshProjectMembers, type Project} from './+page';

  interface Props {
    project: Project;
  }

  const {project}: Props = $props();

  let modal: Modal | undefined = $state();
  // undefined: this server has no project links
  let link = $state<ManagedProjectLink | null>();
  let waiting = $state<WaitingPerson[]>([]);
  let notAdded = $state('');
  let making = $state(false);
  let tooManyLinks = $state(false);
  let busy = $state(false);

  let role = $state<ProjectRole.EditorLite | ProjectRole.Observer>(ProjectRole.EditorLite);
  let days = $state('7');
  let maxPeople = $state('25');
  let requiresApproval = $state(false);

  const url = $derived(link ? `${page.url.origin}/join#${link.key}` : '');
  const works = $derived(!!link && !link.turnedOff && !link.makerIsNoManager && new Date(link.expiresAt) > new Date());

  onMount(async () => {
    link = await getProjectLink(project.id);
  });

  async function load(): Promise<void> {
    link = await getProjectLink(project.id);
    waiting = link?.waiting ? await getWaitingPeople(project.id) : [];
  }

  async function open(): Promise<void> {
    await load();
    making = !link;
    tooManyLinks = false;
    notAdded = '';
    requiresApproval = project.isConfidential !== false;
    await modal?.openModal(true, true);
  }

  async function change(action: () => Promise<ManagedProjectLink | undefined>): Promise<void> {
    busy = true;
    tooManyLinks = false;
    try {
      const changed = await action();
      if (!changed) {
        await load();
        making = !link; // so that they can still turn it off
        tooManyLinks = true;
        return;
      }
      link = changed;
      waiting = link.waiting ? waiting : [];
      making = false;
    } catch (error) {
      await load(); // another manager may have changed the link
      throw error;
    } finally {
      busy = false;
    }
  }

  function create(): Promise<void> {
    return change(() => createProjectLink(project.id, {role, days: Number(days), maxPeople: Number(maxPeople), requiresApproval}));
  }

  async function answer(action: () => Promise<void>): Promise<void> {
    busy = true;
    notAdded = '';
    try {
      await action();
    } finally {
      await load();
      busy = false;
    }
  }

  function approve({id}: ManagedProjectLink, {userId, name}: WaitingPerson): Promise<void> {
    return answer(async () => {
      const result = await approvePerson(project.id, id, userId);
      if (result === 'JOINED' || result === 'ALREADY_MEMBER') await _refreshProjectMembers(project.code, (page.data.user as LexAuthUser).isAdmin);
      else if (result === 'FULL') notAdded = $t('project_page.invite_link.not_added_full', {name});
      else notAdded = $t('project_page.invite_link.not_added', {name});
    });
  }

  function decline({id}: ManagedProjectLink, {userId}: WaitingPerson): Promise<void> {
    return answer(() => declinePerson(project.id, id, userId));
  }

  function turn({id, turnedOff}: ManagedProjectLink): Promise<void> {
    return change(() => turnProjectLink(project.id, id, turnedOff));
  }
</script>

{#if link !== undefined}
  <BadgeButton variant="badge-success" icon="i-mdi-link-variant" onclick={open}>
    {$t('project_page.invite_link.button')}{link?.waiting ? ` (${link.waiting})` : ''}
  </BadgeButton>

  <Modal bind:this={modal} bottom>
    <h2 class="text-xl mb-4">{$t('project_page.invite_link.title')}</h2>
    <div class="space-y-4">
      {#if link && !making}
        <p>
          <strong>
            {#if link.makerIsNoManager}
              {$t('project_page.invite_link.maker_is_no_manager')}
            {:else if link.turnedOff}
              {$t('project_page.invite_link.off')}
            {:else if !works}
              {$t('project_page.invite_link.expired')}
            {:else}
              {$t('project_page.invite_link.on')}
            {/if}
          </strong>
          {link.role === ProjectRole.Observer ? $t('project_role.observer') : $t('project_role.editor_lite')},
          {$t('project_page.invite_link.joined', {joined: link.joined, max: link.maxPeople})},
          {$t('project_page.invite_link.ends', {date: $date(link.expiresAt)})}
        </p>
        {#if link.waiting}
          <p>{$t('project_page.invite_link.waiting', {count: link.waiting})}</p>
          {#if !works}
            <p>{$t('project_page.invite_link.cannot_approve')}</p>
          {/if}
          <ul class="space-y-2 max-h-64 overflow-y-auto">
            {#each waiting as person (person.userId)}
              <li class="flex flex-wrap items-center gap-2">
                <span class="grow break-words min-w-0">
                  <strong>{person.login ?? $t('project_page.invite_link.no_verified_address')}</strong>
                  <bdi>"{person.name}"</bdi>
                </span>
                <Button size="btn-sm" variant="btn-primary" disabled={busy || !works} onclick={() => link && approve(link, person)}>
                  {$t('project_page.invite_link.approve')}
                </Button>
                <Button size="btn-sm" disabled={busy} onclick={() => link && decline(link, person)}>
                  {$t('project_page.invite_link.decline')}
                </Button>
              </li>
            {/each}
          </ul>
        {/if}
        {#if notAdded}
          <p class="text-error">{notAdded}</p>
        {/if}
        {#if works}
          <p>
            {#if link.role === ProjectRole.Observer}
              {link.requiresApproval ? $t('project_page.invite_link.who_can_ask') : $t('project_page.invite_link.who_can_use_it')}
            {:else}
              {link.requiresApproval ? $t('project_page.invite_link.who_can_ask_editor') : $t('project_page.invite_link.who_can_use_it_editor')}
            {/if}
          </p>
          <div class="join w-full">
            <input
              class="input input-bordered join-item w-full"
              readonly
              value={url}
              aria-label={$t('project_page.invite_link.title')}
            />
            <CopyToClipboardButton textToCopy={url} join />
          </div>
          <img
            class="w-56 mx-auto"
            alt={$t('project_page.invite_link.qr_code')}
            src={`data:image/svg+xml,${encodeURIComponent(renderSVG(url))}`}
          />
        {/if}
      {:else}
        <Select label={$t('project_role.label')} bind:value={role}>
          <option value={ProjectRole.EditorLite}>{$t('project_role.editor_lite_description')}</option>
          <option value={ProjectRole.Observer}>{$t('project_role.observer_description')}</option>
        </Select>
        <Select label={$t('project_page.invite_link.days_label')} bind:value={days}>
          {#each [1, 7, 30] as count (count)}
            <option value={`${count}`}>{$t('project_page.invite_link.days', {count})}</option>
          {/each}
        </Select>
        <Select label={$t('project_page.invite_link.people_label')} bind:value={maxPeople}>
          {#each [1, 10, 25, 100] as count (count)}
            <option value={`${count}`}>{count}</option>
          {/each}
        </Select>
        <Checkbox label={$t('project_page.invite_link.approval')} bind:value={requiresApproval} />
        {#if link}
          <p>
            {$t('project_page.invite_link.replaces')}
            {#if link.waiting}
              {$t('project_page.invite_link.replaces_waiting')}
            {/if}
          </p>
        {/if}
      {/if}
      {#if tooManyLinks}
        <p class="text-error" role="alert">
          {link ? $t('project_page.invite_link.too_many_links') : $t('project_page.invite_link.too_many_links_none')}
        </p>
      {/if}
    </div>
    {#snippet actions()}
      {#if link && !making}
        {#if !link.makerIsNoManager}
          <Button loading={busy} onclick={() => link && turn(link)}>
            {link.turnedOff ? $t('project_page.invite_link.turn_on') : $t('project_page.invite_link.turn_off')}
          </Button>
        {/if}
        <Button onclick={() => {
          making = true;
          tooManyLinks = false;
        }}>{$t('project_page.invite_link.make_new')}</Button>
      {:else}
        <Button variant="btn-primary" loading={busy} onclick={create}>{$t('project_page.invite_link.make')}</Button>
      {/if}
    {/snippet}
  </Modal>
{/if}
