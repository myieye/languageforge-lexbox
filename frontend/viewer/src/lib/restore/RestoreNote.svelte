<script lang="ts">
  import {t} from 'svelte-i18n-lingui';

  import {cn} from '$lib/utils';

  let {id, class: className}: {id?: string; class?: string} = $props();
</script>

<!-- Only once the deletion has left this device: until then FieldWorks can't have it -->
<p {id} class={cn('text-sm', className)}>
  {$t`If this project syncs with FieldWorks Classic, information that only exists there, such as pronunciations and variants, may be gone.`}
</p>
