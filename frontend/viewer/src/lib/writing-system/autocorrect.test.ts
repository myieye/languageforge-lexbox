import {describe, expect, it} from 'vitest';
import {WritingSystemType} from '$lib/dotnet-types';
import {autocorrectFor} from './autocorrect';

function analysis(wsId: string) {
  return autocorrectFor({wsId, type: WritingSystemType.Analysis});
}

describe('autocorrectFor', () => {
  it('is off for a vernacular writing system, even in a language that phones know', () => {
    expect(autocorrectFor({wsId: 'seh', type: WritingSystemType.Vernacular})).toBe('off');
    expect(autocorrectFor({wsId: 'en', type: WritingSystemType.Vernacular})).toBe('off');
  });

  it.each(['en', 'pt-BR', 'zh-Hans-CN', 'sr-Latn', 'de-1996'])('leaves analysis writing system %s to the keyboard', (wsId) => {
    expect(analysis(wsId)).toBeUndefined();
  });

  it.each(['en-fonipa', 'en-fonipa-x-emic', 'en-fonxsamp', 'fr-x-dialect', 'qaa-x-kal', 'x-kal', 'en-FONIPA'])(
    'is off for the special code %s',
    (wsId) => {
      expect(analysis(wsId)).toBe('off');
    },
  );
});
