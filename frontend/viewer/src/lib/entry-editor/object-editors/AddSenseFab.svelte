<script lang="ts">
  import {Button} from '$lib/components/ui/button';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {pt} from '$lib/views/view-text';
  import {t} from 'svelte-i18n-lingui';

  const {
    onclick,
  }: { onclick: () => void } = $props();

  const viewService = useViewService();
</script>

<Button {onclick} data-add-sense variant="default" size="extended-fab" class="font-semibold" icon="i-mdi-plus-thick">
  {pt($t`Add sense`, $t`Add meaning`, viewService.currentView)}
</Button>
