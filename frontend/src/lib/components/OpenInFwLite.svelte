<script lang="ts">
  import {page} from '$app/state';
  import {androidAppUrl, FW_LITE_DOWNLOAD_URL, getDevice, playStoreUrl, type Device} from '$lib/fw-lite-app';
  import t from '$lib/i18n';
  import {onMount} from 'svelte';

  interface Props {
    projectId: string;
  }

  const {projectId}: Props = $props();

  let device = $state<Device>();
  onMount(() => {
    device = getDevice(navigator);
  });
</script>

<!-- eslint-disable svelte/no-navigation-without-resolve -->
{#if device === 'android'}
  <a class="btn btn-primary" href={androidAppUrl(page.url.host, projectId)}>{$t('open_in_fw_lite.open_button')}</a>
  <p>
    {$t('open_in_fw_lite.no_app_yet')}
    <a class="link" href={playStoreUrl(page.url.host, projectId)}>{$t('open_in_fw_lite.google_play')}</a>
  </p>
{:else if device === 'ios'}
  <p>{$t('open_in_fw_lite.no_ios_app')}</p>
{:else if device === 'computer'}
  <p>{$t('open_in_fw_lite.on_a_computer')}</p>
  <a class="btn btn-primary" href={FW_LITE_DOWNLOAD_URL}>{$t('open_in_fw_lite.download_button')}</a>
{/if}
