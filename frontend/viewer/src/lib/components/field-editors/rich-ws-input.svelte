<script lang="ts">
  import type {IWritingSystem} from '$lib/dotnet-types';
  import type {ReadonlyDeep} from 'type-fest';
  import type {IRichString} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IRichString';
  import {tryUseFieldBody, useFieldReadonly} from '../editor/field/field-root.svelte';
  import {lettersAttribute} from '$lib/special-letters/special-letters-service.svelte';
  import StompSafeLcmRichTextEditor from '../stomp/stomp-safe-lcm-rich-text-editor.svelte';
  import {autocorrectFor} from '$lib/writing-system/autocorrect';
  import {directionFor} from '$lib/writing-system/text-direction';

  const fieldBodyProps = tryUseFieldBody();
  const labelledBy = fieldBodyProps?.labelId;

  let {
    value = $bindable(),
    ...constProps
  }: {
    value: IRichString | undefined;
    readonly?: boolean;
    writingSystem: ReadonlyDeep<IWritingSystem>;
    onchange?: (value: IRichString | undefined) => void;
    autofocus?: boolean;
  } = $props();

  const {writingSystem: ws, onchange, autofocus} = $derived(constProps);
  const fieldReadonly = useFieldReadonly(() => constProps.readonly);
  const readonly = $derived(fieldReadonly.current);

  function onRichTextChange() {
    value?.spans.forEach((span) => (span.ws ??= ws.wsId));
    onchange?.(value);
  }
</script>

<StompSafeLcmRichTextEditor
  bind:value
  normalWs={ws.wsId}
  dir={directionFor(ws)}
  onchange={onRichTextChange}
  {readonly}
  {...lettersAttribute(ws, readonly)}
  title={`${ws.name} (${ws.wsId})`}
  {autofocus}
  autocorrect={autocorrectFor(ws)}
  placeholder={ws.abbreviation}
  aria-label={ws.abbreviation}
  aria-labelledby={labelledBy}
/>
