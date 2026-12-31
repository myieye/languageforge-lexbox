<script lang="ts">
  import {Icon} from '$lib/components/ui/icon';
  import {type IWritingSystem, WritingSystemType} from '$lib/dotnet-types';
  import {useWritingSystemService} from '$project/data';
  import {t} from 'svelte-i18n-lingui';

  const {ws}: {ws: IWritingSystem} = $props();
  const writingSystemService = useWritingSystemService();
  const color = $derived(writingSystemService.wsColor(ws.wsId, ws.type === WritingSystemType.Vernacular ? 'vernacular' : 'analysis'));
</script>

<span class="inline-flex items-baseline gap-1.5 {color}">
  {ws.name}
  {#if ws.isAudio}
    <Icon icon="i-mdi-microphone" class="size-4 self-center" /><span class="sr-only">{$t`Audio`}</span>
  {:else if ws.abbreviation}
    <span class="text-muted-foreground text-xs">{ws.abbreviation}</span>
  {/if}
</span>
