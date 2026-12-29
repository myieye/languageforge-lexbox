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
    texts: IRichMultiString;
    readonly?: boolean;
    onchange?: (texts: IRichMultiString) => void;
  }

  const {field, texts, readonly = false, onchange}: Props = $props();

  const customFieldService = useCustomFieldService();
  const writingSystemService = useWritingSystemService();
  const viewService = useViewService();

  // Unfinished edits by writing system. They stay out of the entry, because where a text belongs can depend on
  // the text, and here they survive whatever a sync does to the entry meanwhile.
  const typing = $state<Record<string, IRichString | undefined>>({});
  const draft = new Proxy<IRichMultiString>({}, {
    get: (_, wsId: string) => (wsId in typing ? typing[wsId] : texts[wsId]),
    set: (_, wsId: string, text: IRichString) => {
      typing[wsId] = text;
      return true;
    },
    deleteProperty: (_, wsId: string) => {
      typing[wsId] = undefined;
      return true;
    },
  });

  /** Where a single text was before the user cleared it, or is being typed */
  let singleTextWs: string | undefined;
  const writingSystems = $derived.by(() => {
    const {analysis, vernacular} = writingSystemService;
    const [typingIn] = Object.keys(typing);
    const shownTexts = field.single && typingIn ? {} : texts;
    const result = customFieldWritingSystems(field, shownTexts, {analysis, vernacular}, viewService.currentView, typingIn ?? singleTextWs);
    singleTextWs = result.listed[0]?.wsId;
    return result;
  });
  const unlisted = $derived(writingSystems.unlisted.map(unlistedWritingSystem));

  const {fieldId} = untrack(() => field);
  let lastLabel = '';
  $effect(() => { lastLabel = field.label; });
  // What the user typed here, in case the field is deleted in FieldWorks
  const typed: Record<string, string> = {};

  function onTextChange(wsId: string, text: IRichString | undefined) {
    typed[wsId] = asString(text) ?? '';
    delete typing[wsId];
    if (customFieldService.exists(fieldId)) onchange?.(withText(field, texts, wsId, text));
  }

  onDestroy(() => {
    if (customFieldService.exists(fieldId)) return;
    for (const [wsId, text] of Object.entries(typing)) typed[wsId] = asString(text) ?? '';
    const lost = Object.values(typed).filter(Boolean).join('\n');
    if (!lost) return;
    // The backend refuses texts of a deleted field, and with them every other change to the word
    onchange?.({});
    AppNotification.error($t`The field "${lastLabel}" was deleted in FieldWorks. What you typed in it can't be saved.`, lost, lost);
  });
</script>

<Editor.Field.Root fieldId={field.fieldId}>
  <!-- The project's own words, so not translated -->
  <Editor.Field.Title name={field.label} description={field.help} />
  <Editor.Field.Body subGrid>
    {#if writingSystems.listed.length}
      <RichMultiWsInput bind:value={() => draft, () => {}} {readonly} writingSystems={writingSystems.listed} onchange={onTextChange} />
    {/if}
    {#if unlisted.length}
      <RichMultiWsInput bind:value={() => draft, () => {}} readonly writingSystems={unlisted} />
      <p class="col-span-full text-sm text-muted-foreground">
        {$t`This text is in a writing system that the project doesn't list. It can be changed in FieldWorks.`}
      </p>
    {/if}
  </Editor.Field.Body>
</Editor.Field.Root>
