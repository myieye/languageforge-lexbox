<script lang="ts" module>
  import {Fragment, Slice, type Node} from 'prosemirror-model';
  import {cn} from '$lib/utils';
  import {textSchema} from './editor-schema';

  //matching the character used in FieldWorks
  //https://unicode-explorer.com/c/2028
  export const lineSeparator = '\u2028';
  const newLine = '\n';
</script>

<script lang="ts">
  import type {IRichString} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IRichString';
  import {Label} from '$lib/components/ui/label';
  import {EditorView} from 'prosemirror-view';
  import {AllSelection, EditorState, Selection, TextSelection, type Transaction} from 'prosemirror-state';
  import {keymap} from 'prosemirror-keymap';
  import {baseKeymap} from 'prosemirror-commands';
  import {closeHistory, undo, redo, history, isHistoryTransaction} from 'prosemirror-history';
  import {onDestroy, onMount, untrack} from 'svelte';
  import {watch} from 'runed';
  import type {HTMLAttributes} from 'svelte/elements';
  import {IsUsingKeyboard} from 'bits-ui';
  import type {IRichSpan} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IRichSpan';
  import {on} from 'svelte/events';
  import {same} from '$lib/entry-editor/merge-edit';
  import {IsMobile} from '$lib/hooks/is-mobile.svelte';
  import {isGivingFocusBack} from '$lib/utils/keep-focus';
  import {findNextTabbable} from '$lib/utils/tabbable';
  import {inputVariants} from '../ui/input/input.svelte';
  import {INSERT_TEXT_EVENT} from '$lib/special-letters/insert-text';

  let {
    value = $bindable(),
    id,
    normalWs = undefined,
    'aria-labelledby': ariaLabelledby,
    'aria-label': ariaLabel,
    title,
    label,
    autocapitalize = 'off',
    autocorrect,
    readonly = false,
    onchange = () => {},
    autofocus,
    class: className,
    enterkeyhint = 'next',
    dir = 'auto',
    ...rest
  }: {
    value: IRichString | undefined;
    /**
     * when set, we will underline text not in this writing system, and mark the text as being in it
     */
    normalWs?: string;
    label?: string;
    readonly?: boolean;
    onchange?: (value: IRichString) => void;
  } & HTMLAttributes<HTMLDivElement> = $props();

  let elementRef: HTMLElement | null = $state(null);
  let dirty = false;
  let editor: EditorView | null = null;

  const isUsingKeyboard = new IsUsingKeyboard();
  // isUsingKeyboard.current isn't entirely reliable on mobile due to virtual keyboards
  let pointerDown = false;
  let isTouch = false;
  let lastMouseDown = 0;

  onMount(() => {
    // docs https://prosemirror.net/docs/
    editor = new EditorView(elementRef, {
      state: newState(),
      dispatchTransaction: (transaction) => {
        if (!editor) return;
        // the next undo or redo only fits the exact doc that this one leads to
        if (transaction.docChanged && !editor.composing && !isHistoryTransaction(transaction)) {
          removeEmptiedSpans(transaction);
          addMissingBr(transaction);
        }
        const newState = editor.state.apply(transaction);
        if (!newState.doc.eq(editor.state.doc)) {
          //todo, eventually we might want to let the user edit span props, not sure if node attributes or marks are the correct way to handle that
          //I suspect marks is the right way though.
          value = {spans: newState.doc.children.map((child) => richSpanFromNode(child)).filter((s) => s.text)};
          dirty = true;
        }
        editor.updateState(newState);
      },
      attributes: {
        class: inputVariants({
          class: 'min-h-10 h-auto pb-1.5',
          visibleFocus: 'on',
        }),
        // todo: the distribution of props between the editor and the elementRef is not good
        // there should probably be a wrapper component that provides the elementRef to this one
        ...(id ? {id} : {}),
        ...(normalWs ? {lang: normalWs} : {}),
        ...(ariaLabelledby ? {'aria-labelledby': ariaLabelledby} : {}),
        ...(ariaLabel ? {'aria-label': ariaLabel} : {}),
        ...(title ? {title} : {}),
        role: 'textbox',
        ...(dir ? {dir} : {}),
        ...(autocapitalize ? {autocapitalize} : {}),
        ...(autocorrect ? {autocorrect} : {}),
        spellcheck: 'false',
        ...(enterkeyhint ? {enterkeyhint} : {}),
      },
      editable() {
        return !readonly;
      },
      handleTextInput(view, _from, _to, text) {
        const {doc, tr} = view.state;
        if (view.composing || !isEmptied(doc)) return false;
        tr.replaceWith(0, doc.content.size, textSchema.node('span', {}, textSchema.text(text)));
        view.dispatch(tr.setSelection(TextSelection.create(tr.doc, 1 + text.length)));
        return true;
      },
      handlePaste(view, event, slice) {
        const lines = textSlice(event.clipboardData, slice);
        if (!lines) return true; // e.g. a picture
        if (view.state.doc.content.size === 0) {
          // if the field is cleared, the resulting selection breaks paste (on older devices at least)
          selectAll(view);
        }
        const tr = view.state.tr.replaceSelection(lines);
        view.dispatch(tr.scrollIntoView().setMeta('paste', true).setMeta('uiEvent', 'paste'));
        return true;
      },
      handleDrop(view, event, slice, moved) {
        const position = view.posAtCoords({left: event.clientX, top: event.clientY});
        const lines = textSlice(event.dataTransfer, slice);
        if (moved || !position || !lines) return false; // ProseMirror moves text within the field
        const {tr} = view.state;
        tr.setSelection(TextSelection.near(tr.doc.resolve(position.pos))).replaceSelection(lines);
        view.focus();
        view.dispatch(tr.setMeta('uiEvent', 'drop'));
        return true;
      },
      handleDOMEvents: {
        pointerdown(_view, event) {
          isTouch = event.pointerType === 'touch';
          pointerDown = true;
          setTimeout(() => (pointerDown = false), 100); // yes, apparently we need a decently high timeout value
        },
        mousedown: onMouseDown,
        focus(editor) {
          if (!isGivingFocusBack()) onfocus(editor, !pointerDown);
        },
        // Removing the focused editor from the DOM fires blur synchronously (in Chromium), inside the
        // {#if}/{#each} update that removed it. Svelte forbids writing state there unless untracked.
        blur: (view) => untrack(() => onblur(view)),
        compositionstart: (view) => putCaretInSpan(view),
        [INSERT_TEXT_EVENT](view: EditorView, event: Event) {
          view.dispatch(view.state.tr.insertText((event as CustomEvent<string>).detail).scrollIntoView());
          event.preventDefault();
        },
        keydown(_view, event) {
          if (event.key === 'Enter') {
            onEnterKey();
          }
        },
      },
    });
    editor.dom.setAttribute('tabindex', '0');

    const relatedLabel =
      elementRef?.closest('label') ?? (id ? document.querySelector<HTMLLabelElement>(`label[for="${id}"]`) : undefined);
    if (relatedLabel) return on(relatedLabel, 'click', onFocusTargetClick);
  });

  /**
   * ProseMirror counts clicks itself: it waits 500 ms for the next one, whatever the system is set to, and the
   * fourth starts over, so it would take the selection away. Three also only select a single span.
   */
  function onMouseDown(view: EditorView, event: MouseEvent): boolean {
    const isSlow = event.timeStamp - lastMouseDown >= 500;
    lastMouseDown = event.timeStamp;
    if (isTouch || event.button !== 0 || event.shiftKey || event.detail < 2) return false;
    if (event.detail === 2) return isSlow; // then the browser selects the word
    if (readonly) return true; // the browser selects the text
    view.focus();
    selectAll(view);
    event.preventDefault();
    return true;
  }

  let prevSelection: Selection | undefined;
  function onfocus(editor: EditorView, viaKeyboard: boolean) {
    const usingKeyboard = isUsingKeyboard.current || (IsMobile.value && viaKeyboard);
    if (usingKeyboard) {
      // tabbed in
      if (IsMobile.value) {
        if (prevSelection) {
          // We can land here when the field gets cleared for some reason.
          // In that case fromJSON doesn't like the prevSelection (on older devices at least)
          if (editor.state.doc.content.size) {
            try {
              const prevSelectionForCurrentDoc = Selection.fromJSON(editor.state.doc, prevSelection.toJSON());
              setSelection(prevSelectionForCurrentDoc);
            } catch {
              console.warn('Could not restore previous selection', prevSelection.toJSON(), editor.state.doc);
            }
          }
          prevSelection = undefined;
        } else {
          setSelection(Selection.atEnd(editor.state.doc));
        }
      } else {
        selectAll(editor);
      }
    }
  }

  function onblur(editor: EditorView) {
    if (dirty && value) {
      onchange(value);
      dirty = false;
    }
    prevSelection = editor.state.selection;
    clearSelection(editor);
  }

  watch(
    () => readonly,
    () => {
      // Triggers a refresh immediately rather than when the user next interacts with the editor
      editor?.setProps({});
    },
  );

  onDestroy(() => {
    editor?.destroy();
    editor = null;
  });

  $effect(() => {
    if (editor && canKeepDoc(editor, valueToDoc())) return;
    if (!editor) return;
    const newDoc = valueToDoc();
    if (newDoc.eq(editor.state.doc)) return;
    // Replacing the same text while it is being typed would move the caret and break a composition (e.g. Korean)
    if (editor.hasFocus() && isShown(newDoc, editor.state.doc)) return;
    editor.updateState(newState(newDoc));
    if (prevSelection) prevSelection = editor.state.selection;
  });

  function canKeepDoc({composing, state: {doc}}: EditorView, newDoc: Node): boolean {
    // Rendering the span again would interrupt the composition
    return (composing && newDoc.textContent === doc.textContent) || showsSameText(doc, newDoc);
  }

  /**
   * Typing can leave out the final <br> or leave an empty span behind, and saving fills in the writing system
   * and decomposes the text. None of that needs a new state, which would drop the undo history.
   */
  function showsSameText(doc: Node, newDoc: Node): boolean {
    return !lacksBr(doc) && asSaved(doc).eq(asSaved(newDoc));
  }

  /** A line break at the end only shows if a <br> follows. */
  function lacksBr(doc: Node): boolean {
    return doc.textContent.endsWith(newLine) && !isBr(doc.lastChild?.lastChild ?? null);
  }

  /** As part of the edit itself, so that undoing it takes the <br> away again. */
  function addMissingBr(tr: Transaction): void {
    if (!lacksBr(tr.doc)) return;
    const textEnd = tr.doc.content.size - 1;
    const caret = Math.min(tr.selection.from, textEnd);
    // inserting moves the caret behind the <br>, where text can't go
    tr.insert(textEnd, textSchema.node('br')).setSelection(TextSelection.create(tr.doc, caret));
  }

  /** Otherwise the next text typed would take over the writing system and style of the deleted one. */
  function removeEmptiedSpans(tr: Transaction): void {
    if (isEmptied(tr.doc)) tr.delete(0, tr.doc.content.size);
  }

  /** Without text, but with the writing system or style of a deleted one. A composition leaves it like that. */
  function isEmptied(doc: Node): boolean {
    const hasProps = doc.children.some((span) => Object.keys(span.attrs.richSpan as IRichSpan).length > 0);
    return hasProps && !doc.textContent;
  }

  function asSaved(doc: Node): Node {
    const spans = doc.children.map(richSpanFromNode);
    return spansToDoc(spans.map((s) => ({...s, ws: s.ws ?? normalWs, text: s.text.normalize('NFD')})));
  }

  /**
   * ProseMirror wraps text typed outside a span, or after its <br>, in a new one. That replaces the text node
   * being composed, so the browser starts the composition over and its text ends up in the field twice.
   * The same happens when the text replaces a selection from the start of a span into another one.
   */
  function putCaretInSpan(view: EditorView): void {
    const {doc, selection, tr} = view.state;
    const {$from: from, $to: to} = selection;
    const replacesWholeSpan = from.parentOffset === 0 && !from.sameParent(to);
    if (from.depth > 0 && !replacesWholeSpan && !isBr(from.nodeBefore) && doc.textContent) return;

    if (!selection.empty) {
      tr.deleteSelection();
      // the first span stays behind when all of its text goes
      const caret = tr.selection.$from;
      if (caret.depth > 0 && !caret.parent.textContent) tr.delete(caret.before(), caret.after());
    }

    if (!tr.doc.textContent) {
      tr.replaceWith(0, tr.doc.content.size, emptySpan());
      tr.setSelection(TextSelection.create(tr.doc, 1));
    } else if (tr.selection.$from.depth === 0) {
      const {pos, nodeBefore} = tr.selection.$from;
      const caret = nodeBefore ? pos - 1 - (nodeBefore.lastChild?.isText ? 0 : 1) : pos + 1;
      tr.setSelection(TextSelection.create(tr.doc, caret));
    } else if (isBr(tr.selection.$from.nodeBefore)) {
      tr.setSelection(TextSelection.create(tr.doc, tr.selection.from - 1));
    }

    if (selection.empty && !isEmptied(doc)) {
      view.updateState(view.state.apply(tr.setMeta('addToHistory', false)));
      return;
    }
    // The history only adds the composed text to the same undo step if it goes where the last step made its change,
    // so this is a single step that covers the whole field
    const replaceAll = view.state.tr.replaceWith(0, doc.content.size, tr.doc.content);
    const withCaret = replaceAll.setSelection(TextSelection.create(replaceAll.doc, tr.selection.from));
    // Covering the whole field, it would otherwise join the undo step of an edit made elsewhere just before
    view.dispatch(closeHistory(withCaret));
  }

  function isBr(node: Node | null): boolean {
    return node?.type === textSchema.nodes.br;
  }

  // Browsers only keep the caret in an empty span if it has a <br>
  function emptySpan(): Node {
    return textSchema.node('span', {}, [textSchema.node('br')]);
  }

  /** Apart from what the backend changes when it saves: the text's encoding and a writing system for new text. */
  function isShown(newDoc: Node, shownDoc: Node): boolean {
    return (
      newDoc.childCount === shownDoc.childCount &&
      newDoc.children.every((node, i) => {
        const span = richSpanFromNode(node);
        const shown = richSpanFromNode(shownDoc.child(i));
        return same(span, {...shown, ws: shown.ws ?? span.ws});
      })
    );
  }

  function newState(doc: Node = valueToDoc()): EditorState {
    return EditorState.create({
      schema: textSchema,
      doc,
      //don't move the cursor on state updates if we can avoid it
      selection: editor ? selectionFor(doc, editor.state.selection) : undefined,
      plugins: [
        history(),
        keymap({
          'Mod-z': undo,
          'Mod-y': redo,
          // always handled: with nothing to redo and Caps Lock on, the keymap would go on to Mod-z
          'Mod-Shift-z': (state, dispatch) => redo(state, dispatch) || true,
          // eslint-disable-next-line @typescript-eslint/naming-convention
          Enter: () => {
            // This handler is not triggered reliably on mobile, so we're using handleDOMEvents.keydown instead
            // if (IsMobile.value) onEnterKey();

            // and we never want to do anything on desktop
            // (partially because it causes range errors - on mobile too)
            return true;
          },
          'Shift-Enter': (state, dispatch) => {
            // If the field becomes empty, Siht+Enter results in a RangeError (seen in Chrome)
            // And there's no reason to add a new line to an empty field
            if (!state.doc.textContent) return true;
            if (dispatch) dispatch(state.tr.insertText(newLine));
            return true;
          },
          // eslint-disable-next-line @typescript-eslint/naming-convention
          Backspace: (state) => {
            // If the field is empty, backspace results in an error (on older devices at least)
            return !state.doc.textContent;
          },
          // eslint-disable-next-line @typescript-eslint/naming-convention
          Delete: (state) => {
            // If the field becomes empty, delete results in a RangeError (seen in Chrome)
            return !state.doc.textContent;
          },
        }),
        keymap(baseKeymap),
      ],
    });
  }

  // A selection belongs to the doc it was made in: one past the end of a shorter doc
  // throws a RangeError on the next transaction that maps it.
  function selectionFor(doc: Node, selection: Selection): Selection {
    if (selection instanceof AllSelection) return new AllSelection(doc);
    const end = doc.content.size;
    return TextSelection.between(
      doc.resolve(Math.min(selection.anchor, end)),
      doc.resolve(Math.min(selection.head, end)),
    );
  }

  function onEnterKey(): void {
    if (IsMobile.value && enterkeyhint === 'next' && editor?.dom) {
      // mimic <input> 'next' behaviour
      const nextTabbable = findNextTabbable(editor.dom);
      nextTabbable?.focus();
    } else {
      //mimic submit
      if (editor?.dom) {
        const form = editor.dom.closest('form');
        if (form) {
          form.requestSubmit();
        }
      }
    }
  }

  function valueToDoc(): Node {
    return spansToDoc(value?.spans ?? []);
  }

  function spansToDoc(spans: IRichSpan[]): Node {
    return textSchema.node(
      'doc',
      {},
      spans.filter((s) => s.text).map((s, i, all) => richSpanToNode(s, i === all.length - 1)),
    );
  }

  function richSpanToNode(s: IRichSpan, isLast: boolean): Node {
    //we must pull text out of what is stored on the node attrs
    //ProseMirror will keep the text up to date itself, if we store it on the richSpan attr then it will become out of date
    let {text, ...rest} = s;
    //if the ws doesn't match expected, or there's more than just the ws key in props
    const isCustomized = (!!s.ws && !!normalWs && normalWs !== s.ws) || Object.keys(rest).length > 1;
    return textSchema.node('span', {richSpan: rest, className: cn(isCustomized && 'customized')}, [
      textSchema.text(replaceLineSeparatorWithNewLine(text)),
      // a <br> seems to be the only thing that will cause a trailing \n to be rendered
      // this is what Prose-Mirror does if inline: false, which we can't use
      ...(isLast ? [textSchema.node('br')] : []),
    ]);
  }

  function richSpanFromNode(node: Node): IRichSpan {
    return {...(node.attrs.richSpan as IRichSpan), text: replaceNewLineWithLineSeparator(node.textContent)};
  }

  /**
   * Pasted or dropped content as text of a single span. No formatting is kept, and only the plain text says
   * where its lines end: ProseMirror joins the blocks of HTML, because the schema has none.
   */
  function textSlice(data: DataTransfer | null, {content}: Slice): Slice | undefined {
    const html = data?.getData('text/html') ?? '';
    let text = (data?.getData('text/plain') || content.textBetween(0, content.size)).replace(/\r\n?/g, newLine);
    // other programs end the last line or spreadsheet row too. Text of an editor like this one has only its own breaks
    if (!html.includes('data-pm-slice')) text = text.replace(/\n+$/, '');
    // spreadsheets put quotes around a cell with several lines. In other tables quotes belong to the text.
    // They name themselves in one of these tags; a table can also just mention one or link to it
    if (/<(html|meta|google-sheets)[^<>]*(office:excel|LibreOffice|-html-origin)/.test(html)) {
      text = text.replace(/(?<=^|[\t\n])"((?:[^"]|"")*)"(?=[\t\n]|$)/g, (quoted, cell: string) =>
        cell.includes(newLine) ? cell.replaceAll('""', '"') : quoted,
      );
    }
    text = text
      // Word uses \v for a line break within a paragraph and \f for a page break
      .replace(/[\v\f\u2028\u2029]/g, newLine)
      // between spreadsheet cells. FieldWorks doesn't let tabs into these fields either
      .replaceAll('\t', ' ')
      // FieldWorks can't save other control characters: it drops them, so every sync would find a difference
      // eslint-disable-next-line no-control-regex
      .replace(/[\0-\x08\x0e-\x1f\ufffe\uffff]/g, '');
    if (!text) return;
    // open on both sides, so that it joins the span it lands in
    return new Slice(Fragment.from(textSchema.node('span', {}, textSchema.text(text))), 1, 1);
  }

  function selectAll(editor: EditorView) {
    setSelection(new AllSelection(editor.state.doc));

    if (!readonly) return; // happens automatically if not readonly

    const selection = window.getSelection();
    if (!selection) return;
    const range = document.createRange();
    range.selectNodeContents(editor.dom);
    selection.removeAllRanges();
    selection.addRange(range);
  }

  function clearSelection(editor: EditorView) {
    const selection = window.getSelection();
    //only remove range when selection is this component, otherwise this will remove the selection from something else
    //this results in the cursor going to the start of the element
    if (selection && editor.dom.contains(selection.anchorNode) && editor.dom.contains(selection.focusNode)) {
      selection.removeAllRanges();
    }
  }

  function setSelection(selection: Selection): void {
    if (!editor) return;
    editor.dispatch(editor.state.tr.setSelection(selection));
    setTimeout(() => {
      if (!editor) return;
      if (editor.state.selection.eq(selection) || selection.$anchor.doc !== editor.state.doc) return;
      // when tabbing back and forth between 2 rich text editors, the previous setSelection is not sufficient 🤷
      // (It doesn't have anything to do with the clearSelection() below)
      // The first call is kept, because it avoid a visible delay when possible
      editor.dispatch(editor.state.tr.setSelection(selection));
    }, 1); // 0 is not enough on Firefox
  }

  //lcm expects line separators, but html does not render them, so we replace them with \n
  function replaceNewLineWithLineSeparator(text: string) {
    return text.replaceAll(newLine, lineSeparator);
  }
  function replaceLineSeparatorWithNewLine(text: string) {
    return text.replaceAll(lineSeparator, newLine);
  }

  function onFocusTargetClick(event: MouseEvent) {
    if (!editor || !event.target) return;
    if (event.target === editor.dom || (event.target instanceof globalThis.Node && editor.dom.contains(event.target)))
      return; // the editor will handle focus itself
    editor?.focus();
    // Minorly dissatisfying is that when you click on the padding to the right of prose-mirror,
    // the caret is not intelligently placed at the end of the text (and on the correct line if multi-line)
    // Everything else seems good
  }
</script>

{#if label}
  <div class={className} {dir} {...rest}>
    <Label>{label}</Label>
    <div bind:this={elementRef} data-ws={normalWs}></div>
  </div>
{:else}
  <div bind:this={elementRef} data-ws={normalWs} class={className} {dir} {...rest}></div>
{/if}

<style global>
  .ProseMirror {
    display: block !important; /*prevent display from being overridden by .flex in the inputVariant class */
    align-content: center;
    flex-grow: 1;
    outline: none;
    cursor: text;

    &[contenteditable='false'] {
      cursor: default;
    }

    white-space: pre-wrap;

    :global(.customized) {
      text-decoration: underline;
    }

    :global(.customized ~ .customized) {
      margin-left: 2px;
    }

    &::before {
      /* Ensure baseline-alignment even works when empty */
      content: '\200B';
    }
  }
</style>
