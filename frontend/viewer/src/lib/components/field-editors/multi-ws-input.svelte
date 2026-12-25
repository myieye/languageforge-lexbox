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
  import AudioInput, {fieldWithAudioClass} from './audio-input.svelte';
  import FieldAudioDialog from './field-audio-dialog.svelte';
  import {audioLabel, besideAudio, joinAudio} from '$lib/writing-system/join-audio';
  import {useProjectContext} from '$project/project-context.svelte';
  import {cn} from '$lib/utils';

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
  } = $props();

  const {readonly = false, writingSystems, onchange, autofocus, notes} = $derived(constProps);
  let visibleWritingSystems = $derived(supportsAudio ? writingSystems : writingSystems.filter((ws) => !ws.isAudio));

  const rows = $derived(besideAudio(joinAudio(visibleWritingSystems)));
  const hasAudio = $derived(rows.some((row) => row.kind === 'text' && row.audio));

  let audioDialog = $state<FieldAudioDialog>();

  const rootId = $props.id();
</script>

<div class="grid grid-cols-subgrid col-span-full gap-y-2">
  {#each rows as row, i (row.ws.wsId)}
    {@const ws = row.ws}
    {@const audio = row.audio}
    {@const inputId = `${rootId}-${ws.wsId}`}
    {@const labelId = `${inputId}-label`}
    {@const note = notes?.[ws.wsId]}
    {@const noteId = `${inputId}-note`}
    <div
      class="grid gap-y-2 @lg/editor:grid-cols-subgrid col-span-full items-baseline"
      title={`${ws.name} (${ws.wsId})`}
    >
      <Label id={labelId} for={inputId}>{ws.abbreviation}</Label>
      {#if row.kind === 'text'}
        <div class={[fieldWithAudioClass, hasAudio && 'me-22']}>
          {#if row.bracket}
            <!-- The gap between rows, and on a phone the label too, is bridged by the row below -->
            <span
              aria-hidden="true"
              class={[
                'absolute start-full ms-1 w-1.5 border-e-2 border-muted-foreground/60 inset-y-0',
                row.bracket === 'start' && 'border-t-2 rounded-se-md',
                row.bracket !== 'start' && '-top-9 @lg/editor:-top-2',
                row.bracket === 'end' && 'border-b-2 rounded-ee-md',
                row.bracket === 'passing' && 'border-dashed',
              ]}
            ></span>
          {/if}
          <StompSafeInput
            bind:value={value[ws.wsId]}
            id={inputId}
            aria-labelledby="{labeledBy ?? ''} {labelId}"
            aria-describedby={note ? noteId : undefined}
            aria-invalid={note?.severity === 'error' || undefined}
            {readonly}
            autofocus={autofocus && i === 0}
            onchange={() => onchange?.(ws.wsId, value[ws.wsId], value)}
          />
          {#if audio}
            <AudioInput
              bind:audioId={value[audio.ws.wsId]}
              onchange={() => onchange?.(audio.ws.wsId, value[audio.ws.wsId], value)}
              onrecord={(button) => audioDialog?.record(audio, button)}
              wsLabel={audioLabel(audio)}
              {readonly}
              compact
            />
          {/if}
        </div>
      {:else if audio}
        <AudioInput
          bind:audioId={value[audio.ws.wsId]}
          onchange={() => onchange?.(audio.ws.wsId, value[audio.ws.wsId], value)}
          onrecord={(button) => audioDialog?.record(audio, button)}
          wsLabel={audioLabel(audio)}
          {readonly}
        />
        {#if audio.writtenAs.length}
          {@const writtenAs = audio.writtenAs.map((text) => text.abbreviation).join(', ')}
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

{#if supportsAudio && !readonly}
  <FieldAudioDialog
    bind:this={audioDialog}
    onSubmit={(wsId, audioId) => {
      value[wsId] = audioId;
      onchange?.(wsId, audioId, value);
    }}
  />
{/if}
