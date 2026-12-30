<script lang="ts" module>
  import {Context} from 'runed';
  import {untrack} from 'svelte';
  import type {FieldId} from '$lib/views/entity-config';
  const fieldIdSymbol = Symbol('fw-lite-field-id');
  class FieldRootState {
    //require using the constructor when this type is used
    private readonly [fieldIdSymbol] = true;
    labelId: string;
    fieldId? = $state<FieldId>();
    label? = $state<string>();
    readonly #readonlyInView: () => boolean;
    readonly #hiddenInView: () => boolean;
    /** Editors that could be used if the view didn't make the field read-only */
    #blockedEditors = $state(0);

    constructor(labelId: string, readonlyInView: () => boolean, hiddenInView: () => boolean) {
      this.labelId = labelId;
      this.#readonlyInView = readonlyInView;
      this.#hiddenInView = hiddenInView;
    }

    get readonlyInView(): boolean {
      return this.#readonlyInView();
    }

    /** Nothing can be typed in it any more */
    get closedByView(): boolean {
      return this.#readonlyInView() || this.#hiddenInView();
    }

    get blockedByView(): boolean {
      return this.#blockedEditors > 0;
    }

    blockEditor(): () => void {
      untrack(() => this.#blockedEditors++);
      return () => this.#blockedEditors--;
    }
  }

  const fieldRootContext = new Context<FieldRootState>('Field.Root');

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

  /**
   * Saves what is being typed when another view makes the field read-only or hides it.
   * The browser doesn't always report that: WebKit sends no change event for an input that is read-only by then.
   */
  export function onFieldClosedByView(commit: () => void): void {
    const field = tryUseFieldBody();
    $effect(() => {
      if (field?.closedByView) untrack(commit);
    });
  }

  /**
   * Whether an editor is read-only: because it was told so, or because the view shows its field as read-only.
   * Every editor that is used in a field has to ask this, so that the object editors don't have to know about the view.
   * The view protects what is there, so it doesn't count while there is nothing (`fillable`).
   */
  export function useFieldReadonly(
    own: () => boolean | undefined,
    fillable: () => boolean = () => false,
  ): {readonly current: boolean} {
    const field = tryUseFieldBody();
    $effect(() => {
      if (field?.readonlyInView && !own() && !fillable()) return field.blockEditor();
    });
    return {
      get current() {
        return !!own() || (!!field?.readonlyInView && !fillable());
      },
    };
  }
</script>

<script lang="ts">
  import {cn} from '$lib/utils';
  import {isReadOnlyIn, showsField} from '$lib/views/view-data';
  import {useViewService} from '$lib/views/view-service.svelte';
  import type {WithElementRef} from 'bits-ui';
  import type {HTMLAttributes} from 'svelte/elements';

  type FieldRootProps = {fieldId?: FieldId} & WithElementRef<HTMLAttributes<HTMLDivElement>>;

  const fieldLabelId = $props.id();
  const viewService = useViewService();
  const fieldProps = usesFieldRoot(
    new FieldRootState(
      fieldLabelId,
      () => isReadOnlyIn(viewService.currentView, fieldId),
      () => !!fieldId && !showsField(viewService.currentView, fieldId),
    ),
  );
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
</script>

<div
  style="grid-area: {fieldId}"
  data-field-id={fieldId}
  class={cn('grid grid-cols-subgrid col-span-full items-baseline', className)}
  {...restProps}
>
  {@render children?.()}
</div>
