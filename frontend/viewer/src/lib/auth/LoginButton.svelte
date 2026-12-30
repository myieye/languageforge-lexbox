<script lang="ts">
  import * as ResponsiveMenu from '$lib/components/responsive-menu';
  import type {ILexboxServer, IServerStatus} from '$lib/dotnet-types';
  import {LoginResult} from '$lib/dotnet-types';
  import {useAuthService} from '$lib/services/service-provider';
  import {Button} from '$lib/components/ui/button';
  import {AppNotification} from '$lib/notifications/notifications';
  import {openUrl} from '$lib/services/url-opener';
  import {t} from 'svelte-i18n-lingui';
  import {webLoginUrl} from './web-login-url';

  const authService = useAuthService();

  interface Props {
    status: Omit<IServerStatus, 'displayName'>;
    text?: string | undefined;
    statusChange?: (status: 'logged-in' | 'logged-out') => void;
  }

  let {
    status,
    text = undefined,
    statusChange = () =>{    }
  }: Props = $props();
  let server = $derived(status.server);
  let loading = $state(false);


  async function login(server: ILexboxServer) {
    loading = true;
    try {
      if (!(await authService.useSystemWebView())) {
        location.assign(webLoginUrl(server));
        return;
      }
      const result = await authService.signInWebView(server);

      if (result === LoginResult.Success) {
        statusChange('logged-in');
      } else if (result === LoginResult.Offline) {
        AppNotification.displayAction(
          $t`You appear to be offline. Can you connect to ${server.displayName}?`,
          {
            label: $t`Open in browser`,
            callback: () => {
              void openUrl(server.authority);
              return {dismiss: true};
            },
          },
          {type: 'warning'},
        );
      } else {
        AppNotification.display($t`Login cancelled.`, {type: 'warning', timeout: 'short'});
      }
    } finally {
      loading = false;
    }
  }

  async function logout(server: ILexboxServer) {
    loading = true;
    try {
      await authService.logout(server);
      statusChange('logged-out');
    } finally {
      loading = false;
    }
  }

</script>

{#if status.loggedIn}
  <ResponsiveMenu.Root>
    <ResponsiveMenu.Trigger>
      {#snippet child({ props })}
        <Button {...props} {loading} icon="i-mdi-account-circle">
          {status.loggedInAs}
        </Button>
        {/snippet}
    </ResponsiveMenu.Trigger>
    <ResponsiveMenu.Content>
      <ResponsiveMenu.Item icon="i-mdi-logout" onSelect={() => logout(server)}>
        {$t`Log out`}
      </ResponsiveMenu.Item>
    </ResponsiveMenu.Content>
  </ResponsiveMenu.Root>
{:else}
  <Button {loading} variant="secondary" onclick={() => login(server)} icon="i-mdi-login">
    {text ?? $t`Log in to see projects`}
  </Button>
{/if}
