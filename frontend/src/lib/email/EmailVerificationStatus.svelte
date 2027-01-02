<script lang="ts" module>
  import {writable, type Writable} from 'svelte/store';
  import {defineContext} from '$lib/util/context';

  export const { use: useRequestedEmail, init: initRequestedEmail } = defineContext<Writable<string | null>>(() =>
    writable(),
  );
  export const { use: useEmailResult, init: initEmailResult } = defineContext<Writable<EmailResult | null>>(() =>
    writable(),
  );
</script>

<script lang="ts">
  import {onNavigate} from '$app/navigation';
  import {resolve} from '$app/paths';
  import {page} from '$app/state';
  import t from '$lib/i18n';
  import {slide} from 'svelte/transition';
  import type {LexAuthUser} from '$lib/user';
  import {EmailResult} from '.';
  import {Button} from '$lib/forms';
  import {getContinueUrl, parseReturnUrl} from '$lib/util/returnUrl';

  interface Props {
    user: LexAuthUser;
  }

  const { user }: Props = $props();

  // the verification email passes on the page where the user registered or asked for the email
  const continueUrl = $derived(getContinueUrl(parseReturnUrl(page.url.searchParams.get('returnTo'), page.url.origin)));

  let sendingVerificationEmail = $state(false);
  let sentVerificationEmail = $state(false);

  async function sendVerificationEmail(): Promise<void> {
    sendingVerificationEmail = true;
    try {
      const returnTo = getContinueUrl(page.url.pathname + page.url.search);
      const query = returnTo ? `?returnTo=${encodeURIComponent(returnTo)}` : '';
      const result = await fetch(`/api/user/sendVerificationEmail${query}`, { method: 'POST' });
      if (!result.ok) throw Error(`Failed to send verification email. ${result.status}: ${result.statusText}.`);
      sentVerificationEmail = true;
    } finally {
      sendingVerificationEmail = false;
    }
  }

  const emailResult = useEmailResult();
  const requestedEmail = useRequestedEmail();

  onNavigate(() => {
    emailResult.set(null);
    requestedEmail.set(null);
  });
</script>

{#if $requestedEmail}
  <div class="alert alert-info" transition:slide|local>
    <div>
      <div>{$t('account_settings.verify_email.you_have_mail')}</div>
      <span>{$t('account_settings.verify_email.verify_to_change', { $requestedEmail })}</span>
    </div>
    <span class="i-mdi-email-heart-outline"></span>
  </div>
{:else if $emailResult}
  <div class="alert alert-success" transition:slide|local>
    {#if $emailResult === EmailResult.VerifiedEmail}
      <span>{$t('account_settings.verify_email.verify_success')}</span>
    {:else}
      <span>{$t('account_settings.verify_email.change_success')}</span>
    {/if}
    <span class="i-mdi-check-circle-outline"></span>
    {#if continueUrl}
      <!-- eslint-disable-next-line svelte/no-navigation-without-resolve -->
      <a class="btn btn-primary" href={continueUrl}>{$t('account_settings.verify_email.continue')}</a>
    {:else}
      <a class="btn" href={resolve('/')}>{$t('account_settings.verify_email.go_to_projects')}</a>
    {/if}
  </div>
{:else if !user?.emailVerified}
  {#if sentVerificationEmail}
    <div class="alert alert-info" transition:slide|local>
      <div>
        <div>{$t('account_settings.verify_email.you_have_mail')}</div>
        <span>{$t('account_settings.verify_email.check_inbox')}</span>
      </div>
      <span class="i-mdi-email-heart-outline"></span>
    </div>
  {:else if user.email}
    <div class="alert alert-warning" transition:slide|local>
      <span>{$t('account_settings.verify_email.please_verify')}</span>
      <Button loading={sendingVerificationEmail} onclick={sendVerificationEmail}>
        {$t('account_settings.verify_email.resend')}
      </Button>
    </div>
  {/if}
{/if}

<style lang="postcss">
  .alert {
    @apply text-base;

    & > span[class*='i-mdi'] {
      flex: 0 0 40px;
      @apply text-5xl;
    }

    & > div {
      @apply flex-col items-start;
      & > div:first-child {
        @apply font-bold;
      }
    }
  }
</style>
