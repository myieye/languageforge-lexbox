<script lang="ts" module>
  import type {WritingSystemSelection} from '$project/data';

  export type SelectedField = {
    id: string;
    ws: WritingSystemSelection;
  }
</script>

<script lang="ts">
  import {useSemanticDomainSearch, useSemanticDomains} from '$project/data';
  import type {ISemanticDomain} from '$lib/dotnet-types';
  import {Select} from '$lib/components/field-editors';
  import { t } from 'svelte-i18n-lingui';

  let {value = $bindable()}: { value?: ISemanticDomain } = $props();

  const semanticDomains = useSemanticDomains();
  const domainSearch = useSemanticDomainSearch();
</script>

<Select
  bind:value
  options={semanticDomains.current}
  labelSelector={domainSearch.label}
  search={domainSearch.search}
  tree={domainSearch.tree}
  placeholder={$t`Any semantic domain`}
  clearable
  idSelector="id" />
