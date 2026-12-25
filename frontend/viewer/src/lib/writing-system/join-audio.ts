import type {IWritingSystem} from '$lib/dotnet-types';
import type {ReadonlyDeep} from 'type-fest';

type WritingSystem = ReadonlyDeep<Pick<IWritingSystem, 'wsId' | 'isAudio'>>;

export type FieldRow<T extends WritingSystem> =
  /** `audio` belongs to this writing system only */
  | {kind: 'text'; ws: T; audio?: T}
  /** `writtenAs` has all the writing systems the audio belongs to: several, or none if that is unclear */
  | {kind: 'audio'; ws: T; writtenAs: T[]};

/**
 * What a recording and a text must share to belong together: language, region and variant, but not the script.
 * "sr-Zxxx-x-audio", "sr-Latn" and "sr-Cyrl" all give "sr". "sr-fonipa" and "sr-ME" are something else.
 */
export function spokenForm(wsId: string): string {
  const [, language, privateUse] = /^(.*?)(?:(?:^|-)x-(.*))?$/.exec(wsId.toLowerCase())!;
  // The script comes right after the language, which can have extensions, e.g. zh-yue-hant
  const withoutScript = language.replace(/^([a-z]{2,3}(?:-[a-z]{3}){0,3}|[a-z]{4,8})-[a-z]{4}(?=-|$)/, '$1');
  const privateParts = (privateUse?.split('-') ?? []).filter((part) => part !== 'audio');
  return [withoutScript, ...(privateParts.length ? ['x', ...privateParts] : [])].filter(Boolean).join('-');
}

/**
 * The rows of a field, with each recording next to the text it belongs to.
 * Goes by the writing systems that are shown: a recording can't be joined to a text that a view hides.
 */
export function joinAudio<T extends WritingSystem>(shown: readonly T[]): FieldRow<T>[] {
  const written = shown.filter((ws) => !ws.isAudio);
  const audio = shown.filter((ws) => ws.isAudio);
  const joined = new Map<T, T[]>();
  for (const ws of audio) {
    const form = spokenForm(ws.wsId);
    const isUnclear = audio.some((other) => other !== ws && spokenForm(other.wsId) === form);
    joined.set(ws, isUnclear ? [] : written.filter((text) => spokenForm(text.wsId) === form));
  }

  return shown.flatMap((ws): FieldRow<T>[] => {
    if (ws.isAudio) return joined.get(ws)!.length ? [] : [{kind: 'audio', ws, writtenAs: []}];
    const recording = audio.find((candidate) => joined.get(candidate)!.includes(ws));
    if (!recording) return [{kind: 'text', ws}];
    const writtenAs = joined.get(recording)!;
    if (writtenAs.length === 1) return [{kind: 'text', ws, audio: recording}];
    if (writtenAs.at(-1) !== ws) return [{kind: 'text', ws}];
    return [
      {kind: 'text', ws},
      {kind: 'audio', ws: recording, writtenAs},
    ];
  });
}
