import {gt} from 'svelte-i18n-lingui';
import {type ILeftOutPart, LeftOutPartKind} from '$lib/dotnet-types';
import {useViewService} from '$lib/views/view-service.svelte';
import {pt} from '$lib/views/view-text';

export function line(label: string, text: string | undefined): string {
  return `${label}: ${text || gt`Untitled`}`;
}

/** Names something that a restore could not bring back. */
export function useDescribeLeftOut(): (part: ILeftOutPart) => string {
  const viewService = useViewService();

  return ({kind, name}) => {
    const view = viewService.currentView;
    const labels: Record<LeftOutPartKind, string> = {
      [LeftOutPartKind.PartOfSpeech]: pt(gt`Grammatical info.`, gt`Part of speech`, view),
      [LeftOutPartKind.SemanticDomain]: gt`Semantic domain`,
      [LeftOutPartKind.Publication]: gt`Publication`,
      [LeftOutPartKind.ComplexFormType]: gt`Complex form type`,
      [LeftOutPartKind.Component]: gt`Component`,
      [LeftOutPartKind.ComplexForm]: pt(gt`Complex form`, gt`Part of`, view),
      [LeftOutPartKind.VariantOf]: gt`Variant of`,
      [LeftOutPartKind.Variant]: gt`Variant`,
      [LeftOutPartKind.CustomField]: gt`Custom field`,
    };
    return line(labels[kind], name);
  };
}
