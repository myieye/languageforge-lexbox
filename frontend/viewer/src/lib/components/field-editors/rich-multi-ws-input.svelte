<script lang="ts">
  import {type IRichMultiString, type IWritingSystem} from '$lib/dotnet-types';
  import type {ReadonlyDeep} from 'type-fest';
  import type {IRichString} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IRichString';
  import {tryUseFieldBody, useFieldReadonly} from '../editor/field/field-root.svelte';
  import {Label} from '../ui/label';
  import {lettersAttribute} from '$lib/special-letters/special-letters-service.svelte';
  import StompSafeLcmRichTextEditor from '../stomp/stomp-safe-lcm-rich-text-editor.svelte';
  import AudioInput, {rowWithAudioClass} from './audio-input.svelte';
  import {useFieldAudio} from '$lib/components/audio/field-audio.svelte';
  import {audioLabel, joinAudio} from '$lib/writing-system/join-audio';
  import {cn} from '$lib/utils';
  import {useProjectContext} from '$project/project-context.svelte';
  import {autocorrectFor} from '$lib/writing-system/autocorrect';
  import {directionFor} from '$lib/writing-system/text-direction';
  import {shortLabel} from '$lib/writing-system/short-label';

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

  const {writingSystems, onchange, autofocus} = $derived(constProps);
  const fieldReadonly = useFieldReadonly(() => constProps.readonly);
  const readonly = $derived(fieldReadonly.current);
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

  const rows = $derived(joinAudio(visibleWritingSystems));

  const addAudio = useFieldAudio({
    field: fieldBodyProps,
    get readonly() {
      return readonly;
    },
    onSubmit: (wsId, audioId) => {
      setAudioId(audioId, wsId);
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
    <div
      class={cn(
        'grid gap-y-2 @lg/editor:grid-cols-subgrid col-span-full items-baseline',
        row.kind === 'text' && audio && rowWithAudioClass,
      )}
      title={wsTitle}
    >
      <Label id={labelId} for={inputId}>{shortLabel(ws, visibleWritingSystems)}</Label>
      {#if row.kind === 'text'}
        <StompSafeLcmRichTextEditor
          bind:value={value[ws.wsId]}
          normalWs={ws.wsId}
          dir={directionFor(ws)}
          id={inputId}
          title={wsTitle}
          aria-labelledby="{labelledBy ?? ''} {labelId}"
          {readonly}
          {...lettersAttribute(ws, readonly)}
          autofocus={autofocus && i === 0}
          autocorrect={autocorrectFor(ws)}
          onchange={() => onRichTextChange(ws.wsId)}
          aria-label={shortLabel(ws, visibleWritingSystems)}
        />
        {#if audio}
          <AudioInput
            bind:audioId={() => getAudioId(value[audio.ws.wsId]), (audioId) => setAudioId(audioId, audio.ws.wsId)}
            onrecord={(getFocusTarget) => addAudio(audio, getFocusTarget)}
            wsLabel={audioLabel(audio)}
            shared={audio.writtenAs.length > 1}
            {readonly}
            compact
          />
        {/if}
      {:else if audio}
        <AudioInput
          bind:audioId={() => getAudioId(value[audio.ws.wsId]), (audioId) => setAudioId(audioId, audio.ws.wsId)}
          onrecord={(getFocusTarget) => addAudio(audio, getFocusTarget)}
          wsLabel={audioLabel(audio)}
          {readonly}
        />
      {/if}
    </div>
  {/each}
</div>
