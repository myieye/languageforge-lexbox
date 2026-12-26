<script lang="ts">
  import {t} from 'svelte-i18n-lingui';
  import AudioDialog from './AudioDialog.svelte';
  import type {FieldAudioRequest} from './field-audio.svelte';
  import LexiconEditorPrimitive from '$lib/entry-editor/object-editors/LexiconEditorPrimitive.svelte';
  import OverrideFields from '$lib/views/OverrideFields.svelte';
  import {audioLabel, textLabels} from '$lib/writing-system/join-audio';

  let request = $state.raw<FieldAudioRequest>();
  let open = $state(false);

  export function add(newRequest: FieldAudioRequest) {
    request = newRequest;
    open = true;
  }

  const wsLabel = $derived(request && audioLabel(request.target));
  const title = $derived(
    request?.fieldLabel && wsLabel ? `${request.fieldLabel}: ${wsLabel}` : request?.fieldLabel || wsLabel,
  );
  const writtenAs = $derived(request && request.target.writtenAs.length > 1 ? request.target.writtenAs : []);
  const writtenAsLabels = $derived(textLabels(writtenAs));
</script>

{#if request}
  <AudioDialog
    {title}
    fieldId={request.fieldId}
    wsId={request.target.ws.wsId}
    bind:open
    canSave={request.canSave}
    getFocusTarget={request.getFocusTarget}
    onSubmit={request.onSubmit}
  >
    {#if writtenAs.length}
      <p class="mb-4">{$t`One recording for: ${writtenAsLabels}`}</p>
    {/if}
    {#if request.subject}
      <OverrideFields shownFields={request.fieldId ? [request.fieldId] : []}>
        <LexiconEditorPrimitive object={request.subject} />
      </OverrideFields>
    {/if}
  </AudioDialog>
{/if}
