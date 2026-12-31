<script lang="ts">
  import {t} from 'svelte-i18n-lingui';
  import AudioDialog from './AudioDialog.svelte';
  import type {FieldAudioRequest} from './field-audio.svelte';
  import LexiconEditorPrimitive from '$lib/entry-editor/object-editors/LexiconEditorPrimitive.svelte';
  import OverrideFields from '$lib/views/OverrideFields.svelte';
  import {audioLabel} from '$lib/writing-system/join-audio';
  import {AppNotification} from '$lib/notifications/notifications';
  import {isEntry, isSense} from '$lib/utils';
  import {saveFile} from '$lib/utils/save-file';
  import {delay} from '$lib/utils/time';
  import {useWritingSystemService} from '$project/data';
  import {useProjectContext} from '$project/project-context.svelte';
  import {watch} from 'runed';
  import {onDestroy, untrack} from 'svelte';
  import {keepAudio, leftAudio, type KeptAudio} from './kept-audio';

  let request = $state.raw<FieldAudioRequest>();
  let open = $state(false);
  let file = $state.raw<File>();

  const project = useProjectContext();
  const writingSystemService = useWritingSystemService();
  const projectKey = $derived(`${project.projectType}:${project.projectCode}`);

  let kept: ReturnType<typeof keepAudio> | undefined;
  /** Goes on being kept as it is */
  let taken: KeptAudio | undefined;
  /** The messages about audio that was left, by its id */
  // eslint-disable-next-line svelte/prefer-svelte-reactivity -- never shown
  const messages = new Map<string, () => void>();

  export async function add(newRequest: FieldAudioRequest) {
    request = newRequest;
    const place = placeOf(newRequest);
    const left = (await Promise.race([leftAudio(projectKey, project.projectData?.lastUserId), delay(500)]))?.findLast(
      (audio) => audio.place === place,
    );
    if (request !== newRequest) return;
    if (left) {
      taken = left;
      file = left.file;
      messages.get(left.id)?.();
    }
    open = true;
  }

  function placeOf({subject, fieldId, fieldLabel, target}: FieldAudioRequest): string {
    return [subject?.id, fieldId ?? fieldLabel, target.ws.wsId].join(':');
  }

  function textOf(subject: FieldAudioRequest['subject']): string {
    if (!subject) return '';
    if (isEntry(subject)) return writingSystemService.firstHeadword(subject);
    return isSense(subject)
      ? writingSystemService.firstDefOrGlossVal(subject)
      : writingSystemService.firstSentenceOrTranslationVal(subject);
  }

  watch(
    () => file,
    () => {
      kept?.forget();
      kept =
        file &&
        request &&
        keepAudio(
          {
            project: projectKey,
            user: project.projectData?.lastUserId,
            place: placeOf(request),
            label: [textOf(request.subject), title].filter(Boolean).join(', '),
            file,
          },
          file === taken?.file ? taken.id : undefined,
        );
    },
  );
  onDestroy(() => kept?.release());

  // The view is shown before the project is open
  $effect(() => {
    if (project.maybeApi) untrack(() => void tellWhatIsLeft());
  });

  async function tellWhatIsLeft() {
    for (const {id, label, file} of await leftAudio(projectKey, project.projectData?.lastUserId)) {
      messages.set(
        id,
        AppNotification.displayAction(
          $t`Audio was not saved: ${label}`,
          {
            label: $t`Download`,
            callback: () => void saveFile(file, file.name),
          },
          {type: 'warning', description: $t`To save it, choose the microphone in the same field again.`},
        ),
      );
    }
  }

  const wsLabel = $derived(request && audioLabel(request.target));
  const title = $derived(
    request?.fieldLabel && wsLabel ? `${request.fieldLabel}: ${wsLabel}` : request?.fieldLabel || wsLabel,
  );
</script>

{#if request}
  <AudioDialog
    {title}
    fieldId={request.fieldId}
    wsId={request.target.ws.wsId}
    bind:open
    bind:selectedFile={file}
    canSave={request.canSave}
    getFocusTarget={request.getFocusTarget}
    onSubmit={request.onSubmit}
  >
    {#if wsLabel && request.target.writtenAs.length > 1}
      <p class="mb-4">{$t`One recording for: ${wsLabel}`}</p>
    {/if}
    {#if request.subject}
      <OverrideFields shownFields={request.fieldId ? [request.fieldId] : []}>
        <LexiconEditorPrimitive object={request.subject} />
      </OverrideFields>
    {/if}
  </AudioDialog>
{/if}
