<script lang="ts">
  import ListItem, {type ListItemProps} from '$lib/components/ListItem.svelte';
  import Badge from '$lib/components/ui/badge/badge.svelte';
  import type {ISense} from '$lib/dotnet-types';
  import {useWritingSystemService} from '$project/data';
  import {directionFor} from '$lib/writing-system/text-direction';
  import type {WithoutChildrenOrChild} from 'bits-ui';
  import type {Snippet} from 'svelte';

  interface Props extends WithoutChildrenOrChild<ListItemProps> {
    sense: ISense;
    /** the sense's number in its entry, when the entry has several */
    number?: string;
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
  const gloss = $derived(writingSystemService.firstIn(sense.gloss, writingSystemService.analysis));
  const definition = $derived(writingSystemService.firstIn(sense.definition, writingSystemService.analysis));
</script>

<ListItem {...rest}>
  <div class="flex justify-between items-center">
    <p class="font-medium text-xl">{#if number}<span class="font-bold">{number}</span>&nbsp;·&nbsp;{/if}<span lang={gloss?.ws.wsId} dir={directionFor(gloss?.ws)} data-ws={gloss?.ws.wsId}>{gloss?.value ?? '–'}</span></p>
    {@render badge?.()}
  </div>
  <div class="flex justify-between items-baseline">
    <p class="min-w-0 text-start text-muted-foreground line-clamp-3 wrap-break-word" lang={definition?.ws.wsId} dir={directionFor(definition?.ws)} data-ws={definition?.ws.wsId}>{definition?.value ?? '–'}</p>
    {#if partOfSpeech}
      <Badge class="max-w-1/2 shrink">
        <span class="truncate" dir="auto" title={partOfSpeech}>{partOfSpeech}</span>
      </Badge>
    {/if}
  </div>
</ListItem>
