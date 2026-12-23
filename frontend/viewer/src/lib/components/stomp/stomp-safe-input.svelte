<script lang="ts">
  import {untrack, type ComponentProps} from 'svelte';
  import {Input} from '../ui/input';
  import {StompGuard} from './stomp-guard.svelte';
  import {mergeProps} from 'bits-ui';
  import {commitWhenAway} from '$lib/services/idle-service';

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

  commitWhenAway(commitAnyChanges);
</script>

<Input
  bind:value={guard.value}
  {...mergeProps(
    {
      onchange: commitAnyChanges,
      // The browser reports no change when text is back to what it was at focus, but a hidden page may have saved in between.
      // Untracked, because removing a focused input fires blur inside the Svelte update that removes it.
      onblur: () => untrack(commitAnyChanges),
    },
    rest,
  )}
/>
