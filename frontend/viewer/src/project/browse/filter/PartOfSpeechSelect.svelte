<script lang="ts">
  import {usePartsOfSpeech} from '$project/data';
  import type {IPartOfSpeech} from '$lib/dotnet-types';
  import {Select} from '$lib/components/field-editors';
  import { t } from 'svelte-i18n-lingui';
  import {pt} from '$lib/views/view-text';
  import {useViewService} from '$lib/views/view-service.svelte';

  let {value = $bindable()}: { value?: IPartOfSpeech } = $props();

  const partsOfSpeech = usePartsOfSpeech();
  const viewService = useViewService();
</script>

<Select
  bind:value
  options={partsOfSpeech.current}
  labelSelector={(pos) => partsOfSpeech.getCurrentLabel(pos)}
  placeholder={pt($t`Any grammatical info.`, $t`Any part of speech`, viewService.currentView)}
  clearable
  idSelector="id" />
