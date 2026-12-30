<script lang="ts">
  import {Button} from '$lib/components/ui/button';
  import {cn} from '$lib/utils';
  import {tick} from 'svelte';
  import {t} from 'svelte-i18n-lingui';
  import {on} from 'svelte/events';
  import {MARK_BASE, textToInsert, toCapital} from './collect-letters';
  import {insertTextAtCursor} from './insert-text';
  import {ALL_VERNACULAR, LETTERS_ATTRIBUTE, useSpecialLetters} from './special-letters-service.svelte';

  // Serves the fields in the element it is placed in. Place it at the bottom, below what scrolls.
  let {class: className}: {class?: string} = $props();

  const service = useSpecialLetters();

  let anchor = $state<HTMLElement>();
  let row = $state<HTMLElement>();
  let wsId = $state<string>();
  let capital = $state(false);
  let lift = $state(0);
  let pointerIsDown = false;
  let inserting = false;
  let used = false;

  const letters = $derived(wsId !== undefined && service.shown ? service.lettersFor(wsId) : []);
  const hasCapitals = $derived(letters.some((letter) => toCapital(letter, wsId!) !== letter));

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

  function update() {
    const focused = document.activeElement;
    let newWsId = anchor?.parentElement?.contains(focused) ? wsOf(focused) : undefined;
    // The search box has the focus from the start: wait until someone really uses it.
    if (newWsId === ALL_VERNACULAR && !used) newWsId = undefined;
    if (newWsId !== wsId) capital = false;
    wsId = newWsId;
    if (wsId !== undefined) void service.load();
  }

  // The row must not go away between press and release: the page would move and the click miss its button.
  function updateAfterClick() {
    setTimeout(() => {
      if (!pointerIsDown) update();
    });
  }

  $effect(() => {
    const host = anchor?.parentElement;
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
      on(document, 'pointerdown', () => (pointerIsDown = true), {capture: true}),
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
      on(host, 'input', onInput),
    ];
    update();
    return () => cleanups.forEach((cleanup) => cleanup());
  });

  function onInput(event: Event) {
    if (inserting || !(event instanceof InputEvent) || !event.data) return;
    if (event.inputType !== 'insertText' && event.inputType !== 'insertCompositionText') return;
    const typedIn = wsOf(event.target);
    if (typedIn !== undefined) service.onTyped(typedIn, event.data);
  }

  function insert(letter: string) {
    inserting = true;
    insertTextAtCursor(textToInsert(letter));
    inserting = false;
    capital = false;
  }

  // Where the phone keyboard covers the page instead of shrinking it (iPhone), the row moves up to stay above it.
  function placeAboveKeyboard() {
    const viewport = window.visualViewport;
    if (!row || !viewport) return;
    const bottom = row.getBoundingClientRect().bottom + lift;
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
    if (!letters.length || !row) return;
    placeAboveKeyboard();
    void revealField();
    const viewport = window.visualViewport;
    if (!viewport) return;
    const onViewportChange = () => {
      placeAboveKeyboard();
      void revealField();
    };
    const cleanups = [on(viewport, 'resize', onViewportChange), on(viewport, 'scroll', placeAboveKeyboard)];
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
      class={cn('z-10 flex shrink-0 items-center gap-1 border-t bg-background py-1 max-md:px-1', className)}
      style:transform={lift ? `translateY(-${lift}px)` : undefined}
      onmousedown={(event) => event.preventDefault()}
    >
      <div class="flex min-w-0 grow gap-1 overflow-x-auto md:flex-wrap">
        {#each letters as letter (letter)}
          {@const shown = capital ? toCapital(letter, wsId!) : letter}
          <Button
            variant="outline"
            tabindex={-1}
            class="h-11 min-w-11 shrink-0 px-2 text-lg font-normal md:h-8 md:min-w-8"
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
          class="size-11 shrink-0 md:size-8"
          icon="i-mdi-apple-keyboard-shift"
          aria-label={$t`Capital letter`}
          aria-pressed={capital}
          onclick={() => (capital = !capital)}
        />
      {/if}
      <Button
        variant="ghost"
        tabindex={-1}
        class="size-11 shrink-0 md:size-8"
        icon="i-mdi-close"
        aria-label={$t`Hide special letters`}
        onclick={() => service.setShown(false)}
      />
    </div>
  {/if}
</div>
