<script lang="ts">
  import type {ComponentProps} from 'svelte';
  import {Input} from '../ui/input';
  import {StompGuard} from './stomp-guard.svelte';
  import {mergeProps} from 'bits-ui';
  import {useIdleService} from '$lib/services/idle-service.svelte';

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
</script>

<Input bind:value={guard.value} {...mergeProps({onchange: commitAnyChanges}, rest)} />
