import {useProjectContext} from '$project/project-context.svelte';

const variantTypesSymbol = Symbol.for('fw-lite-variant-types');
export function useVariantTypes() {
  const projectContext = useProjectContext();
  return projectContext.getOrAddAsync(variantTypesSymbol, [], api => api.getVariantTypes());
}
