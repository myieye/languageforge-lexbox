<script lang="ts">
  import {Button} from '$lib/components/ui/button';
  import {IsMobile} from '$lib/hooks/is-mobile.svelte';
  import {cn} from '$lib/utils';
  import {altShortcut} from '$lib/utils/platform';
  import {tick, untrack} from 'svelte';
  import {t} from 'svelte-i18n-lingui';
  import {on} from 'svelte/events';
  import {MARK_BASE, textToInsert, toCapital} from './collect-letters';
  import {endComposition, insertTextAtCursor} from './insert-text';
  import {ALL_VERNACULAR, LETTERS_ATTRIBUTE, useSpecialLetters} from './special-letters-service.svelte';

  // Serves the fields of the dialog it is in, or else of its parent. Place it at the bottom, below what scrolls.
  let {class: className}: {class?: string} = $props();

  const service = useSpecialLetters();

  const PICKED = 'border-ring ring-[3px] ring-ring/50 ring-inset';

  let anchor = $state<HTMLElement>();
  let row = $state<HTMLElement>();
  let wsId = $state<string>();
  // In a dialog the row keeps its place while other fields have the focus, or the dialog would resize at every Tab.
  let keptWsId = $state<string>();
  let capital = $state(false);
  let lift = $state(0);
  /** The button that the arrow keys have reached. The field keeps the focus, and so its cursor. */
  let picked = $state<number>();
  let pickedLabel = $state('');
  let pointerIsDown = false;
  let inserting = false;
  let composing = false;
  let used = false;
  let textBefore = '';
  let lastFocused: Element | null = null;

  const visible = $derived(wsId !== undefined);
  const shownWsId = $derived(wsId ?? keptWsId);
  const letters = $derived(shownWsId !== undefined && service.shown ? service.lettersFor(shownWsId) : []);
  const hasCapitals = $derived(letters.some((letter) => toCapital(letter, shownWsId!) !== letter));

  const markNames = $derived<Record<string, string>>({
    '\u0300': $t`Grave accent`,
    '\u0301': $t`Acute accent`,
    '\u0302': $t`Circumflex`,
    '\u0303': $t`Tilde`,
    '\u0304': $t`Macron`,
    '\u0308': $t`Two dots above`,
    '\u030C': $t`Caron`,
    '\u0323': $t`Dot below`,
    '\u0327': $t`Cedilla`,
    '\u0328': $t`Ogonek`,
    '\u0331': $t`Line below`,
  });

  function wsOf(element: EventTarget | Element | null): string | undefined {
    if (!(element instanceof Element)) return undefined;
    return element.closest(`[${LETTERS_ATTRIBUTE}]`)?.getAttribute(LETTERS_ATTRIBUTE) ?? undefined;
  }

  const dialogOf = (element: Element | undefined) => element?.closest<HTMLElement>('[role="dialog"]');

  function update() {
    const host = dialogOf(anchor) ?? anchor?.parentElement;
    const focused = document.activeElement;
    // This can run late, when somebody is already choosing a letter with the arrow keys
    if (focused !== lastFocused) {
      service.hideIfNotNeeded();
      picked = undefined;
    }
    lastFocused = focused;
    let newWsId = host?.contains(focused) ? wsOf(focused) : undefined;
    // A search box has the focus from the start: wait until someone really uses it.
    if (newWsId === ALL_VERNACULAR && !used) newWsId = undefined;
    if (newWsId !== wsId) capital = false;
    if (dialogOf(anchor)) keptWsId = newWsId ?? wsId ?? keptWsId;
    wsId = newWsId;
    if (wsId !== undefined) void revealField();
  }

  $effect(() => {
    if (wsId !== undefined && service.shown) void service.load();
  });

  // The row must not go away between press and release: the page would move and the click miss its button.
  function updateAfterClick() {
    setTimeout(() => {
      if (!pointerIsDown) update();
    });
  }

  $effect(() => {
    const host = dialogOf(anchor) ?? anchor?.parentElement;
    if (!host) return;
    const cleanups = [
      ...(['pointerdown', 'keydown'] as const).map((type) =>
        on(host, type, () => {
          if (used) return;
          used = true;
          update();
        }),
      ),
      on(host, 'focusin', updateAfterClick),
      on(host, 'focusout', updateAfterClick),
      on(host, 'keydown', onKeydown, {capture: true}),
      on(
        document,
        'pointerdown',
        () => {
          pointerIsDown = true;
          picked = undefined;
        },
        {capture: true},
      ),
      ...(['pointerup', 'pointercancel'] as const).map((type) =>
        on(
          document,
          type,
          () => {
            pointerIsDown = false;
            updateAfterClick();
          },
          {capture: true},
        ),
      ),
      on(host, 'beforeinput', (event) => (textBefore = textOf(event.target)), {capture: true}),
      on(host, 'input', onInput),
      on(host, 'compositionstart', () => (composing = true)),
      on(host, 'compositionend', () => (composing = false)),
    ];
    untrack(update);
    return () => cleanups.forEach((cleanup) => cleanup());
  });

  function textOf(target: EventTarget | null): string {
    if (target instanceof HTMLInputElement) return target.value;
    return target instanceof Element ? (target.textContent ?? '') : '';
  }

  // The data of the event isn't enough: a phone keyboard repeats the whole word there, with letters from the row.
  function onInput(event: Event) {
    if (inserting || !(event instanceof InputEvent)) return;
    if (event.inputType !== 'insertText' && event.inputType !== 'insertCompositionText') return;
    if (wsOf(event.target) !== undefined) service.onTyped(textBefore, textOf(event.target));
  }

  function insert(letter: string) {
    inserting = true;
    if (composing) endComposition();
    insertTextAtCursor(textToInsert(letter));
    inserting = false;
    capital = false;
    picked = undefined;
    service.onButtonUsed();
  }

  function pick(index: number | undefined, buttons: HTMLButtonElement[] = []) {
    picked = index;
    const button = index === undefined ? undefined : buttons[index];
    pickedLabel = button?.getAttribute('aria-label') ?? '';
    button?.scrollIntoView({block: 'nearest', inline: 'nearest'});
  }

  // Like the suggestions of an input method: Alt+Down goes to the row, the arrows choose and Enter types the letter.
  function onKeydown(event: KeyboardEvent) {
    if (!row || !visible || event.isComposing) return;
    const buttons = [...row.querySelectorAll('button')];
    if (picked === undefined) {
      if (event.key !== 'ArrowDown' || !event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) return;
      pick(0, buttons);
    } else if (event.key === 'ArrowRight' || event.key === 'ArrowLeft') {
      const forward = (event.key === 'ArrowRight') === (getComputedStyle(row).direction === 'ltr');
      pick((picked + (forward ? 1 : -1) + buttons.length) % buttons.length, buttons);
    } else if (event.key === 'Home' || event.key === 'End') {
      pick(event.key === 'Home' ? 0 : buttons.length - 1, buttons);
    } else if (event.key === 'Enter' || event.key === ' ') {
      buttons[picked].click();
    } else if (event.key === 'Escape' || event.key === 'ArrowUp') {
      pick(undefined);
    } else {
      if (!['Shift', 'Control', 'Alt', 'Meta'].includes(event.key)) pick(undefined);
      return;
    }
    // The field and the dialog around it must not see this key
    event.preventDefault();
    event.stopPropagation();
  }

  // Where the phone keyboard covers the page instead of shrinking it (iPhone), the row moves up to stay above it.
  async function placeAboveKeyboard() {
    // A dialog that is still sliding in is below the window too, but not because of a keyboard
    await Promise.allSettled(dialogOf(anchor)?.getAnimations().map(({finished}) => finished) ?? []);
    const viewport = window.visualViewport;
    if (!row || !viewport) return;
    // The newest lift may not be on the screen yet
    const shownLift = new DOMMatrixReadOnly(getComputedStyle(row).transform).f;
    const bottom = row.getBoundingClientRect().bottom - shownLift;
    lift = Math.max(0, bottom - (viewport.offsetTop + viewport.height));
  }

  async function revealField() {
    await tick();
    const field = document.activeElement?.closest(`[${LETTERS_ATTRIBUTE}]`);
    if (!row || !field) return;
    const covered = field.getBoundingClientRect().bottom + 4 - row.getBoundingClientRect().top;
    if (covered <= 0) return;
    let scroller = field.parentElement;
    while (scroller && scroller.scrollHeight <= scroller.clientHeight) scroller = scroller.parentElement;
    scroller?.scrollBy({top: covered});
  }

  $effect(() => {
    if (!letters.length || !row || !visible) return;
    const onViewportChange = () => void placeAboveKeyboard().then(revealField);
    onViewportChange();
    const viewport = window.visualViewport;
    if (!viewport) return;
    const cleanups = [on(viewport, 'resize', onViewportChange), on(viewport, 'scroll', () => void placeAboveKeyboard())];
    return () => cleanups.forEach((cleanup) => cleanup());
  });
