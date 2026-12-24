import {describe, expect, it} from 'vitest';
import {fontNames, writingSystemFontCss} from './writing-system-fonts';

function ws(wsId: string, font: string, isAudio = false) {
  return {wsId, font, isAudio};
}

describe('fontNames', () => {
  it.each(['', '  ', '???', '<default font>', '<default serif>', undefined, null])('ignores the placeholder %j', (font) => {
    expect(fontNames(font)).toEqual([]);
  });

  it('tries both names of a renamed SIL font, the stored one first', () => {
    expect(fontNames('Charis SIL')).toEqual(['Charis SIL', 'Charis']);
    expect(fontNames('Charis')).toEqual(['Charis', 'Charis SIL']);
    expect(fontNames('gentium plus')).toEqual(['gentium plus', 'Gentium']);
    expect(fontNames('Charis SIL Compact')).toEqual(['Charis SIL Compact']);
  });
});

describe('writingSystemFontCss', () => {
  it('gives nothing when no writing system has a usable font', () => {
    expect(writingSystemFontCss([ws('seh', '???'), ws('en', '<default font>'), ws('seh-Zxxx-x-audio', 'Arial', true)])).toBeUndefined();
    expect(writingSystemFontCss([])).toBeUndefined();
  });

  it('falls back to the app font after every project font', () => {
    const css = writingSystemFontCss([ws('seh', 'Doulos SIL'), ws('en', '')])!;
    expect(css).toContain('[data-ws="seh"] { font-family: "Doulos SIL", "Doulos", var(--font-app); }');
    expect(css).not.toContain('[data-ws="en"]');
  });

  it('uses the first usable font of a writing system listed twice', () => {
    const css = writingSystemFontCss([ws('en', '<default font>'), ws('en', 'Andika'), ws('en', 'Arial')])!;
    expect(css).toContain('"Andika"');
    expect(css).not.toContain('Arial');
  });

  it('raises the line height only for tall fonts, within limits', () => {
    const heights: Record<string, number> = {'"Plain"': 1.6, '"Tall"': 2.5, '"Broken"': 40};
    const css = writingSystemFontCss([ws('a', 'Plain'), ws('b', 'Tall'), ws('c', 'Broken')], family => heights[family])!;
    expect(css.match(/line-height: [\d.]+/g)).toEqual(['line-height: 2.50', 'line-height: 3.00']);
  });
});
