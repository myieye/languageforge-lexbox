import type { IProjectModel, LexiconRef } from 'lexicon';

/**
 * What the `lexicon.lexiconCode` setting and the `lexiconCode` parameters hold: the lexicon's kind
 * and code, like `FwData:my-code`, since a FieldWorks and an FW Lite lexicon can have the same
 * code. Older settings hold only the code. Project codes can't contain a colon.
 */
export function formatLexiconId({ code, type }: LexiconRef): string {
  return `${type}:${code}`;
}

/** The kind is missing for a code on its own, as saved by older versions. */
export function parseLexiconId(lexiconId: string): Partial<LexiconRef> & Pick<LexiconRef, 'code'> {
  const [, type, code] = /^(FwData|Harmony):(.+)$/.exec(lexiconId) ?? [];
  return type === 'FwData' || type === 'Harmony' ? { code, type } : { code: lexiconId };
}

/** The id of a project that is only one kind of lexicon, as `FwLiteApi.getProjects` returns them. */
export function lexiconIdOf({ code, crdt }: Pick<IProjectModel, 'code' | 'crdt'>): string {
  return formatLexiconId({ code, type: crdt ? 'Harmony' : 'FwData' });
}

/** FW Lite lists two lexicons with the same code as one project of both kinds. */
export function splitByKind(project: IProjectModel): IProjectModel[] {
  if (!project.crdt || !project.fwdata) return [project];
  return [
    { ...project, fwdata: false },
    {
      code: project.code,
      crdt: false,
      fwdata: true,
      lexbox: false,
      name: project.code,
      role: project.role,
    },
  ];
}
