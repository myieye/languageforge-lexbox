<script lang="ts" module>
  /** One for each opening of a project, so that coming back from a word doesn't count as another opening. */
  class StartViewQuestion {
    #open = $state(false);
    #asked = false;

    get open(): boolean {
      return this.#open && startView.asking;
    }

    async ask(): Promise<void> {
      if (this.#asked) return;
      this.#asked = true;
      // Shown before it's known whether another window ended the question, so that the card doesn't push the list down later
      this.#open = true;
      this.#open = await startView.askOnce();
    }
  }

  const questionKey = Symbol('start-view-question');
</script>

<script lang="ts">
  import {t} from 'svelte-i18n-lingui';
  import {XButton} from '$lib/components/ui/button';
  import {Icon} from '$lib/components/ui/icon';
  import {startView} from '$lib/first-start/start-view.svelte';
  import {AppNotification} from '$lib/notifications/notifications';
  import {useProjectStorage} from '$lib/storage/project-storage.svelte';
  import {cn} from '$lib/utils';
  import {FW_CLASSIC_VIEW, FW_LITE_VIEW, type RootView} from '$lib/views/view-data';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {useProjectContext} from '$project/project-context.svelte';

  let {class: className, returnFocus}: {class?: string; returnFocus: () => void} = $props();

  const id = $props.id();
  const viewService = useViewService();
  const projectContext = useProjectContext();
  const {currentView: ownChoice} = useProjectStorage();
  const question = projectContext.getOrAdd(questionKey, () => new StartViewQuestion());

  $effect(() => {
    // In Paratext, FW Lite is only a panel in another app
    // A manager has already chosen for this project
    if (!viewService.ready || viewService.defaultView) return;
    if (projectContext.inParatext || ownChoice.loading || ownChoice.current || !startView.asking) return;
    void question.ask();
  });

  const options = $derived([
    {view: FW_LITE_VIEW, names: [$t`Word`, $t`Meaning`], fields: $t`Fewer fields`},
    {view: FW_CLASSIC_VIEW, names: [$t`Lexeme form`, $t`Sense`], fields: $t`All fields`},
  ]);

  function choose(view: RootView) {
    const changes = view.id !== viewService.currentView.id;
    viewService.selectView(view.id);
    returnFocus();
    if (changes) AppNotification.display($t`You can change this with ${$t`View options`}, above the list.`, {timeout: 'short'});
  }

  function close() {
    void startView.close();
    returnFocus();
  }
</script>

{#if question.open}
  <section aria-labelledby="{id}-title" class={cn('rounded-lg border bg-card p-3 shadow-sm', className)}>
    <div class="mb-2 flex items-center justify-between gap-2">
      <h2 id="{id}-title" class="font-medium">{$t`How should your dictionary look?`}</h2>
      <XButton onclick={close} />
    </div>
    <div class="grid grid-cols-[repeat(auto-fit,minmax(8.5rem,1fr))] gap-2">
      {#each options as {view, names, fields} (view.id)}
        {@const active = view.id === viewService.currentView.id}
        <button
          type="button"
          aria-current={active}
          class="flex flex-col rounded-md border px-3 py-2 text-start text-sm hover:bg-accent focus-visible:ring-ring/50 outline-hidden focus-visible:ring-[3px] {active ? 'border-primary' : ''}"
          onclick={() => choose(view)}
        >
          <span class="flex items-center justify-between gap-1 font-medium">
            {view.name}
            {#if active}<Icon icon="i-mdi-check" class="size-4 shrink-0 text-primary" />{/if}
          </span>
          <span>{names.join(', ')}</span>
          <span class="text-muted-foreground">{fields}</span>
        </button>
      {/each}
    </div>
  </section>
{/if}
