<script lang="ts" module>
  export type StompFieldsHostProps = {
    location: Parameters<typeof initRootLocation>[0];
    onplain: (value: string) => void;
    onrich: (value: string) => void;
    onselect: (values: string[]) => void;
    readonly?: boolean;
  };
</script>

<script lang="ts">
  import MultiSelect from '$lib/components/field-editors/multi-select.svelte';
  import type {IRichString} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IRichString';
  import {initRootLocation} from '$lib/services/root-location-service';
  import StompSafeInput from '../stomp-safe-input.svelte';
  import StompSafeLcmRichTextEditor from '../stomp-safe-lcm-rich-text-editor.svelte';

  let {location, onplain, onrich, onselect, readonly = false}: StompFieldsHostProps = $props();

  // svelte-ignore state_referenced_locally
  initRootLocation(location);
  let plain = $state('hello');
  let rich = $state<IRichString | undefined>({spans: [{text: 'hello', ws: 'en'}]});
  let selected = $state<string[]>([]);
</script>

<StompSafeInput bind:value={plain} {readonly} onchange={() => onplain(plain)} />
<StompSafeLcmRichTextEditor
  bind:value={rich}
  {readonly}
  onchange={() => onrich(rich?.spans.map((s) => s.text).join('') ?? '')}
/>
<MultiSelect
  bind:values={selected}
  options={['a', 'b']}
  idSelector={(v) => v}
  labelSelector={(v) => v}
  {readonly}
  onchange={onselect}
/>
