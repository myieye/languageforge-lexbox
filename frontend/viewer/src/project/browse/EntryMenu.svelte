<script lang="ts">
  import {t} from 'svelte-i18n-lingui';
  import {useMultiWindowService} from '$lib/services/multi-window-service';
  import type {IEntry} from '$lib/dotnet-types';
  import type {Snippet} from 'svelte';
  import {unwrittenName} from '$lib/components/dictionary/unwritten-word';
  import {useWritingSystemService} from '$project/data';
  import {useDialogsService} from '$lib/services/dialogs-service';
  import {useProjectEventBus} from '$lib/services/event-bus';
  import {useMiniLcmApi} from '$lib/services/service-provider';
  import {deleteWarning} from '$lib/entry-editor/variant-links';
  import {pt} from '$lib/views/view-text';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {useFeatures} from '$lib/services/feature-service';
  import HistoryView from '$lib/history/HistoryView.svelte';
  import * as ResponsiveMenu from '$lib/components/responsive-menu';
  import {useAppLauncherService} from '$lib/services/app-launcher-service';
  import {isEmbeddedInAnotherApp} from '$lib/utils/window-messages';
  import {IsMobile} from '$lib/hooks/is-mobile.svelte';
  import OpenInFieldWorksButton from '$lib/components/OpenInFieldWorksButton.svelte';
  import {navigate, useRouter} from 'svelte-routing';
  import {useDeletedNotice} from '$lib/restore/deleted-notice';
  import MergePicker from '$lib/merge/MergePicker.svelte';
  import {mergeParams} from '$lib/utils/search-params';
  import {usePluginService} from '$project/data/plugin-service.svelte';

  const multiWindowService = useMultiWindowService();
  const dialogsService = useDialogsService();
  const projectEventBus = useProjectEventBus();
  const writingSystemService = useWritingSystemService();
  const miniLcmApi = useMiniLcmApi();
  const viewService = useViewService();
  const deletedNotice = useDeletedNotice();

  let { entry, contextMenu = false, review = undefined, children = undefined }: {
    entry: IEntry;
    contextMenu?: boolean;
    /** Only for a word that is open: a row of the list doesn't show enough of a word to say that it was checked. */
    review?: {reviewed: boolean, mark: () => void, remove: () => void};
    children?: Snippet
  } = $props();

  // Display only (the delete prompt): the subscript tells homographs apart
  const headword = $derived(entry
    ? writingSystemService.viewBestHeadwordWithHomograph(entry, viewService.currentView) || unwrittenName(entry, writingSystemService.vernacular)
    : $t`Untitled`);

  let open = $state(false);
  let showMergePicker = $state(false);
  // Mounted when it is first needed: every row of the list has this menu
  let mergePickerUsed = $state(false);

  async function onDelete() {
    // The prompt names this entry, so delete this one even if `entry` changes while it is open.
    const {id} = entry;
    const name = headword;
    if (!await dialogsService.promptDelete(pt($t`entry`, $t`word`, viewService.currentView), name, {warning: deleteWarning(entry)})) return;
    // The open entry stays on the screen with a bar that says so. From the list, it would just be gone.
    const showNotice = contextMenu ? await deletedNotice.prepare(id, name) : undefined;
    await miniLcmApi.deleteEntry(id);
    projectEventBus.notifyEntryDeleted(id);
    showNotice?.();
  }

  function mergeWith(other: IEntry) {
    navigate(`${$base.uri}/merge?${mergeParams(entry.id, other.id)}`);
  }

  const features = useFeatures();
  let showHistoryView = $state(false);
  const appLauncher = useAppLauncherService();
  // Without a launcher the page itself follows a link to FieldWorks. The apps that embed us block that, after the project was closed.
  const canOpenInFieldWorks = $derived(features.openWithFlex && (appLauncher || (!IsMobile.value && !isEmbeddedInAnotherApp())));

  const {base} = useRouter();
  const pluginService = usePluginService();
  // Only plugins that declare `fwlite-plugin-contexts: entry` belong in an entry's menu.
  const plugins = $derived(features.plugins ? pluginService.pluginsForContext('entry') : []);
  // Prime the lazy plugin resource so the submenu isn't empty the first time the menu opens.
  $effect(() => {
    if (features.plugins) void pluginService.current;
  });
  function openInPlugin(pluginId: string) {
    navigate(`${$base.uri}/plugins/${pluginId}?entryId=${entry.id}`);
  }
</script>
{#if features.history}
  <HistoryView bind:open={showHistoryView} id={entry.id} {entry} hideEntryActions/>
{/if}

{#if mergePickerUsed}
  <MergePicker bind:open={showMergePicker} {entry} onpick={mergeWith} />
{/if}

<ResponsiveMenu.Root {contextMenu} bind:open>
  <ResponsiveMenu.Trigger {children} />
  <ResponsiveMenu.Content>
    {#if features.write}
      <ResponsiveMenu.Item icon="i-mdi-delete" onSelect={onDelete}>
        {pt($t`Delete entry`, $t`Delete word`, viewService.currentView)}
      </ResponsiveMenu.Item>
    {/if}
    {#if features.mergeEntries}
      <ResponsiveMenu.Item icon="i-mdi-call-merge" onSelect={() => showMergePicker = mergePickerUsed = true}>
        {pt($t`Merge with another entry`, $t`Merge with another word`, viewService.currentView)}
      </ResponsiveMenu.Item>
    {/if}
    {#if features.history}
      <ResponsiveMenu.Item icon="i-mdi-history" onSelect={() => showHistoryView = true}>
        {$t`History`}
      </ResponsiveMenu.Item>
    {/if}
    {#if review}
      {#if review.reviewed}
        <ResponsiveMenu.Item icon="i-mdi-check-circle-outline" onSelect={review.remove}>
          {$t`Remove reviewed mark`}
        </ResponsiveMenu.Item>
      {:else}
        <ResponsiveMenu.Item icon="i-mdi-check-circle-outline" onSelect={review.mark}>
          {$t`Mark reviewed`}
        </ResponsiveMenu.Item>
      {/if}
    {/if}
    {#if multiWindowService}
      <ResponsiveMenu.Item icon="i-mdi-open-in-new" onSelect={() => void multiWindowService.openEntryInNewWindow(entry.id)}>
        {$t`Open in new window`}
      </ResponsiveMenu.Item>
    {/if}
    {#if canOpenInFieldWorks}
      <ResponsiveMenu.Item>
        {#snippet child({props})}
          <OpenInFieldWorksButton {entry} {...props} />
        {/snippet}
      </ResponsiveMenu.Item>
    {/if}
    {#each plugins as plugin (plugin.id)}
      <ResponsiveMenu.Item icon="i-mdi-puzzle" onSelect={() => openInPlugin(plugin.id)}>
        {$t`Open in ${plugin.name}`}
      </ResponsiveMenu.Item>
    {/each}
  </ResponsiveMenu.Content>
</ResponsiveMenu.Root>
