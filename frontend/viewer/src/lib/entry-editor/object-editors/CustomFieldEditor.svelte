<script lang="ts">
  import * as Editor from '$lib/components/editor';
  import {RichMultiWsInput} from '$lib/components/field-editors';
  import type {IRichMultiString, IRichString} from '$lib/dotnet-types';
  import {AppNotification} from '$lib/notifications/notifications';
  import {customFieldWritingSystems, unlistedWritingSystem, withText, type CustomField} from '$lib/views/custom-fields';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {asString, useCustomFieldService, useWritingSystemService} from '$project/data';
  import {onDestroy, untrack} from 'svelte';
  import {t} from 'svelte-i18n-lingui';

  interface Props {
    field: CustomField;
    /** The entry, sense or example */
    objectId: string;
    texts: IRichMultiString;
    readonly?: boolean;
    onchange?: () => void;
  }

  let {field, objectId, texts = $bindable(), readonly = false, onchange}: Props = $props();

  const customFieldService = useCustomFieldService();
  const writingSystemService = useWritingSystemService();
  const viewService = useViewService();

  // The inputs write into this copy, and only a finished edit goes into the object: which writing system
  // a text belongs to can depend on the text
  const draft = $derived.by(() => {
    const copy = $state({...texts});
    return copy;
  });

  let held: {objectId: string; ws: string} | undefined;
  const writingSystems = $derived.by(() => {
    const {analysis, vernacular} = writingSystemService;
    const heldWs = held?.objectId === objectId ? held.ws : undefined;
    const result = customFieldWritingSystems(field, texts, {analysis, vernacular}, viewService.currentView, heldWs);
    if (field.single && result.listed.length) held = {objectId, ws: result.listed[0].wsId};
    return result;
  });
  const unlisted = $derived(writingSystems.unlisted.map(unlistedWritingSystem));

  // What the user typed here since this object was shown, in case the field is deleted in FieldWorks meanwhile
  let typed: {objectId: string; texts: Record<string, string>} | undefined;

  function onTextChange(wsId: string, text: IRichString | undefined) {
    if (typed?.objectId !== objectId) typed = {objectId, texts: {}};
    typed.texts[wsId] = asString(text) ?? '';
    if (!fieldExists()) return; // see onDestroy
    texts = withText(field, texts, wsId, text);
    onchange?.();
  }

  const fieldId = untrack(() => field.fieldId);
  const fieldExists = () => !!customFieldService.find(fieldId);
  const label = $derived(field.label);
  let lastLabel = untrack(() => label);
  $effect(() => { lastLabel = label; });

  onDestroy(() => {
    if (fieldExists()) return;
    // The backend refuses texts of a deleted field, and with them every other change to the word
    texts = {};
    const lost = Object.values(typed?.texts ?? {}).filter(Boolean).join('\n');
    if (!lost) return;
    AppNotification.error($t`The field "${lastLabel}" was deleted in FieldWorks. What you typed in it can't be saved.`, lost, lost);
    onchange?.();
  });
</script>

<Editor.Field.Root fieldId={field.fieldId}>
  <!-- The project's own words, so not translated -->
  <Editor.Field.Title name={field.label} description={field.help} />
  <Editor.Field.Body subGrid>
    {#if writingSystems.listed.length}
      <RichMultiWsInput value={draft} {readonly} writingSystems={writingSystems.listed} onchange={onTextChange} />
    {/if}
    {#if unlisted.length}
      <RichMultiWsInput value={draft} readonly writingSystems={unlisted} />
      <p class="col-span-full text-sm text-muted-foreground">
        {$t`This text is in a writing system that the project doesn't list. It can be changed in FieldWorks.`}
      </p>
    {/if}
  </Editor.Field.Body>
</Editor.Field.Root>
