<script lang="ts">
  import {ContextMenu as ContextMenuPrimitive} from 'bits-ui';

  let {ref = $bindable(null), ...restProps}: ContextMenuPrimitive.TriggerProps = $props();

  /** Letting go after a long press is a click too, unless the browser sent a contextmenu event. */
  function ignoreRelease(event: MouseEvent & {currentTarget: HTMLElement}) {
    if (event.currentTarget.dataset.state !== 'open') return;
    event.preventDefault();
    event.stopPropagation();
  }
</script>

<ContextMenuPrimitive.Trigger bind:ref data-slot="context-menu-trigger" onclickcapture={ignoreRelease} {...restProps} />
