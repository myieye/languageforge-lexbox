import {onDestroy} from 'svelte';
import {tryUseFieldBody} from '$lib/components/editor/field/field-root.svelte';
import type {IEntry, IExampleSentence, ISense, IWritingSystem} from '$lib/dotnet-types';
import {useSubjectContext} from '$lib/entry-editor/object-editors/subject-context';
import {useDialogsService} from '$lib/services/dialogs-service';
import type {FieldId} from '$lib/views/entity-config';
import type {AudioTarget} from '$lib/writing-system/join-audio';
import type {ReadonlyDeep} from 'type-fest';

export type FieldAudioTarget = AudioTarget<ReadonlyDeep<IWritingSystem>>;

/** Audio someone is adding to a field. Whether it can be saved there may change while they record. */
export interface FieldAudioRequest {
  target: FieldAudioTarget;
  fieldId?: FieldId;
  fieldLabel?: string;
  readonly subject?: IEntry | ISense | IExampleSentence;
  readonly canSave: boolean;
  onSubmit: (audioId: string) => void;
  getFocusTarget: () => HTMLElement | null;
}

interface FieldAudioOptions {
  readonly readonly: boolean;
  onSubmit: (wsId: string, audioId: string) => void;
}

/**
 * Lets a field open the recording dialog. The dialog belongs to the project, not to the field, because a sync can
 * remove the field or make it read-only while someone records, and the recording must not disappear with it.
 */
export function useFieldAudio(options: FieldAudioOptions) {
  const dialogsService = useDialogsService();
  const fieldProps = tryUseFieldBody();
  const subject = useSubjectContext();
  let gone = $state(false);
  onDestroy(() => (gone = true));

  return (target: FieldAudioTarget, getFocusTarget: () => HTMLElement | null) =>
    dialogsService.addFieldAudio({
      // Fixed when the dialog opens: a sync can also change the rows and what belongs to what
      target,
      fieldId: fieldProps?.fieldId,
      fieldLabel: fieldProps?.label,
      get subject() {
        return gone ? undefined : subject?.current;
      },
      get canSave() {
        return !gone && !options.readonly;
      },
      onSubmit: (audioId) => options.onSubmit(target.ws.wsId, audioId),
      getFocusTarget,
    });
}
