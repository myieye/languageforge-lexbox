<script lang="ts">
  import {tScoped} from '$lib/i18n';

  interface Props {
    usesFwLite: boolean;
  }

  const { usesFwLite }: Props = $props();

  const t = tScoped('project_page.reset_project_modal');
</script>

{#if usesFwLite}
  <div class="alert alert-warning mb-4">
    <span class="i-mdi-alert text-2xl shrink-0"></span>
    <span>{$t('used_in_fw_lite')}</span>
  </div>
{/if}
<p class="mb-4">{$t('language_forge_note')}</p>
