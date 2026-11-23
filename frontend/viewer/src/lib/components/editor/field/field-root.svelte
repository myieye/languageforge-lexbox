<script lang="ts" module>
  import {Context} from 'runed';
  import type {FieldId} from '$lib/views/entity-config';
  const fieldIdSymbol = Symbol('fw-lite-field-id');
  class FieldRootState {
    //require using the constructor when this type is used
    private readonly [fieldIdSymbol] = true;
    labelId: string;
    fieldId? = $state<FieldId>();
    label? = $state<string>();

    constructor(labelId: string) {
      this.labelId = labelId;
    }
  }

  const fieldRootContext = new Context<FieldRootState>('Field.Root');
  const fieldOrderContext = new Context<() => readonly {fieldId: string; show: boolean}[]>('Field.Order');

  /** Fields read this to shade every other visible field, in view order rather than DOM order. */
  export function setFieldOrder(getFields: () => readonly {fieldId: string; show: boolean}[]): void {
    fieldOrderContext.set(getFields);
  }

  export function usesFieldRoot(props: FieldRootState): FieldRootState {
    return fieldRootContext.set(props);
  }

  type FieldTitleStateProps = FieldRootState;

  export function useFieldTitle(): FieldTitleStateProps {
    return fieldRootContext.get();
  }

  type FieldBodyStateProps = FieldRootState;
  export function tryUseFieldBody(): FieldBodyStateProps | undefined {
    return fieldRootContext.getOr(undefined);
  }
</script>

<script lang="ts">
  import {cn} from '$lib/utils';
  import type {WithElementRef} from 'bits-ui';
  import type {HTMLAttributes} from 'svelte/elements';

  type FieldRootProps = {fieldId?: FieldId} & WithElementRef<HTMLAttributes<HTMLDivElement>>;

  const fieldLabelId = $props.id();
  const fieldProps = usesFieldRoot(new FieldRootState(fieldLabelId));
  $effect(() => {
    fieldProps.fieldId = fieldId;
  });

  const {
    class: className,
    children,
    fieldId = undefined,
    ref = $bindable(null),
    ...restProps
  }: FieldRootProps = $props();

  const getFieldOrder = fieldOrderContext.getOr(undefined);
  const banded = $derived(
    !!getFieldOrder &&
      !!fieldId &&
      getFieldOrder()
        .filter((f) => f.show)
        .findIndex((f) => f.fieldId === fieldId) %
        2 ===
        0,
  );
</script>

<div
  style="grid-area: {fieldId}"
  data-field-id={fieldId}
  class={cn(
    'grid grid-cols-subgrid col-span-full items-baseline px-3 pt-2 @2xl/editor:pt-0 @2xl/editor:pe-0 @2xl/editor:-ms-3 border-b border-input',
    banded && 'bg-band',
    className,
  )}
  {...restProps}
>
  {@render children?.()}
</div>
