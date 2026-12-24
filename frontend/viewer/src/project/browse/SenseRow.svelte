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
  const gloss = $derived(writingSystemService.firstIn(sense.gloss, writingSystemService.analysis));
  const definition = $derived(writingSystemService.firstIn(sense.definition, writingSystemService.analysis));
</script>

<ListItem {...rest}>
  <div class="flex justify-between items-center">
    <p class="font-medium text-xl">{#if number}<span class="font-bold">{number}</span>&nbsp;·&nbsp;{/if}<span data-ws={gloss?.ws.wsId}>{gloss?.value ?? '–'}</span></p>
    {@render badge?.()}
  </div>
  <div class="flex justify-between items-baseline">
    <p class="text-muted-foreground" data-ws={definition?.ws.wsId}>{definition?.value ?? '–'}</p>
    {#if sense.partOfSpeech}
      <Badge>
        {writingSystemService.pickBestAlternative(sense.partOfSpeech.name, 'analysis')}
      </Badge>
    {/if}
  </div>
</ListItem>
