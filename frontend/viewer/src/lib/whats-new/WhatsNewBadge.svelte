<script lang="ts">
  import {plural} from 'svelte-i18n-lingui';
  import {Badge} from '$lib/components/ui/badge';
  import {whatsNew} from './whats-new.svelte';
</script>

<Badge class="ml-auto">{$plural(whatsNew.new.length, {one: '# new', other: '# new'})}</Badge>
