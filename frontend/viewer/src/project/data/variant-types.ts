import type {IVariant, IVariantTypeRef} from '$lib/dotnet-types';
import {useProjectContext} from '$project/project-context.svelte';
import type {ReadonlyDeep} from 'type-fest';
import {useWritingSystemService} from './writing-system-service.svelte';

const variantTypesSymbol = Symbol.for('fw-lite-variant-types');
export function useVariantTypes() {
  const projectContext = useProjectContext();
  return projectContext.getOrAddAsync(variantTypesSymbol, [], api => api.getVariantTypes());
}

/** Same id in every FieldWorks project */
export const unspecifiedVariantTypeId = '3942addb-99fd-43e9-ab7d-99025ceb0d4e';

/** The types a new link starts with: "Unspecified Variant", as in FieldWorks, when the project has it */
export function useDefaultVariantTypes(): () => Promise<IVariantTypeRef[]> {
  const variantTypes = useVariantTypes();

  return async () => {
    await variantTypes.refetch();
    return variantTypes.current.some(({id}) => id === unspecifiedVariantTypeId) ? [{id: unspecifiedVariantTypeId}] : [];
  };
}

/** Names the types on a link. A type this project doesn't know has no name and is left out. */
export function useVariantTypeNames() {
  const variantTypes = useVariantTypes();
  const writingSystemService = useWritingSystemService();

  function nameOf({id}: ReadonlyDeep<IVariantTypeRef>): string | undefined {
    const type = variantTypes.current.find(t => t.id === id);
    return type && writingSystemService.pickBestAlternative(type.name, 'analysis');
  }
  return (types: ReadonlyDeep<IVariant['types']>): string[] => types.map(nameOf).filter(name => !!name) as string[];
}
