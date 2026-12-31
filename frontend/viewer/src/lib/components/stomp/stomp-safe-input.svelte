<script lang="ts">
  import {onDestroy, untrack, type ComponentProps} from 'svelte';
  import {Input} from '../ui/input';
  import {onEntering} from './entering';
  import ReplacedTextNote from './replaced-text-note.svelte';
  import {onFieldClosedByView} from '../editor/field/field-root.svelte';
  import {StompGuard} from './stomp-guard.svelte';
  import {mergeProps} from 'bits-ui';
  import {onEditorCommit} from '../editor/editor-root.svelte';
  import {useIdleService} from '$lib/services/idle-service.svelte';
  import {isKeepingFocus, onceMoved} from '$lib/utils/keep-focus';

  type Props = ComponentProps<typeof Input> & {onchange: () => void; wsId?: string};

  let {value = $bindable(), onchange, wsId, ...rest}: Props = $props();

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

  let ref = $state<HTMLInputElement | null>(null);
  let destroyed = false;

  function onLeavingField() {
    onceMoved(() => destroyed || commitAnyChanges());
  }
  // Only Chromium blurs a focused field that is removed, e.g. by the browser's Back button
  onDestroy(() => {
    // A refresh that removes the field reports its text itself
    if (!isKeepingFocus()) commitAnyChanges();
    destroyed = true;
  });

  // A refresh can bring back the same text in another encoding. Writing that to the input being typed in
  // would move the caret and break a composition (e.g. Korean).
  function shownValue() {
    const shown = ref === document.activeElement ? ref?.value : undefined;
    return typeof guard.value === 'string' && shown?.normalize() === guard.value.normalize() ? shown : guard.value;
  }
</script>

<!-- Else the full stop of an Arabic or Hebrew text stands at its beginning -->
<Input
  dir="auto"
  bind:ref
  bind:value={shownValue, (newValue) => (guard.value = newValue)}
  {...mergeProps(
    {
      onchange: onLeavingField,
      // The browser reports no change when the text is as it was at focus, but a hidden page may have saved in between.
      // Untracked, because removing a focused input fires blur inside the Svelte update that removes it.
      onblur: () => untrack(onLeavingField),
    },
    entering,
    rest,
  )}
/>
<ReplacedTextNote {guard} {wsId} />
