<script lang="ts">
  import {Badge} from '$lib/components/ui/badge';
  import type {Primitive} from 'type-fest';
  import {t} from 'svelte-i18n-lingui';

  const {items = [], placeholder}: {items?: ReadonlyArray<{id: Primitive; label: string}>; placeholder?: string} =
    $props();
</script>

<div class="flex flex-wrap justify-start gap-2 overflow-hidden">
  {#each items as item (item.id)}
    <Badge class="max-w-full shrink text-start whitespace-normal wrap-anywhere">
      <bdi>{item.label || $t`Untitled`}</bdi>
    </Badge>
  {:else}
    <!-- The tint of an open picker under the mouse is too dark for the muted colour -->
    <span class="text-muted-foreground x-ellipsis [[aria-expanded=true]:hover_&]:text-foreground">
      {placeholder ?? $t`None`}
      <!-- ensures that:
        1) baseline alignment works for consumers of this component
        2) list height doesn't shrink when empty
        -->
      <Badge class="max-w-0 invisible">&nbsp;</Badge>
    </span>
  {/each}
</div>
