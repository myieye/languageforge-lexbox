<script lang="ts">
  import {t} from 'svelte-i18n-lingui';
  import {PLUGIN_API_VERSION} from './plugin-api-types';
  import type {PluginManifest} from './plugin-manifest';

  interface Props {
    manifest: PluginManifest;
  }

  const {manifest}: Props = $props();
  const pluginApi = $derived(manifest.apiVersion);
  const hostApi = PLUGIN_API_VERSION;
</script>

<ul class="space-y-1 text-xs text-muted-foreground break-words" data-testid="plugin-needs-newer-app-reasons">
  {#if pluginApi < 1}
    <li>{$t`Unknown plugin API version`}</li>
  {:else if pluginApi > hostApi}
    <li>{$t`Made for plugin API ${pluginApi}. This FieldWorks Lite has plugin API ${hostApi}.`}</li>
  {/if}
  {#each manifest.unknownPermissions as token (token)}
    <li>{$t`Unknown permission: ${token}`}</li>
  {/each}
</ul>
