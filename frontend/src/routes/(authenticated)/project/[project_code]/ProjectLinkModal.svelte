<script lang="ts">
  import {page} from '$app/state';
  import {BadgeButton} from '$lib/components/Badges';
  import CopyToClipboardButton from '$lib/components/CopyToClipboardButton.svelte';
  import {Modal} from '$lib/components/modals';
  import {Button, Checkbox, Select} from '$lib/forms';
  import {ProjectRole} from '$lib/gql/types';
  import t, {date} from '$lib/i18n';
  import {createProjectLink, getProjectLink, turnProjectLink, type ManagedProjectLink} from '$lib/project-link';
  import {onMount} from 'svelte';
  import {renderSVG} from 'uqr';
  import type {Project} from './+page';

  interface Props {
    project: Project;
  }

  const {project}: Props = $props();

  let modal: Modal | undefined = $state();
  // undefined: this server has no project links
  let link = $state<ManagedProjectLink | null>();
  let making = $state(false);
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

  async function open(): Promise<void> {
    link = await getProjectLink(project.id);
    making = !link;
    requiresApproval = project.isConfidential !== false;
    await modal?.openModal(true, true);
  }

  async function change(action: () => Promise<ManagedProjectLink>): Promise<void> {
    busy = true;
    try {
      link = await action();
      making = false;
    } finally {
      busy = false;
    }
  }

  function create(): Promise<void> {
    return change(() => createProjectLink(project.id, {role, days: Number(days), maxPeople: Number(maxPeople), requiresApproval}));
  }

  function turn(on: boolean): Promise<void> {
    return change(() => turnProjectLink(project.id, on));
  }
</script>

{#if link !== undefined}
  <BadgeButton variant="badge-success" icon="i-mdi-link-variant" onclick={open}>
    {$t('project_page.invite_link.button')}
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
        {/if}
        {#if works}
          <p>{$t('project_page.invite_link.who_can_use_it')}</p>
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
          <p>{$t('project_page.invite_link.replaces')}</p>
        {/if}
      {/if}
    </div>
    {#snippet actions()}
      {#if link && !making}
        {#if !link.makerIsNoManager}
          <Button loading={busy} onclick={() => turn(!!link?.turnedOff)}>
            {link.turnedOff ? $t('project_page.invite_link.turn_on') : $t('project_page.invite_link.turn_off')}
          </Button>
        {/if}
        <Button onclick={() => (making = true)}>{$t('project_page.invite_link.make_new')}</Button>
      {:else}
        <Button variant="btn-primary" loading={busy} onclick={create}>{$t('project_page.invite_link.make')}</Button>
      {/if}
    {/snippet}
  </Modal>
{/if}
