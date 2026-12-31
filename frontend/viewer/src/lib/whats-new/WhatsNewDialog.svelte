<script lang="ts">
  import {t} from 'svelte-i18n-lingui';
  import ResponsiveDialog from '$lib/components/responsive-dialog/responsive-dialog.svelte';
  import {Button} from '$lib/components/ui/button';
  import {Icon} from '$lib/components/ui/icon';
  import Anchor from '$lib/components/ui/anchor/anchor.svelte';
  import {docsUrl, releaseNotesUrl} from '$lib/updates/utils';
  import {queueHistoryChange} from '$lib/utils/history';
  import type {View} from '$project/ProjectSidebar.svelte';
  import {confirmLeave} from '$lib/utils/leave-guard';
  import {tick} from 'svelte';
  import type {WhatsNewEntry} from './entries';
  import {whatsNew} from './whats-new.svelte';

  type Props = {
    open: boolean;
    /** The views that "Show me" can open. None outside of a dictionary. */
    views?: readonly View[];
    /** Closes what is open under the dialog. */
    closeAlso?: () => void;
    showView?: (view: View) => void;
    /** Where the focus goes, because the button that opened the dialog may be gone by then. */
    returnFocusTo?: HTMLElement | null;
  };

  let {open = $bindable(), views = [], closeAlso, showView, returnFocusTo}: Props = $props();
  const id = $props.id();

  $effect(() => {
    if (!open) return;
    void whatsNew.markSeen();
    return () => whatsNew.stopAnnouncing();
  });

  async function showMe(view: View) {
    if (!await confirmLeave()) return;
    open = false;
    closeAlso?.();
    // Closing removes the dialog's step from the history; navigating before that would break Back
    await tick();
    await queueHistoryChange(() => showView?.(view), 'whats-new');
  }

  function onCloseAutoFocus(event: Event) {
    if (!returnFocusTo) return;
    event.preventDefault();
    returnFocusTo.focus();
  }

  /** Plain primary fails 4.5:1 as text in the dark blue theme */
  const LINK = 'px-0 h-11 md:h-8 dark:text-[color-mix(in_oklab,var(--primary)_70%,white)]';
</script>

{#snippet list(entries: readonly WhatsNewEntry[])}
  <ul class="flex flex-col gap-3">
    {#each entries as entry (entry.id)}
      {@const headlineId = `${id}-${entry.id}`}
      <li class="flex flex-col items-start border-l-2 border-primary/40 pl-3">
        <span id={headlineId}>{$t(entry.headline)}</span>
        <div class="flex flex-wrap gap-x-6">
          {#if entry.showMe && views.includes(entry.showMe)}
            {@const view = entry.showMe}
            <Button variant="link" class={LINK} aria-describedby={headlineId} onclick={() => showMe(view)}>
              {$t`Show me`}
            </Button>
          {/if}
          {#if entry.docs}
            <Button
              variant="link"
              class={LINK}
              aria-describedby={headlineId}
              href={docsUrl(entry.docs)}
              target="_blank"
              rel="noopener noreferrer"
            >
              {$t`Read more`}
              <Icon icon="i-mdi-open-in-new" class="size-4" />
            </Button>
          {/if}
        </div>
      </li>
    {/each}
  </ul>
{/snippet}

<ResponsiveDialog bind:open title={$t`What's new`} contentProps={{onCloseAutoFocus}}>
  <div class="flex flex-col gap-4">
    {#if whatsNew.new.length}
      <h3 class="font-semibold">{$t`New for you`}</h3>
      {@render list(whatsNew.new)}
      {#if whatsNew.earlier.length}
        <h3 class="font-semibold">{$t`Earlier`}</h3>
      {/if}
    {/if}
    {@render list(whatsNew.earlier)}
    <Anchor variant="text" class="text-sm self-center" href={releaseNotesUrl} target="_blank" rel="noopener noreferrer">
      {$t`Release notes`}
      <Icon icon="i-mdi-open-in-new" class="size-4" />
    </Anchor>
  </div>
</ResponsiveDialog>
