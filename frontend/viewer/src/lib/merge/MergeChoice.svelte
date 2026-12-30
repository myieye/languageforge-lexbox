<script lang="ts">
  import AudioInput from '$lib/components/field-editors/audio-input.svelte';
  import * as RadioGroup from '$lib/components/ui/radio-group';
  import {cn} from '$lib/utils';
  import {isAudioWs} from '$lib/utils/media-filename';
  import {t} from 'svelte-i18n-lingui';
  import type {Keep, MergeConflict} from './merge-plan';
  import {useMergeLabels, wsIdOf} from './merge-labels';

  const {conflict, targetName, sourceName, keptAsAllomorph = false, onchoose}: {
    conflict: MergeConflict;
    /** Whose value it is, e.g. "nyumba₁" */
    targetName: string;
    sourceName: string;
    /** Then the value that isn't chosen isn't lost */
    keptAsAllomorph?: boolean;
    onchoose: (key: string, keep: Keep) => void;
  } = $props();

  const labels = useMergeLabels();
  const id = $props.id();
  function isRecording(keep: Keep): boolean {
    const wsId = wsIdOf(conflict, keep);
    return !!wsId && isAudioWs(wsId);
  }
  const options = $derived([
    ...conflict.both === undefined ? [] : [{keep: 'both' as const, text: conflict.both, from: $t`Keep both`}],
    {keep: 'target' as const, text: labels.value(conflict, 'target'), from: targetName},
    {keep: 'source' as const, text: labels.value(conflict, 'source'), from: sourceName},
  ]);
  function isNotChosen(keep: Keep): boolean {
    return keep !== 'both' && conflict.keep !== 'both' && conflict.keep !== keep && !!conflict[keep];
  }
</script>

<div class="space-y-1.5" data-testid="merge-choice" data-merge-choice={conflict.key}>
  <p id="{id}-label" class="text-sm font-medium">
    {labels.field(conflict)}
    {#if conflict.wsId && conflict.wsId === wsIdOf(conflict, 'source')}<span class="font-normal text-muted-foreground">{labels.writingSystem(conflict.wsId)}</span>{/if}
  </p>
  <RadioGroup.Root aria-labelledby="{id}-label" class="@container"
    bind:value={() => conflict.keep, (keep) => onchoose(conflict.key, keep)}>
    <div class="grid gap-2 @lg:grid-cols-2">
      {#each options as {keep, text, from} (keep)}
        <div
          class={cn(
            'rounded-md border bg-background hover:bg-accent has-focus-visible:ring-[3px] has-focus-visible:ring-ring/50',
            conflict.keep === keep && 'border-primary bg-primary/10 hover:bg-primary/10',
            keep === 'both' && '@lg:col-span-2',
          )}
        >
          <label class="flex min-h-11 cursor-pointer items-start gap-3 px-3 py-2.5">
            <RadioGroup.Item value={keep} class="mt-0.5" />
            <span class="min-w-0 grow">
              <span class={cn('block wrap-anywhere', isNotChosen(keep) && !keptAsAllomorph && 'line-through decoration-destructive')} lang={wsIdOf(conflict, keep)} dir={conflict[keep] ? labels.direction(wsIdOf(conflict, keep)) : 'auto'} data-ws={wsIdOf(conflict, keep)}>{text}</span>
              <span class="block text-xs text-muted-foreground wrap-anywhere">
                {from}{#if isNotChosen(keep)}&nbsp;· <span class="font-medium text-foreground">{keptAsAllomorph ? $t`Kept as an allomorph` : $t`Will be lost`}</span>{/if}
              </span>
            </span>
          </label>
          {#if isRecording(keep) && keep !== 'both' && conflict[keep]}
            <!-- Two recordings can only be told apart by listening -->
            <div class="px-3 pb-2"><AudioInput audioId={conflict[keep]} readonly /></div>
          {/if}
        </div>
      {/each}
    </div>
  </RadioGroup.Root>
</div>
