<script lang="ts">
  import {t} from 'svelte-i18n-lingui';
  import {Button} from '$lib/components/ui/button';
  import HomeMessage from './HomeMessage.svelte';

  interface Props {
    serverName: string;
    /** It may still answer */
    slow: boolean;
    loading: boolean;
    hasLocalProjects: boolean;
    retry: () => void;
  }

  const {serverName, slow, loading, hasLocalProjects, retry}: Props = $props();

  const problem = $derived(slow
    ? $t`${serverName} is taking a long time to answer.`
    : $t`Can't reach ${serverName}. Check your internet connection, or try again later.`);
</script>

<HomeMessage message={hasLocalProjects ? `${problem} ${$t`You can still use the projects on this device.`}` : problem}>
  <Button variant="secondary" icon="i-mdi-refresh" loading={loading && !slow} onclick={retry}>{$t`Try again`}</Button>
</HomeMessage>
