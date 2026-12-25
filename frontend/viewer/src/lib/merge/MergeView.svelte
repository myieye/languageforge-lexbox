<script lang="ts">
  import {copy} from '$lib/entry-editor/copy';
  import {useEntryAutosave} from '$lib/entry-editor/entry-autosave.svelte';
  import * as Alert from '$lib/components/ui/alert';
  import {Button, XButton} from '$lib/components/ui/button';
  import {Icon} from '$lib/components/ui/icon';
  import {Skeleton} from '$lib/components/ui/skeleton';
  import {AppNotification} from '$lib/notifications/notifications';
  import {useFeatures} from '$lib/services/feature-service';
  import {useProjectEventBus} from '$lib/services/event-bus';
  import {useMiniLcmApi} from '$lib/services/service-provider';
  import {randomId} from '$lib/utils';
  import {entryBrowseParams} from '$lib/utils/search-params';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {pt} from '$lib/views/view-text';
  import {navigate, useLocation, useRouter} from 'svelte-routing';
  import {plural, t} from 'svelte-i18n-lingui';
  import {tick} from 'svelte';
  import {watch} from 'runed';
  import CardColumns from './CardColumns.svelte';
  import {useMergeLabels} from './merge-labels';
  import {canMerge} from './merge-service';
  import {MergeState} from './merge-state.svelte';
  import ResultFirst from './ResultFirst.svelte';

  type Design = 'result' | 'cards';

  const api = useMiniLcmApi();
  const features = useFeatures();
  const autosave = useEntryAutosave();
  const eventBus = useProjectEventBus();
  const viewService = useViewService();
  const labels = useMergeLabels();
  const location = useLocation();
  const {base} = useRouter();
  const view = $derived(viewService.currentView);

  const params = $derived(new URLSearchParams($location.search));
  const entryId = $derived(params.get('entryId') ?? '');
  const otherId = $derived(params.get('otherId') ?? '');
  let design = $state<Design>(new URLSearchParams($location.search).get('design') === 'cards' ? 'cards' : 'result');

  let merge = $state.raw<MergeState>();
  let missing = $state(false);
  let changedElsewhere = $state(false);
  let saving = $state(false);
  let announcement = $state('');
  let heading = $state<HTMLElement>();

  watch([() => entryId, () => otherId, () => design], ([id, other, currentDesign]) => {
    merge = undefined;
    missing = false;
    changedElsewhere = false;
    void Promise.all([api.getEntry(id), api.getEntry(other)]).then(async ([first, second]) => {
      if (id !== entryId || other !== otherId || currentDesign !== design) return;
      if (!first || !second || id === other) {
        missing = true;
        return;
      }
      merge = new MergeState(first, second, currentDesign === 'cards');
      await tick();
      heading?.focus();
    });
  });

  eventBus.onEntryUpdated((id) => {
    if (saving || !merge || ![entryId, otherId].includes(id)) return;
    void api.getEntry(id).then(entry => {
      if (!entry || !merge) return;
      merge.refresh(entry);
      changedElsewhere = true;
    });
  });
  eventBus.onEntryDeleted((id) => {
    if (!saving && [entryId, otherId].includes(id)) missing = true;
  });

  const plan = $derived(merge?.plan);
  const waitsForSave = $derived(autosave.hasUnsaved(entryId) || autosave.hasUnsaved(otherId));
  const isMerge = $derived(!!plan && !plan.source);
  const problem = $derived(plan?.problem === 'morphType' ? $t`One is a stem and the other an affix, so they can't be merged.`
    : plan?.problem === 'loop' ? $t`They can't be merged, because one is linked to the other through another word. Remove one of those links first.`
    : undefined);
  const canSave = $derived(!!merge && !missing && !plan?.problem && !waitsForSave && features.write && canMerge(api) && (isMerge || merge.hasChanges));

  const summary = $derived.by(() => {
    if (!plan) return '';
    const senses = plan.target.senses.length;
    return [
      pt($plural(senses, {one: '# sense', other: '# senses'}), $plural(senses, {one: '# meaning', other: '# meanings'}), view),
      plan.dropped.length ? $plural(plan.dropped.length, {one: '# value won\'t be kept', other: '# values won\'t be kept'}) : $t`everything is kept`,
    ].join(' · ');
  });

  function goTo(id: string) {
    navigate(`${$base.uri}/browse?${entryBrowseParams(id)}`);
  }

  async function save() {
    if (!merge || !canMerge(api)) return;
    const {target, source, plan} = merge;
    const names = {target: labels.word(target), source: labels.word(source)};
    saving = true;
    try {
      const {undo} = await api.labMerge(plan, {target, source});
      goTo(target.id);
      AppNotification.displayAction(
        plan.source ? $t`Moved meanings from ${names.source} to ${names.target}` : $t`Merged ${names.source} into ${names.target}`,
        {label: $t`Undo`, callback: () => {
          void undo().then(() => goTo(source.id));
          return {dismiss: true};
        }},
        'success');
    } finally {
      saving = false;
    }
  }

  async function makeVariant() {
    if (!merge) return;
    const {target, source} = merge;
    const names = {target: labels.word(target), source: labels.word(source)};
    const link = {id: randomId(), variantEntryId: source.id, variantHeadword: labels.word(source), mainEntryId: target.id, mainHeadword: labels.word(target), types: [], hideMinorEntry: false, comment: {}};
    saving = true;
    try {
      await api.updateEntry(source, {...copy(source) as typeof source, variantOf: [...source.variantOf, link]});
      goTo(source.id);
      AppNotification.display($t`${names.source} is now a variant of ${names.target}`, {type: 'success', timeout: 'long'});
    } finally {
      saving = false;
    }
  }

  function announce(message: string) {
    announcement = message;
  }
