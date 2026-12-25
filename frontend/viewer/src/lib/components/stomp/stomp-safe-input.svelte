<script lang="ts">
  import {untrack, type ComponentProps} from 'svelte';
  import {Input} from '../ui/input';
  import ReplacedTextNote from './replaced-text-note.svelte';
  import {StompGuard} from './stomp-guard.svelte';
  import {mergeProps} from 'bits-ui';
  import {onEditorCommit} from '../editor/editor-root.svelte';
  import {useIdleService} from '$lib/services/idle-service.svelte';
  import {onceMoved} from '$lib/utils/keep-focus';

  type Props = ComponentProps<typeof Input> & {onchange: () => void};

  let {value = $bindable(), onchange, ...rest}: Props = $props();

  const guard = new StompGuard(
    () => value,
    (newValue) => (value = newValue),
  );

  function commitAnyChanges() {
    if (guard.isDirty) {
      guard.commitAndUnlock();
      onchange();
    }
  }

  useIdleService().onLeaving(commitAnyChanges);
  onEditorCommit(commitAnyChanges);

  let ref = $state<HTMLInputElement | null>(null);

  function onLeavingField() {
    // A refresh that removes the field reports its text itself
    onceMoved(() => ref && commitAnyChanges());
  }

  // A refresh can bring back the same text in another encoding. Writing that to the input being typed in
  // would move the caret and break a composition (e.g. Korean).
  function shownValue() {
    const shown = ref === document.activeElement ? ref?.value : undefined;
    return typeof guard.value === 'string' && shown?.normalize() === guard.value.normalize() ? shown : guard.value;
  }
</script>

<Input
  bind:ref
  bind:value={shownValue, (newValue) => (guard.value = newValue)}
  {...mergeProps(
    {
      onchange: onLeavingField,
      // The browser reports no change when the text is as it was at focus, but a hidden page may have saved in between.
      // Untracked, because removing a focused input fires blur inside the Svelte update that removes it.
      onblur: () => untrack(onLeavingField),
    },
    rest,
  )}
/>
<ReplacedTextNote text={guard.replacedText} />
