<script lang="ts">
  import Email from '$lib/email/Email.svelte';
  import t from '$lib/i18n';

  interface Props {
    name: string;
    baseUrl: string;
    projectName: string;
    projectCode: string;
    count: number;
  }

  const {
    name,
    baseUrl,
    projectName,
    projectCode,
    count
  }: Props = $props();
  let projectUrl = $derived(new URL(`/project/${encodeURIComponent(projectCode)}`, baseUrl));
</script>

<Email subject={$t('emails.people_waiting.subject', {count, projectName})} {name}>
  <mj-text>{$t('emails.people_waiting.body', {count, projectName})}</mj-text>
  <mj-text>{$t('emails.people_waiting.what_to_do')}</mj-text>
  <mj-button href={projectUrl}>{$t('emails.people_waiting.view_button')}</mj-button>
</Email>
