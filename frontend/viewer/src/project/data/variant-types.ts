import type {IVariant, IVariantType, IVariantTypeRef} from '$lib/dotnet-types';
import {useMiniLcmApi} from '$lib/services/service-provider';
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

/** FieldWorks's own types with their ids there, the same as in the template for new projects (LcmCrdt/Templates) */
export const standardVariantTypes: IVariantType[] = [
  {id: '3942addb-99fd-43e9-ab7d-99025ceb0d4e', name: {en: 'Unspecified Variant'}},
  {id: '024b62c9-93b3-41a0-ab19-587a0030219a', name: {en: 'Dialectal Variant'}},
  {id: '4343b1ef-b54f-4fa4-9998-271319a6d74c', name: {en: 'Free Variant'}},
  {id: '01d4fbc1-3b0c-4f52-9163-7ab0d4f4711c', name: {en: 'Irregularly Inflected Form'}},
  {id: 'a32f1d1c-4832-46a2-9732-c2276d6547e8', name: {en: 'Plural'}},
  {id: '837ebe72-8c1d-4864-95d9-fa313c499d78', name: {en: 'Past'}},
  {id: '0c4663b3-4d9a-47af-b9a1-c8565d8112ed', name: {en: 'Spelling Variant'}},
];

/** None yet, or adding them stopped halfway. FieldWorks doesn't let anyone delete "Unspecified". */
export function lacksStandardTypes(types: IVariantType[]): boolean {
  return types.every(({id}) => id !== unspecifiedVariantTypeId && standardVariantTypes.some(type => type.id === id));
}

/**
 * The types a new link starts with: "Unspecified Variant", as in FieldWorks, when the project has it.
 * A project from before variants has none. Without a server it gets the standard ones; with one they come from FieldWorks,
 * where the team may have deleted some.
 */
export function useDefaultVariantTypes(): () => Promise<IVariantTypeRef[]> {
  const variantTypes = useVariantTypes();
  const api = useMiniLcmApi();
  const projectContext = useProjectContext();

  return async () => {
    let types = await api.getVariantTypes();
    const isLocal = projectContext.projectType === 'crdt' && !projectContext.projectData?.originDomain;
    if (isLocal && lacksStandardTypes(types)) {
      // "Unspecified" comes last: until it is there, they aren't complete. Creating one that exists does nothing.
      for (const type of standardVariantTypes.toReversed()) await api.createVariantType(type);
      types = await api.getVariantTypes();
    }
    await variantTypes.refetch();
    return types.some(({id}) => id === unspecifiedVariantTypeId) ? [{id: unspecifiedVariantTypeId, order: 1}] : [];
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
