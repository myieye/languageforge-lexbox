<script lang="ts">
  import type {IAllomorph, IEntry, IMultiString, MorphTypeKind} from '$lib/dotnet-types';
  import * as Editor from '$lib/components/editor';
  import {MultiWsInput, type WsInputNote} from '$lib/components/field-editors';
  import {AppNotification} from '$lib/notifications/notifications';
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

  let id = '';
  /** An earlier try can have been added without an answer */
  let tried = false;
  let form = $state<IMultiString>({});
  let showNotes = $state(false);

  watch(() => open, () => {
    if (!open) return;
    id = randomId();
    tried = false;
    form = {};
    showNotes = false;
  });

  const writingSystems = $derived(writingSystemService.viewVernacularNoAudio(viewService.currentView));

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
    if (checks.some(problemWith)) return [$t`Check the form.`];
    // An earlier try that was added without an answer isn't the same form twice
    const sameType = alternateForms.filter(allomorph => allomorph.id !== id && allomorph.morphType === morphType).map(allomorph => allomorph.form);
    if ([entry.lexemeForm, ...sameType].some(other => isSameForm(other, stored))) return [$t`The entry already has this form.`];
    return [];
  }

  async function submit() {
    const [entryId, newId, text] = [entry.id, id, $state.snapshot(stored)];
    await saveHandler.handleSave(async () => {
      const earlier = tried && (await api.getAllomorphs(entryId)).find(allomorph => allomorph.id === newId);
      if (earlier) {
        onadded(newId);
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
        await api.addAllomorph(entryId, newId, text, morphType);
      } catch (error) {
        const allomorphs = await api.getAllomorphs(entryId).catch(() => []);
        if (allomorphs.some(allomorph => allomorph.id === newId)) {
          onadded(newId);
          open = false;
        }
        throw error;
      }
      onadded(newId);
    });
  }

  function display(form: IMultiString): string {
    return writingSystemService.vernacularNoAudio.map(({wsId}) => morphTypes.decorate(form[wsId], morphType)).filter(Boolean).join(', ');
  }
</script>

<AddObjectDialog
  bind:open
  title={$t`Add Allomorph`}
  description={$t`Once added, it can only be changed or removed in FieldWorks Classic. That is also where you set where it is used. Until then, the FieldWorks parser may use it anywhere in a word.`}
  submitLabel={$t`Add Allomorph`}
  {validate}
  onsubmit={submit}>
  <Editor.Field.Root class="gap-2">
    <Editor.Field.Title name={$t`Allomorph`} />
    <Editor.Field.Body subGrid>
      <MultiWsInput bind:value={form} {writingSystems} {notes} autofocus />
    </Editor.Field.Body>
  </Editor.Field.Root>
</AddObjectDialog>
