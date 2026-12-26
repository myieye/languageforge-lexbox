<script lang="ts">
  import {Select} from '$lib/components/field-editors';
  import type {IPartOfSpeech} from '$lib/dotnet-types';
  import {usePartsOfSpeech} from '$project/data';
  import {t} from 'svelte-i18n-lingui';
  import PartsOfSpeechDialog from './PartsOfSpeechDialog.svelte';

  interface Props {
    value?: IPartOfSpeech;
    readonly?: boolean;
    onchange?: () => void;
  }

  let {value = $bindable(), readonly = false, onchange}: Props = $props();

  const partsOfSpeech = usePartsOfSpeech();
  let dialogOpen = $state(false);
  let typed = $state('');

  function pick(pos: IPartOfSpeech) {
    if (pos.id === value?.id) return;
    value = pos;
    onchange?.();
  }
</script>

<Select
  bind:value
  onchange={() => onchange?.()}
  options={partsOfSpeech.current}
  labelSelector={(pos) => partsOfSpeech.getCurrentLabel(pos)}
  clearable="row"
  idSelector="id"
  {readonly}
  action={partsOfSpeech.canManage
    ? {
        label: $t`Add or rename...`,
        icon: 'i-mdi-plus',
        onSelect: (filter) => {
          typed = filter;
          dialogOpen = true;
        },
      }
    : undefined}
/>
{#if !readonly && partsOfSpeech.canManage}
  <PartsOfSpeechDialog bind:open={dialogOpen} {typed} onpick={pick} />
{/if}
