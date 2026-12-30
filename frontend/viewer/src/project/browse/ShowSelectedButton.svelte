<script lang="ts">
  import Button from '$lib/components/ui/button/button.svelte';
  import {t} from 'svelte-i18n-lingui';
  import {focusWhenLoaded} from '$lib/utils/focus-when-loaded';

  let {
    direction,
    onShow,
    findSelectedRow,
  }: {
    direction: 'above' | 'below';
    onShow: () => Promise<boolean>;
    findSelectedRow: () => HTMLElement | null | undefined;
  } = $props();

  async function onclick() {
    if (!await onShow()) return;
    // This button unmounts, so hand focus to the row rather than letting it drop to <body>.
    focusWhenLoaded(findSelectedRow);
  }
</script>

<Button variant="outline"
        size="sm"
        class="h-auto min-h-9 max-w-full py-1 whitespace-normal rounded-full bg-popover dark:bg-popover hover:bg-accent dark:hover:bg-accent shadow-lg"
        icon={direction === 'above' ? 'i-mdi-arrow-up' : 'i-mdi-arrow-down'}
        {onclick}>
  {$t`Show selected`}
</Button>
