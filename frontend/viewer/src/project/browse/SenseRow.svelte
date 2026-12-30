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
</script>

<ListItem {...rest}>
  <div class="flex justify-between items-center">
    <p class="font-medium text-xl">{#if number}<span class="font-bold">{number}</span>&nbsp;·&nbsp;{/if}<bdi>{writingSystemService.firstGloss(sense).padStart(1, '–')}</bdi></p>
    {@render badge?.()}
  </div>
  <div class="flex justify-between items-baseline">
    <p class="min-w-0 text-start text-muted-foreground" dir="auto">{writingSystemService.firstDef(sense).padStart(1, '–')}</p>
    {#if sense.partOfSpeech}
      <Badge>
        <bdi>{writingSystemService.pickBestAlternative(sense.partOfSpeech.name, 'analysis')}</bdi>
      </Badge>
    {/if}
  </div>
</ListItem>
