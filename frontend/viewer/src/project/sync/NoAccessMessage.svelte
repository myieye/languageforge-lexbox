<script lang="ts">
  import {t} from 'svelte-i18n-lingui';

  const {serverName = 'Lexbox'}: { serverName?: string } = $props();
</script>

<!-- The app can't tell leaving, being removed and a deleted project apart, so it mustn't claim one of them -->
<div class="space-y-2 text-sm text-pretty">
  <p class="font-semibold">{$t`You don't have access to this project on ${serverName}`}</p>
  <p>{$t`You may have left or been removed, or the project may have been deleted. Changes are no longer sent or received.`}</p>
  <p>{$t`The project and all your changes are still on this device.`}</p>
  <p>{$t`To sync again, ask a project manager to add you. Syncing then continues when you next open or change the project.`}</p>
</div>
