<script lang="ts">
  import {type IRichMultiString, type IWritingSystem} from '$lib/dotnet-types';
  import type {ReadonlyDeep} from 'type-fest';
  import type {IRichString} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IRichString';
  import {tryUseFieldBody} from '../editor/field/field-root.svelte';
  import {t} from 'svelte-i18n-lingui';
  import {Label} from '../ui/label';
  import StompSafeLcmRichTextEditor from '../stomp/stomp-safe-lcm-rich-text-editor.svelte';
  import AudioInput, {fieldWithAudioClass} from './audio-input.svelte';
  import FieldAudioDialog from './field-audio-dialog.svelte';
  import {audioLabel, besideAudio, joinAudio} from '$lib/writing-system/join-audio';
  import {useProjectContext} from '$project/project-context.svelte';

  const projectContext = useProjectContext();
  const supportsAudio = $derived(projectContext?.features.audio);
  const fieldBodyProps = tryUseFieldBody();
  const labelledBy = fieldBodyProps?.labelId;

  let {
    value = $bindable(),
    ...constProps
  }: {
    value: IRichMultiString;
    readonly?: boolean;
    writingSystems: ReadonlyArray<ReadonlyDeep<IWritingSystem>>;
    onchange?: (wsId: string, value: IRichString | undefined, values: IRichMultiString) => void;
    autofocus?: boolean;
  } = $props();

  const {readonly = false, writingSystems, onchange, autofocus} = $derived(constProps);
  let visibleWritingSystems = $derived(supportsAudio ? writingSystems : writingSystems.filter((ws) => !ws.isAudio));

  function onRichTextChange(wsId: string) {
    let richString = value[wsId];
    richString?.spans.forEach((span) => (span.ws ??= wsId));
    onchange?.(wsId, richString, value);
  }

  function getAudioId(richString: IRichString | undefined): string | undefined {
    return richString?.spans[0].text;
  }

  function setAudioId(audioId: string | undefined, wsId: string) {
    let richString = audioId === undefined ? undefined : {spans: [{text: audioId ?? '', ws: wsId}]};
    if (richString) {
      value[wsId] = richString;
    } else {
      delete value[wsId];
    }
    onchange?.(wsId, richString, value);
  }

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
          <StompSafeLcmRichTextEditor
            bind:value={value[ws.wsId]}
            normalWs={ws.wsId}
            id={inputId}
            aria-labelledby="{labelledBy ?? ''} {labelId}"
            {readonly}
            autofocus={autofocus && i === 0}
            onchange={() => onRichTextChange(ws.wsId)}
            aria-label={ws.abbreviation}
          />
          {#if audio}
            <AudioInput
              bind:audioId={() => getAudioId(value[audio.ws.wsId]), (audioId) => setAudioId(audioId, audio.ws.wsId)}
              onrecord={(button) => audioDialog?.record(audio, button)}
              wsLabel={audioLabel(audio)}
              {readonly}
              compact
            />
          {/if}
        </div>
      {:else if audio}
        <AudioInput
          bind:audioId={() => getAudioId(value[audio.ws.wsId]), (audioId) => setAudioId(audioId, audio.ws.wsId)}
          onrecord={(button) => audioDialog?.record(audio, button)}
          wsLabel={audioLabel(audio)}
          {readonly}
        />
        {#if audio.writtenAs.length}
          {@const writtenAs = audio.writtenAs.map((text) => text.abbreviation).join(', ')}
          <p class="text-sm text-muted-foreground @lg/editor:col-start-2">{$t`For ${writtenAs}`}</p>
        {/if}
      {/if}
    </div>
  {/each}
</div>

{#if supportsAudio && !readonly}
  <FieldAudioDialog bind:this={audioDialog} onSubmit={(wsId, audioId) => setAudioId(audioId, wsId)} />
{/if}
