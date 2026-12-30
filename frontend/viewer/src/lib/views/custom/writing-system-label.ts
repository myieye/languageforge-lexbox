import type {IWritingSystem} from '$lib/dotnet-types';

type Labelled = Pick<IWritingSystem, 'wsId' | 'name' | 'abbreviation'>;

/** "Sena (Sen)", or with the code if another one has the same name and abbreviation: "Sena (seh-fonipa-x-etic)" */
export function writingSystemLabel(ws: Labelled, all: readonly Labelled[]): string {
  const isUnique = !all.some(other => other.wsId !== ws.wsId && other.name === ws.name && other.abbreviation === ws.abbreviation);
  return `${ws.name} (${isUnique ? ws.abbreviation : ws.wsId})`;
}
