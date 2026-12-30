<script lang="ts">
  import {Button, type ButtonProps} from '$lib/components/ui/button';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {pt} from '$lib/views/view-text';
  import {t} from 'svelte-i18n-lingui';

  const {
    large = false,
    ...restProps
  }: Pick<ButtonProps, 'onclick'> & {
    /** For thumbs, over the whole width */
    large?: boolean;
  } = $props();

  const viewService = useViewService();
</script>

<Button {...restProps} data-add-sense icon="i-mdi-plus" size={large ? 'default' : 'xs'} class={large ? 'w-full h-12 text-base' : undefined} title={pt($t`Add sense`, $t`Add meaning`, viewService.currentView)}>
  {pt($t`Add sense`, $t`Add meaning`, viewService.currentView)}
</Button>