</script>

<div class="flex h-full flex-col">
  <header class="flex flex-wrap items-center gap-2 border-b p-2 md:p-4">
    <XButton onclick={() => goTo(entryId)} aria-label={$t`Cancel`} />
    <h1 bind:this={heading} tabindex="-1" class="min-w-0 grow text-xl font-semibold outline-none">{pt($t`Merge entries`, $t`Merge words`, view)}</h1>
    <div class="flex rounded-md border p-0.5" role="group" aria-label="Design">
      <!-- Only for comparing the two designs -->
      <Button size="xs" variant={design === 'result' ? 'secondary' : 'ghost'} aria-pressed={design === 'result'} onclick={() => design = 'result'}>Result first</Button>
      <Button size="xs" variant={design === 'cards' ? 'secondary' : 'ghost'} aria-pressed={design === 'cards'} onclick={() => design = 'cards'}>Cards</Button>
    </div>
  </header>

  <div class="min-h-0 grow overflow-y-auto p-3 md:p-4" inert={saving}>
    {#if missing}
      <div class="mx-auto max-w-3xl">
        <Alert.Root>
          <Icon icon="i-mdi-alert-circle-outline" />
          <Alert.Description>{pt($t`One of the entries no longer exists, so there is nothing to merge.`, $t`One of the words no longer exists, so there is nothing to merge.`, view)}</Alert.Description>
        </Alert.Root>
      </div>
    {:else if merge}
      {#if problem || changedElsewhere}
        <div class="mx-auto mb-4 max-w-3xl space-y-2">
          {#if problem}
            <Alert.Root variant="destructive"><Icon icon="i-mdi-alert-circle" /><Alert.Description>{problem}</Alert.Description></Alert.Root>
          {/if}
          {#if changedElsewhere}
            <Alert.Root><Icon icon="i-mdi-information-outline" /><Alert.Description>{$t`This was just changed somewhere else. Please check again before you merge.`}</Alert.Description></Alert.Root>
          {/if}
        </div>
      {/if}
      {#if design === 'cards'}
        <CardColumns {merge} {announce} onmakevariant={makeVariant} />
      {:else}
        <ResultFirst {merge} {announce} onmakevariant={makeVariant} />
      {/if}
    {:else}
      <div class="mx-auto max-w-3xl space-y-3" aria-busy="true">
        <Skeleton class="h-24 w-full" /><Skeleton class="h-32 w-full" /><Skeleton class="h-32 w-full" />
      </div>
    {/if}
  </div>

  <p class="sr-only" aria-live="polite">{announcement}</p>
  <footer class="flex flex-wrap items-center justify-end gap-2 border-t bg-background p-3 md:px-4">
    <p class="min-w-0 grow basis-52 text-sm" data-testid="merge-summary">{missing ? '' : summary}</p>
    <Button variant="secondary" onclick={() => goTo(entryId)}>{$t`Cancel`}</Button>
    <Button onclick={save} disabled={!canSave} loading={saving}>
      {design === 'cards' && plan?.source ? $t`Move meanings` : pt($t`Merge entries`, $t`Merge words`, view)}
    </Button>
  </footer>
</div>
