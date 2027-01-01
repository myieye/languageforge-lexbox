<script lang="ts">
  import * as Alert from '$lib/components/ui/alert';
  import {Button, XButton} from '$lib/components/ui/button';
  import {Icon} from '$lib/components/ui/icon';
  import {Skeleton} from '$lib/components/ui/skeleton';
  import type {IEntry} from '$lib/dotnet-types';
  import {keepNotificationsAbove} from '$lib/notifications/notification-offset.svelte';
  import {AppNotification} from '$lib/notifications/notifications';
  import {useFeatures} from '$lib/services/feature-service';
  import {useProjectEventBus} from '$lib/services/event-bus';
  import {useSaveHandler} from '$lib/services/save-event-service.svelte';
  import {useMiniLcmApi} from '$lib/services/service-provider';
  import {cameFromDuplicates, entryBrowseParams, MergeParam} from '$lib/utils/search-params';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {pt} from '$lib/views/view-text';
  import {useWritingSystemService, useCustomFieldDefinitions} from '$project/data';
  import {useProjectContext} from '$project/project-context.svelte';
  import {watch} from 'runed';
  import {onDestroy, tick} from 'svelte';
  import {navigate, useLocation, useRouter} from 'svelte-routing';
  import {plural, t} from 'svelte-i18n-lingui';
  import {useMergeLabels} from './merge-labels';
  import {areLinkedThroughOthers} from './merge-links';
  import {mergeRequest} from './merge-plan';
  import {MergeState} from './merge-state.svelte';
  import {findMergedInto, useMergeUndo} from './merge-undo.svelte';
  import MergeResult from './MergeResult.svelte';

  const api = useMiniLcmApi();
  const projectContext = useProjectContext();
  const isFieldWorksProject = $derived(projectContext.projectType === 'fwdata' || !!projectContext.projectData?.fwProjectId);
  const features = useFeatures();
  const saveHandler = useSaveHandler();
  const eventBus = useProjectEventBus();
  const viewService = useViewService();
  const labels = useMergeLabels();
  const mergeUndo = useMergeUndo();
  const customFields = useCustomFieldDefinitions();
  const writingSystemService = useWritingSystemService();
  const location = useLocation();
  const {base} = useRouter();
  const view = $derived(viewService.currentView);

  const params = $derived(new URLSearchParams($location.search));
  const entryId = $derived(params.get(MergeParam.EntryId) ?? '');
  const otherId = $derived(params.get(MergeParam.OtherId) ?? '');

  let merge = $state.raw<MergeState>();
  /** One of the two doesn't exist (any more). `into` is where it was merged, if it was */
  let missing = $state.raw<{into?: IEntry}>();
  let linkedThroughOthers = $state<boolean>();
  let changedElsewhere = $state(false);
  let saving = $state(false);
  let announcement = $state('');
  /** Somebody who goes elsewhere while the merge is slow stays there */
  let hasLeft = false;
  onDestroy(() => hasLeft = true);
  let heading = $state<HTMLElement>();
  let footerHeight = $state(0);
  // The message about the last merge would cover the buttons
  $effect(() => keepNotificationsAbove(footerHeight));

  watch([() => entryId, () => otherId], () => {
    merge = undefined;
    missing = undefined;
    changedElsewhere = false;
    void load();
  });

  async function load() {
    const ids = [entryId, otherId];
    const isCurrent = () => ids[0] === entryId && ids[1] === otherId;
    // An edit made just before coming here may still be on its way
    await tick();
    await saveHandler.settled();
    const [entries] = await Promise.all([read(ids), customFields.refetch()]);
    if (!isCurrent() || !entries) return;
    // FieldWorks itself merges the words of a project that can't undo it
    merge = new MergeState(entries[0], entries[1], customFields.current, features.undoMergeEntries ? undefined : writingSystemService.defaultVernacular?.wsId);
    void checkLinks();
    await tick();
    heading?.focus();
  }

  /** @returns the two words, or nothing when one is gone. The page then says so. */
  async function read(ids: string[]): Promise<[IEntry, IEntry] | undefined> {
    const [first, second] = await Promise.all(ids.map(id => api.getEntry(id)));
    if (first && second && first.id !== second.id) return [first, second];
    const merged = await findMergedInto(api, first ? ids[1] : ids[0]);
    if (ids[0] === entryId && ids[1] === otherId) missing = {into: merged?.entry};
    return undefined;
  }

  async function checkLinks() {
    if (!merge) return;
    const {target, source} = merge;
    linkedThroughOthers = undefined;
    const linked = await areLinkedThroughOthers(api, target, source);
    if (merge && [merge.target, merge.source].every(entry => entry === target || entry === source)) linkedThroughOthers = linked;
  }

  /** @returns whether the user has seen the words as they are now */
  async function isUpToDate(): Promise<boolean> {
    const current = merge;
    const entries = await read([entryId, otherId]);
    if (!entries || !current || merge !== current) return false;
    if (!current.refresh(entries)) return true;
    changedElsewhere = true;
    void checkLinks();
    return false;
  }

  eventBus.onEntriesChanged(({changedEntryIds, deletedEntryIds}) => {
    if (saving || !merge) return;
    // A link of another word can close a circle
    if (![...changedEntryIds, ...deletedEntryIds].some(id => id === entryId || id === otherId)) void checkLinks();
    else void isUpToDate();
  });

  const plan = $derived(merge?.plan);
  /** FieldWorks has fields of a sense, such as its status, that have room for one value and that FieldWorks Lite doesn't read */
  const joinsMeanings = $derived(!!plan && [...plan.groups.values()].some(ids => ids.length > 1));
  const problem = $derived.by(() => {
    if (plan?.problem === 'morphType') return $t`One is a stem and the other an affix, so they can't be merged.`;
    if (plan?.problem === 'loop' || linkedThroughOthers) {
      return $t`They can't be merged, because one is linked to the other through another word. Remove one of those links first.`;
    }
    return undefined;
  });
  const canMerge = $derived(!!merge && !missing && !problem && linkedThroughOthers === false && features.mergeEntries);
  const lost = $derived(plan ? plan.dropped.length + plan.lostFormatting.length + (plan.linksBetween ? 1 : 0) : 0);

  /** Where Cancel and a finished merge lead */
  function leave(id: string) {
    // Back, and not to the list anew: otherwise every merge would add a step to the way out of the list
    if (cameFromDuplicates()) window.history.back();
    else goTo(id);
  }

  function goTo(id: string) {
    navigate(`${$base.uri}/browse?${entryBrowseParams(id)}`, {replace: true});
  }

  function showLost() {
    const lostHeading = document.getElementById('merge-lost');
    lostHeading?.scrollIntoView({block: 'start'});
    lostHeading?.focus({preventScroll: true});
  }

  async function save() {
    if (!merge || saving) return;
    saving = true;
    let done = false;
    try {
      await saveHandler.settled();
      if (!await isUpToDate()) return;
      const {target, source, plan} = merge;
      const names = {target: labels.word(target), source: labels.word(source)};
      const {result, combinedSenses} = mergeRequest(plan, target);
      await saveHandler.handleSave(() => api.mergeEntries(source, target, result, combinedSenses));
      done = true;
      const toDuplicates = cameFromDuplicates();
      if (!hasLeft) leave(target.id);
      const message = $t`Merged ${names.source} into ${names.target}`;
      if (await api.getEntry(source.id)) {
        AppNotification.display($t`${names.source} is still there, because somebody else just changed one of the two words. You can merge them again.`, 'warning');
      } else if (features.undoMergeEntries) {
        mergeUndo.offer(message, source.id, names.source, () => toDuplicates ? navigate(`${$base.uri}/duplicates`, {replace: true}) : goTo(source.id));
      } else {
        AppNotification.display(message, {type: 'success', timeout: 'long'});
      }
    } finally {
      // Not after a merge: this page is on its way out, and its words are changed
      if (!done) saving = false;
    }
  }
