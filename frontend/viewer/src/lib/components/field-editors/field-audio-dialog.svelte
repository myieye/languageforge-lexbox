<script lang="ts">
  import type {IWritingSystem} from '$lib/dotnet-types';
  import type {ReadonlyDeep} from 'type-fest';
  import {t} from 'svelte-i18n-lingui';
  import AudioDialog from '$lib/components/audio/AudioDialog.svelte';
  import {tryUseFieldBody} from '$lib/components/editor/field/field-root.svelte';
  import {useSubjectContext} from '$lib/entry-editor/object-editors/subject-context';
  import LexiconEditorPrimitive from '$lib/entry-editor/object-editors/LexiconEditorPrimitive.svelte';
  import OverrideFields from '$lib/views/OverrideFields.svelte';
  import {audioLabel, type AudioTarget} from '$lib/writing-system/join-audio';

  type WritingSystem = ReadonlyDeep<IWritingSystem>;

  let {
    onSubmit,
  }: {
    onSubmit: (wsId: string, audioId: string) => void;
  } = $props();

  // Fixed when the dialog opens: a sync can change the rows and what belongs to what while someone records
  let target = $state.raw<AudioTarget<WritingSystem>>();
  let open = $state(false);
  let returnFocusTo = $state.raw<HTMLElement | null>(null);

  export function record(newTarget: AudioTarget<WritingSystem>, newReturnFocusTo: HTMLElement | null) {
    target = newTarget;
    returnFocusTo = newReturnFocusTo;
    open = true;
  }

  const fieldProps = tryUseFieldBody();
  const subject = useSubjectContext();
  const wsLabel = $derived(target && audioLabel(target));
  const title = $derived(
    fieldProps?.label && wsLabel ? `${fieldProps.label}: ${wsLabel}` : fieldProps?.label || wsLabel,
  );
  const writtenAs = $derived(target && target.writtenAs.length > 1 ? target.writtenAs : []);
  const writtenAsLabels = $derived(writtenAs.map((ws) => ws.abbreviation).join(', '));
</script>

{#if target}
  <AudioDialog
    {title}
    fieldId={fieldProps?.fieldId}
    wsId={target.ws.wsId}
    bind:open
    {returnFocusTo}
    onSubmit={(audioId) => target && onSubmit(target.ws.wsId, audioId)}
  >
    {#if writtenAs.length}
      <p class="mb-4">{$t`One recording for: ${writtenAsLabels}`}</p>
    {/if}
    {#if subject?.current}
      <OverrideFields shownFields={fieldProps?.fieldId ? [fieldProps.fieldId] : []}>
        <LexiconEditorPrimitive object={subject.current} />
      </OverrideFields>
    {/if}
  </AudioDialog>
{/if}
