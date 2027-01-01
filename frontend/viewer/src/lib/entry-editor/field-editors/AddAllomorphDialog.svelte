<script lang="ts">
  import type {IAllomorph, IEntry, IMultiString, MorphTypeKind} from '$lib/dotnet-types';
  import * as Editor from '$lib/components/editor';
  import {MultiWsInput, type WsInputNote} from '$lib/components/field-editors';
  import {AppNotification} from '$lib/notifications/notifications';
  import {ConnectionLostError, unlessConnectionLost} from '$lib/services/backend-connection';
  import {useSaveHandler} from '$lib/services/save-event-service.svelte';
  import {useMiniLcmApi} from '$lib/services/service-provider';
  import {randomId} from '$lib/utils';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {useWritingSystemService} from '$project/data';
  import {isEqualForm, isSameForm} from '$project/data/allomorph-forms';
  import {checkLexemeForm, findMorphType, type LexemeFormCheck} from '$project/data/morph-type-markers';
  import {morphTypeLabel, useMorphTypesService} from '$project/data/morph-types.svelte';
  import {t} from 'svelte-i18n-lingui';
  import {watch} from 'runed';
  import type {ReadonlyDeep} from 'type-fest';
  import {useDrafts} from '../drafts.svelte';
  import {changedTexts} from '../merge-edit';
  import AddObjectDialog from '../object-editors/AddObjectDialog.svelte';

  let {open = $bindable(), entry, morphType, alternateForms, onadded}: {
    open: boolean;
    entry: ReadonlyDeep<IEntry>;
    morphType: MorphTypeKind;
    alternateForms: IAllomorph[];
    onadded: (id: string) => void;
  } = $props();

  const api = useMiniLcmApi();
  const saveHandler = useSaveHandler();
  const viewService = useViewService();
  const writingSystemService = useWritingSystemService();
  const morphTypes = useMorphTypesService();

  const drafts = useDrafts<{id: string, form: IMultiString}>('allomorph');

  let entryId = '';
  let id = '';
  /** An earlier try can have been added without an answer */
  let tried = false;
  let form = $state<IMultiString>({});
  let showNotes = $state(false);
  let continuing = $state(false);

  watch(() => open, () => {
    if (!open) return;
    entryId = entry.id;
    const draft = drafts.get(entryId);
    // One whose answer was lost can have been added all the same
    continuing = !!draft && !alternateForms.some(allomorph => allomorph.id === draft.id);
    id = continuing ? draft!.id : randomId();
    form = continuing ? {...draft!.form} : {};
    tried = continuing;
    showNotes = false;
  });

  function keep() {
    if (changedTexts(undefined, form, true).length) drafts.set(entryId, {id, form: $state.snapshot(form)});
    else drafts.delete(entryId);
  }

  const writingSystems = $derived.by(() => {
    const inView = writingSystemService.viewVernacularNoAudio(viewService.currentView);
    // The view can change while there is text
    return writingSystemService.vernacularNoAudio.filter(ws => inView.includes(ws) || form[ws.wsId]);
  });

  /** The markers may be left out, because the type is known */
  function check(text: string): LexemeFormCheck {
    const typed = findMorphType(text, morphTypes.current);
    if (typed.valid && !typed.leading && !typed.trailing) return {stored: text.trim()};
    return checkLexemeForm(text, morphType, morphTypes.current);
  }

  const checks = $derived(Object.entries(form).filter(([, text]) => text?.trim())
    .map(([wsId, text]) => ({wsId, text, ...check(text)})));
  const stored: IMultiString = $derived(Object.fromEntries(checks.map(({wsId, stored}) => [wsId, stored])));

  function problemWith({wsId, text, stored, problem}: typeof checks[number]): string | undefined {
    const example = problem?.kind === 'mismatch' && morphTypes.decorate(stored, morphType);
    if (example) {
      const type = morphTypes.byKind(morphType);
      return $t`For morph type ${type ? morphTypeLabel(type, writingSystemService) : ''}, type "${example}".`;
    }
    if (problem || !stored) return $t`The markers in "${text}" can't be used this way.`;
    if (stored.includes('[')) return $t`A form with [ ] needs an environment. Add it in FieldWorks Classic.`;
    if (!entry.lexemeForm[wsId]) return $t`Fill in the lexeme form in this writing system first.`;
    return undefined;
  }

  const notes = $derived(!showNotes ? {} : Object.fromEntries(checks.flatMap(check => {
    const message = problemWith(check);
    return message ? [[check.wsId, {message, severity: 'error'} satisfies WsInputNote] as const] : [];
  })));

  function validate(): string[] {
    showNotes = true;
    if (!checks.length) return [$t`${$t`Allomorph`} is required`];
    if (checks.some(problemWith)) return [$t`Check the allomorph.`];
    // An earlier try that was added without an answer isn't the same form twice
    const sameType = alternateForms.filter(allomorph => allomorph.id !== id && allomorph.morphType === morphType).map(allomorph => allomorph.form);
    if ([entry.lexemeForm, ...sameType].some(other => isSameForm(other, stored))) return [$t`The entry already has this form.`];
    return [];
  }

  async function submit() {
    try {
      await add();
    } catch (error) {
      if (!(error instanceof ConnectionLostError)) throw error;
      throw new ConnectionLostError($t`The allomorph may not have been added. Try again when the connection is back.`, {cause: error});
    }
  }

  async function add() {
    const [toEntryId, newId, text] = [entryId, id, $state.snapshot(stored)];
    function added() {
      drafts.delete(toEntryId);
      onadded(newId);
    }
    await saveHandler.handleSave(async () => {
      const earlier = tried && (await unlessConnectionLost(() => api.getAllomorphs(toEntryId))).find(allomorph => allomorph.id === newId);
      if (earlier) {
        added();
        if (!isEqualForm(earlier.form, text)) {
          AppNotification.display($t`Your first try was added after all`, {
            type: 'warning',
            description: $t`“${display(earlier.form)}” is in the list now, and “${display(text)}” was not added.`,
          });
        }
        return;
      }
      tried = true;
      try {
        await unlessConnectionLost(() => api.addAllomorph(toEntryId, newId, text, morphType));
      } catch (error) {
        const allomorphs = await unlessConnectionLost(() => api.getAllomorphs(toEntryId)).catch(() => []);
        const isAdded = allomorphs.some(allomorph => allomorph.id === newId);
        if (isAdded) {
          added();
          open = false;
        }
        if (!(error instanceof ConnectionLostError)) throw error;
        if (!isAdded) throw error;
        return;
      }
      added();
    });
  }

  function display(form: IMultiString): string {
    return writingSystemService.vernacularNoAudio.map(({wsId}) => morphTypes.decorate(form[wsId], morphType)).filter(Boolean).join(', ');
  }
</script>

<AddObjectDialog
  bind:open
  title={$t`Add allomorph`}
  description={$t`Once added, it can only be changed or removed in FieldWorks Classic. That is also where you set where it is used. Until then, the FieldWorks parser may use it anywhere in a word.`}
  submitLabel={$t`Add allomorph`}
  {validate}
  onsubmit={submit}
  onkeep={keep}
  ondiscard={() => drafts.delete(entryId)}>
  {#if continuing}
    <p role="status" class="col-span-full text-sm text-muted-foreground">{$t`Continuing your unfinished allomorph.`}</p>
  {/if}
  <Editor.Field.Root class="gap-2">
    <Editor.Field.Title name={$t`Allomorph`} />
    <Editor.Field.Body subGrid>
      <MultiWsInput bind:value={form} {writingSystems} {notes} autofocus />
    </Editor.Field.Body>
  </Editor.Field.Root>
</AddObjectDialog>
