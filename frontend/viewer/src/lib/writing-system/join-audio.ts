import type {IWritingSystem} from '$lib/dotnet-types';
import type {ReadonlyDeep} from 'type-fest';

type WritingSystem = ReadonlyDeep<Pick<IWritingSystem, 'wsId' | 'isAudio'>>;

export type AudioTarget<T extends WritingSystem> = {
  ws: T;
  /** The writing systems it belongs to: none if that is unclear */
  writtenAs: T[];
};

export type FieldRow<T extends WritingSystem> =
  | {kind: 'text'; ws: T; /** Belongs to this text only */ audio?: AudioTarget<T>}
  | {kind: 'audio'; ws: T; audio: AudioTarget<T>};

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
  const targets = audio.map((ws): AudioTarget<T> => {
    const form = spokenForm(ws.wsId);
    const isUnclear = audio.some((other) => other !== ws && spokenForm(other.wsId) === form);
    return {ws, writtenAs: isUnclear ? [] : written.filter((text) => spokenForm(text.wsId) === form)};
  });

  return shown.flatMap((ws): FieldRow<T>[] => {
    if (ws.isAudio) {
      const own = targets.find((target) => target.ws === ws)!;
      return own.writtenAs.length ? [] : [{kind: 'audio', ws, audio: own}];
    }
    const target = targets.find(({writtenAs}) => writtenAs.includes(ws));
    if (target?.writtenAs.length === 1) return [{kind: 'text', ws, audio: target}];
    if (target?.writtenAs.at(-1) !== ws) return [{kind: 'text', ws}];
    return [
      {kind: 'text', ws},
      {kind: 'audio', ws: target.ws, audio: target},
    ];
  });
}

type Labelled = WritingSystem & {readonly abbreviation: string};

/** "Lat, Cyr", with the codes if that wouldn't tell them apart: FieldWorks gives all scripts of a language the same one */
export function textLabels(texts: readonly Labelled[]): string {
  const isUnique = new Set(texts.map((ws) => ws.abbreviation)).size === texts.length;
  return texts.map((ws) => (isUnique ? ws.abbreviation : `${ws.abbreviation} (${ws.wsId})`)).join(', ');
}

/** What to call it: a recording that is shown inside a text goes by the name of the text */
export function audioLabel<T extends Labelled>({ws, writtenAs}: AudioTarget<T>) {
  return (writtenAs.length === 1 ? writtenAs[0] : ws).abbreviation;
}
