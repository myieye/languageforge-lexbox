<script lang="ts">
  import {Button} from '$lib/components/ui/button';
  import type {IViewField} from '$lib/dotnet-types';
  import {t} from 'svelte-i18n-lingui';

  interface Props {
    fieldId: string;
    label: string;
    /** The view's fields, which this is one of */
    items: IViewField[];
    onchange?: () => void;
  }

  let {fieldId, label, items = $bindable(), onchange}: Props = $props();

  const readOnly = $derived(items.some((item) => item.fieldId === fieldId && item.isReadOnly));

  function toggle() {
    items = items.map((item) => (item.fieldId === fieldId ? {...item, isReadOnly: !readOnly} : item));
    onchange?.();
  }
</script>

<Button
  variant="ghost"
  size="xs"
  class={readOnly ? 'shrink-0' : 'shrink-0 text-muted-foreground'}
  icon={readOnly ? 'i-mdi-lock-outline' : 'i-mdi-pencil-outline'}
  aria-label={readOnly ? $t`${label}: read-only` : $t`${label}: can be edited`}
  onclick={toggle}
>
  {readOnly ? $t`Read-only` : $t`Can be edited`}
</Button>
