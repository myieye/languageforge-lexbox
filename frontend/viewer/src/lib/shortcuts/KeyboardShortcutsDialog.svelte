<script lang="ts">
  import {t} from 'svelte-i18n-lingui';
  import ResponsiveDialog from '$lib/components/responsive-dialog/responsive-dialog.svelte';
  import {getOpenDialogCount} from '$lib/components/ui/dialog-shared/dialog-shared-root.svelte';
  import {useFeatures} from '$lib/services/feature-service';
  import {isApplePlatform, primaryShortcut} from '$lib/utils/platform';
  import {pt} from '$lib/views/view-text';
  import {useViewService} from '$lib/views/view-service.svelte';

  let {open = $bindable()}: {open: boolean} = $props();

  const features = useFeatures();
  const viewService = useViewService();

  function alt(key: string): string {
    return isApplePlatform() ? `⌥${key}` : `Alt+${key}`;
  }

  /** A new shortcut belongs here and in docs/site/fw-lite/keyboard.md */
  const groups = $derived([
    {
      name: pt($t`Entries`, $t`Words`, viewService.currentView),
      shortcuts: [
        ...(features.write
          ? [{keys: [primaryShortcut('E')], action: pt($t`New entry`, $t`New word`, viewService.currentView)}]
          : []),
        {keys: [primaryShortcut('F')], action: $t`Search`},
        {keys: ['↓', '↑'], action: $t`From the search box to the results, and through them`},
        {
          keys: [alt('PgDn'), alt('PgUp')],
          action: pt($t`Next or previous entry, in the same field`, $t`Next or previous word, in the same field`, viewService.currentView),
        },
      ],
    },
    ...(features.write
      ? [
          {
            name: $t`While adding`,
            shortcuts: [
              {keys: ['Enter'], action: $t`Add and open it`},
              {keys: [primaryShortcut('Enter')], action: $t`Add and start another`},
            ],
          },
        ]
      : []),
    {
      name: $t`Lists to choose from`,
      shortcuts: [
        {keys: [$t`Letters`], action: $t`Open the list and filter it`},
        {keys: ['↑', '↓'], action: $t`Go through the list`},
        {keys: ['Enter'], action: $t`Choose`},
        {keys: [primaryShortcut('Enter')], action: $t`Choose and close, where you can choose several`},
      ],
    },
    {
      name: $t`Everywhere`,
      shortcuts: [
        {keys: ['Tab', isApplePlatform() ? '⇧Tab' : 'Shift+Tab'], action: $t`Next or previous field`},
        ...(features.write ? [{keys: [alt('↓')], action: $t`Go to the special letters`}] : []),
        {keys: ['Esc'], action: $t`Close a list or dialog`},
        {keys: [primaryShortcut('B')], action: $t`Show or hide the sidebar`},
        {keys: [primaryShortcut('/')], action: $t`Show these shortcuts`},
      ],
    },
  ]);

  function onkeydown(e: KeyboardEvent) {
    // Shift is needed for / on many keyboards, such as German
    if (e.key !== '/' || e.altKey || !(isApplePlatform() ? e.metaKey : e.ctrlKey) || getOpenDialogCount() > 0) return;
    e.preventDefault();
    open = true;
  }
</script>

<svelte:window {onkeydown} />

<ResponsiveDialog bind:open title={$t`Keyboard shortcuts`}>
  <div class="grid gap-x-10 gap-y-5 sm:grid-cols-2">
    {#each groups as { name, shortcuts } (name)}
      <section>
        <h3 class="mb-2 font-medium">{name}</h3>
        <dl class="space-y-2 text-sm">
          {#each shortcuts as { keys, action } (action)}
            <div class="flex items-baseline justify-between gap-4">
              <dt class="text-muted-foreground">{action}</dt>
              <dd class="flex shrink-0 gap-1">
                {#each keys as key (key)}
                  <kbd class="rounded border bg-muted px-1.5 py-0.5 font-sans text-xs">{key}</kbd>
                {/each}
              </dd>
            </div>
          {/each}
        </dl>
      </section>
    {/each}
  </div>
</ResponsiveDialog>