</script>

<div bind:this={anchor} class="contents">
  {#if letters.length}
    <!-- Not in the tab order: Tab goes from field to field, and pressing a button must not take the focus -->
    <div
      bind:this={row}
      role="toolbar"
      tabindex="-1"
      aria-label={$t`Special letters`}
      aria-keyshortcuts="Alt+ArrowDown"
      title={IsMobile.value ? undefined : $t`${altShortcut('↓')} to choose with the keyboard`}
      class={cn(
        'z-10 flex shrink-0 items-center gap-1 border-t bg-background py-1 max-md:px-1',
        !visible && 'invisible',
        className,
      )}
      style:transform={lift ? `translateY(-${lift}px)` : undefined}
      onmousedown={(event) => event.preventDefault()}
    >
      <div class="flex min-w-0 grow gap-1 overflow-x-auto md:flex-wrap">
        {#each letters as letter, i (letter)}
          {@const shown = capital ? toCapital(letter, shownWsId!) : letter}
          <Button
            variant="outline"
            tabindex={-1}
            class={cn('h-11 min-w-11 shrink-0 px-2 text-lg font-normal md:h-8 md:min-w-8', picked === i && PICKED)}
            aria-label={markNames[letter.replace(MARK_BASE, '')] ?? shown}
            onclick={() => insert(shown)}
          >
            <bdi>{shown}</bdi>
          </Button>
        {/each}
      </div>
      {#if hasCapitals}
        <Button
          variant={capital ? 'secondary' : 'ghost'}
          tabindex={-1}
          class={cn('size-11 shrink-0 md:size-8', picked === letters.length && PICKED)}
          icon="i-mdi-apple-keyboard-shift"
          aria-label={$t`Capital letter`}
          aria-pressed={capital}
          onclick={() => (capital = !capital)}
        />
      {/if}
      <Button
        variant="ghost"
        tabindex={-1}
        class={cn('size-11 shrink-0 md:size-8', picked === letters.length + Number(hasCapitals) && PICKED)}
        icon="i-mdi-close"
        aria-label={$t`Hide special letters`}
        onclick={() => service.setShown(false)}
      />
      <span class="sr-only" aria-live="polite">{pickedLabel}</span>
    </div>
  {/if}
</div>
