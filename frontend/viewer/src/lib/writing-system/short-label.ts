import type {IWritingSystem} from '$lib/dotnet-types';
import type {ReadonlyDeep} from 'type-fest';

type Labelled = ReadonlyDeep<Pick<IWritingSystem, 'wsId' | 'abbreviation' | 'isAudio'>>;

/** "Sen", or "Sen (seh-fonipa-x-etic)" if another one beside it is "Sen" too. Audio looks different anyway, so it doesn't count. */
export function shortLabel(ws: Labelled, beside: readonly Labelled[]): string {
  const isUnique = !beside.some(other => other.wsId !== ws.wsId && other.isAudio === ws.isAudio && other.abbreviation === ws.abbreviation);
  return isUnique ? ws.abbreviation : `${ws.abbreviation} (${ws.wsId})`;
}
