<script lang="ts">
  import * as Popover from '$lib/components/ui/popover';
  import {Icon} from '$lib/components/ui/icon';
  import {reviewLab} from './review-lab.svelte';
</script>

{#if reviewLab.needsApproval}
  <Popover.Root>
    <Popover.Trigger
      aria-label="Suggesting"
      class="me-1 inline-flex h-7 items-center gap-1 self-center rounded-full border border-dashed px-2 text-xs text-muted-foreground outline-none hover:bg-accent hover:text-foreground focus-visible:ring-[3px] focus-visible:ring-ring/50"
    >
      <Icon icon="i-mdi-pencil-outline" class="size-4" />
      <span class="max-sm:hidden">Suggesting</span>
    </Popover.Trigger>
    <Popover.Content class="max-w-72 text-sm" align="end">
      A manager checks your changes before they become part of the dictionary.
      {reviewLab.everyoneSees ? 'Until then, everyone sees them as suggestions.' : 'Until then, only you and the managers see them.'}
    </Popover.Content>
  </Popover.Root>
{/if}
