<script lang="ts">
  import {TitlePage} from '$lib/layout';
  import t from '$lib/i18n';
  import CreateUser from '$lib/components/Users/CreateUser.svelte';
  import {goto} from '$app/navigation';
  import {resolve} from '$app/paths';
  import {page} from '$app/state';
  import {register} from '$lib/user';
  import RegisterWithGoogleButton from '$lib/components/RegisterWithGoogleButton.svelte';
  import {getContinueUrl, getReturnUrl} from '$lib/util/returnUrl';

  const returnUrl = $derived(getReturnUrl(page.url));

  async function onSubmit(): Promise<void> {
    if (returnUrl) {
      window.location.assign(returnUrl);
    } else {
      await goto(resolve('/home'), { invalidateAll: true }); // invalidate so we get the user from the server
    }
  }
</script>

<TitlePage title={$t('register.title')}>
  <div class="flex flex-col pb-2">
    <RegisterWithGoogleButton href={`/api/login/google?redirectTo=${encodeURIComponent(returnUrl)}`}/>
  </div>
  <div class="divider lowercase">{$t('common.or')}</div>
  <CreateUser handleSubmit={(...args) => register(...args, getContinueUrl(returnUrl))} onSubmitted={onSubmit} showAnalyticsOptOut />
</TitlePage>
