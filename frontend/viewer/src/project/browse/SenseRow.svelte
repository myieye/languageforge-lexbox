<script lang="ts">
  import ListItem, {type ListItemProps} from '$lib/components/ListItem.svelte';
  import Badge from '$lib/components/ui/badge/badge.svelte';
  import type {ISense} from '$lib/dotnet-types';
  import {useWritingSystemService} from '$project/data';
  import type {WithoutChildrenOrChild} from 'bits-ui';
  import type {Snippet} from 'svelte';

  interface Props extends WithoutChildrenOrChild<ListItemProps> {
    sense: ISense;
    /** the sense's number in its entry, when the entry has several */
    number?: number;
    badge?: Snippet;
  }

  const {
    sense,
    number,
    badge,
    ...rest
  }: Props = $props();

  const writingSystemService = useWritingSystemService();
  const partOfSpeech = $derived(sense.partOfSpeech && writingSystemService.pickBestAlternative(sense.partOfSpeech.name, 'analysis').trim());
</script>

<ListItem {...rest}>
  <div class="flex justify-between items-center">
    <p class="font-medium text-xl">{#if number}<span class="font-bold">{number}</span>&nbsp;·&nbsp;{/if}{writingSystemService.firstGloss(sense).padStart(1, '–')}</p>
    {@render badge?.()}
  </div>
  <div class="flex justify-between items-baseline">
    <p class="text-muted-foreground">{writingSystemService.firstDef(sense).padStart(1, '–')}</p>
    {#if partOfSpeech}
      <Badge class="max-w-1/2 shrink">
        <span class="truncate" title={partOfSpeech}>{partOfSpeech}</span>
      </Badge>
    {/if}
  </div>
</ListItem>
