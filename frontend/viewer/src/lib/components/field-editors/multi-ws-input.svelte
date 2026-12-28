<script lang="ts" module>
  export type WsInputNote = {message: string; severity: 'error' | 'warning'};
</script>

<script lang="ts">
  import {type IMultiString, type IWritingSystem} from '$lib/dotnet-types';
  import type {ReadonlyDeep} from 'type-fest';
  import {tryUseFieldBody} from '../editor/field/field-root.svelte';
  import {t} from 'svelte-i18n-lingui';
  import {Label} from '../ui/label';
  import StompSafeInput from '../stomp/stomp-safe-input.svelte';
  import AudioInput, {rowWithAudioClass} from './audio-input.svelte';
  import OfferAudioButton from '$lib/components/audio/OfferAudioButton.svelte';
  import {useFieldAudio} from '$lib/components/audio/field-audio.svelte';
  import {audioLabel, joinAudio, textLabels} from '$lib/writing-system/join-audio';
  import {useProjectContext} from '$project/project-context.svelte';
  import {cn} from '$lib/utils';
  import {autocorrectFor} from '$lib/writing-system/autocorrect';

  const projectContext = useProjectContext();
  const supportsAudio = $derived(projectContext?.features.audio);
  const fieldBodyProps = tryUseFieldBody();
  const labeledBy = fieldBodyProps?.labelId;

  let {
    value = $bindable(),
    ...constProps
  }: {
    value: IMultiString;
    readonly?: boolean;
    writingSystems: ReadonlyArray<ReadonlyDeep<IWritingSystem>>;
    onchange?: (wsId: string, value: string, values: IMultiString) => void;
    autofocus?: boolean;
    notes?: Partial<Record<string, WsInputNote>>;
    /** Shows at the first text that it could be recorded when the project has no audio */
    offerAudio?: boolean;
  } = $props();

  const {readonly = false, writingSystems, onchange, autofocus, notes, offerAudio = false} = $derived(constProps);
  let visibleWritingSystems = $derived(supportsAudio ? writingSystems : writingSystems.filter((ws) => !ws.isAudio));

  const rows = $derived(joinAudio(visibleWritingSystems));

  const addAudio = useFieldAudio({
    field: fieldBodyProps,
    get readonly() {
      return readonly;
    },
    onSubmit: (wsId, audioId) => {
      value[wsId] = audioId;
      onchange?.(wsId, audioId, value);
    },
  });

  const rootId = $props.id();
</script>

<div class="grid grid-cols-subgrid col-span-full gap-y-2">
  {#each rows as row, i (row.ws.wsId)}
    {@const ws = row.ws}
    {@const audio = row.audio}
    {@const inputId = `${rootId}-${ws.wsId}`}
    {@const labelId = `${inputId}-label`}
    {@const offersAudio = offerAudio && !readonly && i === 0}
    {@const note = notes?.[ws.wsId]}
    {@const noteId = `${inputId}-note`}
    <div
      class={cn(
        'grid gap-y-2 @lg/editor:grid-cols-subgrid col-span-full items-baseline',
        row.kind === 'text' && (audio || offersAudio) && rowWithAudioClass,
      )}
      title={`${ws.name} (${ws.wsId})`}
    >
      <Label id={labelId} for={inputId}>{ws.abbreviation}</Label>
      {#if row.kind === 'text'}
        <StompSafeInput
          bind:value={value[ws.wsId]}
          id={inputId}
          lang={ws.wsId}
          data-ws={ws.wsId}
          aria-labelledby="{labeledBy ?? ''} {labelId}"
          aria-describedby={note ? noteId : undefined}
          aria-invalid={note?.severity === 'error' || undefined}
          {readonly}
          autofocus={autofocus && i === 0}
          autocorrect={autocorrectFor(ws)}
          onchange={() => onchange?.(ws.wsId, value[ws.wsId], value)}
        />
        {#if audio}
          <AudioInput
            bind:audioId={value[audio.ws.wsId]}
            onchange={() => onchange?.(audio.ws.wsId, value[audio.ws.wsId], value)}
            onrecord={(getFocusTarget) => addAudio(audio, getFocusTarget)}
            wsLabel={audioLabel(audio)}
            {readonly}
            compact
          />
        {:else if offersAudio}
          <OfferAudioButton />
        {/if}
      {:else if audio}
        <AudioInput
          bind:audioId={value[audio.ws.wsId]}
          onchange={() => onchange?.(audio.ws.wsId, value[audio.ws.wsId], value)}
          onrecord={(getFocusTarget) => addAudio(audio, getFocusTarget)}
          wsLabel={audioLabel(audio)}
          {readonly}
        />
        {#if audio.writtenAs.length}
          {@const writtenAs = textLabels(audio.writtenAs)}
          <p class="text-sm text-muted-foreground @lg/editor:col-start-2">{$t`For ${writtenAs}`}</p>
        {/if}
      {/if}
      {#if note}
        <p
          id={noteId}
          class={cn(
            'text-sm @lg/editor:col-start-2',
            note.severity === 'error' ? 'text-destructive' : 'text-amber-700 dark:text-amber-300',
          )}
        >
          {note.message}
        </p>
      {/if}
    </div>
  {/each}
</div>
