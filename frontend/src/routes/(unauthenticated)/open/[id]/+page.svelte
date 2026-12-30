<script lang="ts">
  import OpenInFwLite from '$lib/components/OpenInFwLite.svelte';
  import t from '$lib/i18n';
  import {TitlePage} from '$lib/layout';
  import type {PageData} from './$types';

  const {data}: {data: PageData} = $props();
</script>

<svelte:head>
  <meta name="robots" content="noindex" />
</svelte:head>

<TitlePage title={$t('open_in_fw_lite.title')}>
  <div class="space-y-4">
    <p>{$t('open_in_fw_lite.members_only')}</p>
    <OpenInFwLite projectId={data.projectId} />
  </div>
</TitlePage>