</script>

<div class="flex h-full flex-col">
  <header class="flex items-center gap-2 border-b p-2 md:p-4">
    <XButton onclick={() => leave(entryId)} aria-label={$t`Cancel`} disabled={saving} />
    <h1 bind:this={heading} tabindex="-1" class="min-w-0 grow text-xl font-semibold outline-none">{pt($t`Merge entries`, $t`Merge words`, view)}</h1>
  </header>

  <div class="min-h-0 grow overflow-y-auto p-3 md:p-4" inert={saving}>
    {#if missing}
      <div class="mx-auto max-w-3xl">
        <Alert.Root data-testid="merge-missing">
          <Icon icon="i-mdi-alert-circle-outline" />
          <Alert.Description class="gap-2 text-foreground">
            {#if missing.into}
              {@const into = missing.into}
              <p class="wrap-anywhere">{pt($t`One of these entries is part of ${labels.word(into)} now.`, $t`One of these words is part of ${labels.word(into)} now.`, view)}</p>
              <Button size="sm" onclick={() => goTo(into.id)}>{$t`Go to ${labels.word(into)}`}</Button>
            {:else}
              <p>{pt($t`One of the entries no longer exists, so there is nothing to merge.`, $t`One of the words no longer exists, so there is nothing to merge.`, view)}</p>
            {/if}
          </Alert.Description>
        </Alert.Root>
      </div>
    {:else if merge}
      {#if problem}
        <Alert.Root variant="destructive" class="mx-auto mb-4 max-w-3xl" data-testid="merge-problem"><Icon icon="i-mdi-alert-circle" /><Alert.Description>{problem}</Alert.Description></Alert.Root>
      {/if}
      <MergeResult {merge} {isFieldWorksProject} announce={(message) => announcement = message} />
    {:else}
      <div class="mx-auto max-w-3xl space-y-3" aria-busy="true">
        <Skeleton class="h-24 w-full" /><Skeleton class="h-32 w-full" /><Skeleton class="h-32 w-full" />
      </div>
    {/if}
  </div>

  <p class="sr-only" aria-live="polite">{announcement}</p>
  <footer bind:offsetHeight={footerHeight} class="border-t bg-background p-3 md:px-4">
    {#if merge && !missing && changedElsewhere}
      <!-- Here and not above the words: the button is what the user looks at, and the page can be long -->
      <Alert.Root class="mx-auto mb-3 max-w-3xl" data-testid="merge-changed"><Icon icon="i-mdi-information-outline" /><Alert.Description class="text-foreground">{$t`This was just changed somewhere else. Please check again before you merge.`}</Alert.Description></Alert.Root>
    {/if}
    <div class="mx-auto flex max-w-3xl items-center gap-2">
      <div class="min-w-0 grow text-sm" data-testid="merge-summary">
        {#if merge && !missing}
          {#if problem}
            <p>{$t`Can't be merged`}</p>
          {:else if lost}
            <Button variant="link" class="h-auto min-h-11 px-0 text-start whitespace-normal underline" onclick={showLost}>
              {$plural(lost, {one: '# thing will be lost', other: '# things will be lost'})}
            </Button>
          {:else if plan?.notShown.single.length || (joinsMeanings && isFieldWorksProject)}
            <p>{$t`Everything shown here is kept`}</p>
          {:else}
            <p>{$t`Everything is kept`}</p>
          {/if}
          {#if !problem && !features.undoMergeEntries}
            <p class="text-muted-foreground">{$t`This can't be undone in this project.`}</p>
          {/if}
        {/if}
      </div>
      <Button class="max-md:hidden" variant="secondary" onclick={() => leave(entryId)} disabled={saving}>{$t`Cancel`}</Button>
      <Button class="shrink-0 max-md:min-h-11" onclick={save} disabled={!canMerge} loading={saving}>
        {pt($t`Merge entries`, $t`Merge words`, view)}
      </Button>
    </div>
  </footer>
</div>
