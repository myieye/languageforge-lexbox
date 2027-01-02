<script lang="ts" module>
  export type WsInputNote = {
    message: string;
    /** Text in the writing system, shown after the message */
    value?: string;
    severity: 'error' | 'warning' | 'info';
  };
</script>

<script lang="ts">
  import {type IMultiString, type IWritingSystem} from '$lib/dotnet-types';
  import type {ReadonlyDeep} from 'type-fest';
  import {tryUseFieldBody, useFieldReadonly} from '../editor/field/field-root.svelte';
  import {Label} from '../ui/label';
  import {lettersAttribute} from '$lib/special-letters/special-letters-service.svelte';
  import StompSafeInput from '../stomp/stomp-safe-input.svelte';
  import AudioInput, {rowWithAudioClass} from './audio-input.svelte';
  import OfferAudioButton from '$lib/components/audio/OfferAudioButton.svelte';
  import {useFieldAudio} from '$lib/components/audio/field-audio.svelte';
  import {audioLabel, joinAudio} from '$lib/writing-system/join-audio';
  import {useProjectContext} from '$project/project-context.svelte';
  import {cn} from '$lib/utils';
  import {autocorrectFor} from '$lib/writing-system/autocorrect';
  import {directionFor} from '$lib/writing-system/text-direction';
  import {shortLabel} from '$lib/writing-system/short-label';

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
    /** The texts can be written although the view makes the field read-only. A recording stays as it is. */
    fillable?: boolean;
  } = $props();

  const {writingSystems, onchange, autofocus, notes, offerAudio = false, fillable = false} = $derived(constProps);
  const fieldReadonly = useFieldReadonly(
    () => constProps.readonly,
    () => fillable,
  );
  const readonly = $derived(fieldReadonly.current);
  const audioReadonly = $derived(readonly || !!fieldBodyProps?.readonlyInView);
  let visibleWritingSystems = $derived(supportsAudio ? writingSystems : writingSystems.filter((ws) => !ws.isAudio));

  const rows = $derived(joinAudio(visibleWritingSystems));

  const addAudio = useFieldAudio({
    field: fieldBodyProps,
    get readonly() {
      return audioReadonly;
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
    {@const wsTitle = `${ws.name} (${ws.wsId})`}
    {@const offersAudio = offerAudio && !audioReadonly && i === 0}
    {@const note = notes?.[ws.wsId]}
    {@const noteId = `${inputId}-note`}
    <div
      class={cn(
        'grid gap-y-2 @lg/editor:grid-cols-subgrid col-span-full items-baseline',
        row.kind === 'text' && (audio || offersAudio) && rowWithAudioClass,
      )}
      title={wsTitle}
    >
      <Label id={labelId} for={inputId}>{shortLabel(ws, visibleWritingSystems)}</Label>
      {#if row.kind === 'text'}
        <StompSafeInput
          bind:value={value[ws.wsId]}
          wsId={ws.wsId}
          id={inputId}
          lang={ws.wsId}
          dir={directionFor(ws)}
          data-ws={ws.wsId}
          title={wsTitle}
          aria-labelledby="{labeledBy ?? ''} {labelId}"
          aria-describedby={note ? noteId : undefined}
          aria-invalid={note?.severity === 'error' || undefined}
          {readonly}
          {...lettersAttribute(ws, readonly)}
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
            shared={audio.writtenAs.length > 1}
            readonly={audioReadonly}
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
          readonly={audioReadonly}
        />
      {/if}
      {#if note}
        <p
          id={noteId}
          class={cn(
            'text-sm wrap-break-word @lg/editor:col-start-2',
            {
              error: 'text-destructive',
              warning: 'text-amber-700 dark:text-amber-300',
              info: 'text-muted-foreground',
            }[note.severity],
          )}
        >
          {note.message}
          {#if note.value}<bdi lang={ws.wsId}>{note.value}</bdi>{/if}
        </p>
      {/if}
    </div>
  {/each}
</div>
