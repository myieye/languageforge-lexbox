<script lang="ts">
  import type {IWritingSystem} from '$lib/dotnet-types';
  import type {ReadonlyDeep} from 'type-fest';
  import {tryUseFieldBody, useFieldReadonly} from '../editor/field/field-root.svelte';
  import {lettersAttribute} from '$lib/special-letters/special-letters-service.svelte';
  import StompSafeInput from '../stomp/stomp-safe-input.svelte';
  import {autocorrectFor} from '$lib/writing-system/autocorrect';
  import {directionFor} from '$lib/writing-system/text-direction';

  const fieldBodyProps = tryUseFieldBody();
  const labelledBy = fieldBodyProps?.labelId;

  let {
    value = $bindable(),
    autofocus,
    ...constProps
  }: {
    value: string | undefined;
    readonly?: boolean;
    writingSystem: ReadonlyDeep<IWritingSystem>;
    onchange?: (value: string | undefined) => void;
    autofocus?: boolean;
  } = $props();

  const {writingSystem: ws, onchange} = $derived(constProps);
  const fieldReadonly = useFieldReadonly(() => constProps.readonly);
  const readonly = $derived(fieldReadonly.current);
</script>

<StompSafeInput
  {readonly}
  {...lettersAttribute(ws, readonly)}
  bind:value
  wsId={ws.wsId}
  lang={ws.wsId}
  dir={directionFor(ws)}
  data-ws={ws.wsId}
  title={`${ws.name} (${ws.wsId})`}
  placeholder={ws.abbreviation}
  {autofocus}
  autocorrect={autocorrectFor(ws)}
  aria-labelledby={labelledBy}
  onchange={() => onchange?.(value)}
/>
