<script lang="ts">
  import {onDestroy, onMount, type ComponentProps} from 'svelte';
  import {onEntering} from './entering';
  import ReplacedTextNote from './replaced-text-note.svelte';
  import {onFieldClosedByView} from '../editor/field/field-root.svelte';
  import {StompGuard} from './stomp-guard.svelte';
  import {mergeProps} from 'bits-ui';
  import {onEditorCommit} from '../editor/editor-root.svelte';
  import LcmRichTextEditor from '../lcm-rich-text-editor/lcm-rich-text-editor.svelte';
  import {useIdleService} from '$lib/services/idle-service.svelte';
  import {onceMoved} from '$lib/utils/keep-focus';
  import {useRootLocation} from '$lib/services/root-location-service';

  type Props = ComponentProps<typeof LcmRichTextEditor> & {onchange: () => void};

  let {value = $bindable(), onchange, ...rest}: Props = $props();

  const locationService = useRootLocation();

  const guard = new StompGuard(
    () => value,
    (newValue) => (value = newValue),
  );

  const entering = onEntering(() => guard.enter());

  function commitAnyChanges() {
    if (guard.isDirty) {
      guard.commitAndUnlock();
      onchange();
    }
  }

  useIdleService().onLeaving(commitAnyChanges);
  onEditorCommit(commitAnyChanges);
  onFieldClosedByView(commitAnyChanges);
  // The contenteditable blur event comes too late when navigation removes the editor,
  // so commit when the location changes, while the editor is still mounted.
  // onMount, not $effect: commitAnyChanges reads state, which would re-subscribe on every keystroke.
  // onMount runs the returned unsubscribe on destroy; onDestroy ignores a return value.
  onMount(() => locationService.subscribe(() => commitAnyChanges()));
  onDestroy(() => {
    commitAnyChanges();
  });
</script>

<LcmRichTextEditor
  bind:value={guard.value}
  {...mergeProps(
    {
      onchange: () => onceMoved(commitAnyChanges),
    },
    entering,
    rest,
  )}
/>
<ReplacedTextNote {guard} wsId={rest.normalWs} />
