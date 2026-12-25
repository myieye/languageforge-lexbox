<script lang="ts">
  import type {IAllomorph, IEntry, IMultiString, MorphTypeKind} from '$lib/dotnet-types';
  import * as Editor from '$lib/components/editor';
  import {MultiWsInput, Select, type WsInputNote} from '$lib/components/field-editors';
  import {ConnectionLostError, unlessConnectionLost} from '$lib/services/backend-connection';
  import {useSaveHandler} from '$lib/services/save-event-service.svelte';
  import {useMiniLcmApi} from '$lib/services/service-provider';
  import {randomId} from '$lib/utils';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {useWritingSystemService} from '$project/data';
  import {allomorphTypes, isSameAllomorph, withoutEmptyTexts} from '$project/data/allomorph-types';
  import {checkLexemeForm, findMorphType, type LexemeFormCheck} from '$project/data/morph-type-markers';
  import {morphTypeLabel, useMorphTypesService} from '$project/data/morph-types.svelte';
  import {t} from 'svelte-i18n-lingui';
  import {watch} from 'runed';
  import type {ReadonlyDeep} from 'type-fest';
  import {useDrafts} from '../drafts.svelte';
  import {changedTexts} from '../merge-edit';
  import AddObjectDialog from '../object-editors/AddObjectDialog.svelte';

  type Draft = {
    id: string;
    form: IMultiString;
    /** Only if the user picked one */
    morphType?: MorphTypeKind;
    /** There was no answer, so it may have been added */
    sent?: boolean;
  };

  let {open = $bindable(), entry, alternateForms, onadded}: {
    open: boolean;
    entry: ReadonlyDeep<IEntry>;
    alternateForms: IAllomorph[];
    onadded: (id: string) => Promise<void>;
  } = $props();

  const api = useMiniLcmApi();
  const saveHandler = useSaveHandler();
  const viewService = useViewService();
  const writingSystemService = useWritingSystemService();
  const morphTypes = useMorphTypesService();
  const drafts = useDrafts<Draft>('allomorph');

  let entryId = '';
  let draft = $state<Draft>({id: '', form: {}});
  let continuing = $state(false);
  let showNotes = $state(false);

  watch(() => open, () => {
    if (!open) return;
    entryId = entry.id;
    const unfinished = drafts.get(entryId);
    continuing = !!unfinished && !alternateForms.some(({id}) => id === unfinished.id);
    draft = continuing ? structuredClone($state.snapshot(unfinished!)) : {id: randomId(), form: {}};
    showNotes = false;
  });

  const writingSystems = $derived.by(() => {
    const inView = writingSystemService.viewVernacularNoAudio(viewService.currentView);
    // The view can change while there is text
    return writingSystemService.vernacularNoAudio.filter(ws => inView.includes(ws) || draft.form[ws.wsId]);
  });

  const kinds = $derived(allomorphTypes(entry));
  const typeOptions = $derived(kinds.flatMap(kind => morphTypes.byKind(kind) ?? []));
  const morphType = $derived.by(() => {
    if (draft.morphType && kinds.includes(draft.morphType)) return draft.morphType;
    if (kinds.includes(entry.morphType)) return entry.morphType;
    if (entry.components.length) return kinds[0];
    // The half of a circumfix
    const typed = findMorphType(writingSystemService.first(draft.form, writingSystems) ?? '', morphTypes.current);
    return typed.valid && kinds.includes(typed.kind) ? typed.kind : undefined;
  });

  /** The markers may be left out, because the type is known */
  function check(text: string, kind: MorphTypeKind): LexemeFormCheck {
    const typed = findMorphType(text, morphTypes.current);
    if (typed.valid && !typed.leading && !typed.trailing) return {stored: text.trim()};
    return checkLexemeForm(text, kind, morphTypes.current);
  }

  const checks = $derived(Object.entries(draft.form).filter(([, text]) => text?.trim())
    .map(([wsId, text]) => ({wsId, text, ...(morphType ? check(text, morphType) : {stored: text.trim()})})));
  const stored = $derived(withoutEmptyTexts(Object.fromEntries(checks.map(({wsId, stored}) => [wsId, stored]))));

  const notes = $derived(!showNotes ? {} : Object.fromEntries(checks.flatMap(({wsId, text, stored, problem}) => {
    if (!problem) return [];
    const type = morphType && morphTypes.byKind(morphType);
    const label = type ? morphTypeLabel(type, writingSystemService) : '';
    const expected = morphType && morphTypes.decorate(stored, morphType);
    const message = problem.kind === 'mismatch' && expected
      ? $t`For morph type ${label}, type "${expected}".`
      : $t`The markers in "${text}" can't be used this way.`;
    return [[wsId, {message, severity: 'error'} satisfies WsInputNote] as const];
  })));

  function validate(): string[] {
    showNotes = true;
    if (checks.some(({problem}) => problem)) return [$t`Check the form.`];
    if (!Object.keys(stored).length) return [$t`${$t`Allomorph`} is required`];
    if (!morphType) return [$t`${$t`Morph type`} is required`];
    const mainWs = writingSystemService.defaultVernacular?.wsId ?? '';
    if (stored[mainWs] && !entry.lexemeForm[mainWs] && !entry.citationForm[mainWs]) return [$t`Fill in the lexeme form of the entry first.`];
    // an earlier try that arrived isn't the same form twice
    const forms = [{...entry, id: '', form: entry.lexemeForm}, ...alternateForms].filter(({id}) => id !== draft.id);
    if (forms.some(form => isSameAllomorph(form, {form: stored, morphType}))) return [$t`The entry already has this form.`];
    return [];
  }

  async function submit(): Promise<string[]> {
    const {id, sent} = draft;
    const [toEntryId, form, kind] = [entryId, $state.snapshot(stored), morphType!];
    try {
      const arrived = sent && (await unlessConnectionLost(() => api.getAllomorphs(toEntryId))).find(a => a.id === id);
      if (arrived && !isSameAllomorph(arrived, {form, morphType: kind})) {
        draft.id = randomId();
        draft.sent = false;
        await onadded(id);
        const added = morphTypes.decorate(writingSystemService.first(arrived.form, writingSystemService.vernacularNoAudio), arrived.morphType) ?? '';
        return [$t`"${added}" was added already. It can only be changed in FieldWorks Classic.`];
      }
      if (!arrived) {
        draft.sent = true;
        await saveHandler.handleSave(() => unlessConnectionLost(() => api.addAllomorph(toEntryId, id, form, kind)));
      }
    } catch (error) {
      if (error instanceof ConnectionLostError) return [$t`The allomorph may not have been added. Try again when the connection is back.`];
      draft.sent = false; // refused
      throw error;
    }
    drafts.delete(toEntryId);
    void onadded(id);
    return [];
  }

  function keep() {
    if (draft.sent || changedTexts(undefined, draft.form).length) drafts.set(entryId, $state.snapshot(draft));
    else drafts.delete(entryId);
  }
</script>

<AddObjectDialog
  bind:open
  title={$t`Add Allomorph`}
  description={$t`Once added, it can only be changed or removed in FieldWorks Classic. That is also where you set in which environments it is used.`}
  submitLabel={$t`Add Allomorph`}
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
      <MultiWsInput bind:value={draft.form} {writingSystems} {notes} autofocus />
    </Editor.Field.Body>
  </Editor.Field.Root>
  {#if typeOptions.length > 1}
    <Editor.Field.Root class="gap-2">
      <Editor.Field.Title name={$t`Morph type`} />
      <Editor.Field.Body>
        <Select
          value={morphType && morphTypes.byKind(morphType)}
          options={typeOptions}
          labelSelector={(mt) => morphTypeLabel(mt, writingSystemService)}
          idSelector="id"
          onchange={(mt) => draft.morphType = mt?.kind} />
      </Editor.Field.Body>
    </Editor.Field.Root>
  {/if}
</AddObjectDialog>
