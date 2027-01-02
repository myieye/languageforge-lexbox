<script lang="ts">
  import {onMount} from 'svelte';
  import {useSubjectContext} from '$lib/entry-editor/object-editors/subject-context';
  import {tryUseFieldBody} from '../editor/field/field-root.svelte';
  import OtherText from './other-text.svelte';
  import {replacedTextFields} from './replaced-text-fields';
  import type {StompGuard} from './stomp-guard.svelte';

  const {guard, wsId}: {guard: Pick<StompGuard<unknown>, 'replacedText' | 'showReplaced'>; wsId: string | undefined} =
    $props();
  const text = $derived(guard.replacedText);

  let element: HTMLElement;
  const subject = useSubjectContext();
  const field = tryUseFieldBody();
  const fields = replacedTextFields.getOr(undefined);
  onMount(() =>
    fields?.add({
      isFor: (replaced) =>
        replaced.subjectId === subject?.current?.id &&
        replaced.fieldId === field?.fieldId &&
        (!replaced.wsId || replaced.wsId === wsId),
      // The view can hide the field, and the word before stays there, inert, until the next one is loaded
      show: ({own, text}) =>
        element.parentElement?.getClientRects().length && !element.closest('[inert]')
          ? guard.showReplaced(own, text)
          : undefined,
      isShown: ({text}) => guard.replacedText === text,
    }),
  );
</script>

<!-- Always there, because many screen readers don't announce a status that is added with its text -->
<div role="status" class="contents" bind:this={element}>
  <OtherText {text} class="line-clamp-4" />
</div>
