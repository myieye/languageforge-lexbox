import {afterEach, describe, expect, it} from 'vitest';
import {cssString, measureLineHeight, writingSystemFontCss} from './writing-system-fonts';

function ws(wsId: string, font: string) {
  return {wsId, font, isAudio: false};
}

function addStyle(css: string): HTMLStyleElement {
  const style = document.createElement('style');
  style.textContent = css;
  document.head.append(style);
  return style;
}

describe('writing system fonts in a real browser', () => {
  const added: Element[] = [];
  afterEach(() => added.splice(0).forEach(e => e.remove()));

  it.each([
    'x"; } body { display: none } a { b: "',
    'x\\',
    'x\n} body { display: none }',
    'x</style><script>alert(1)</script>',
    '"',
    "Tim's, Font; {x}",
    'a\u0000b',
  ])('keeps the name %j inside its string', (evil) => {
    const style = addStyle(writingSystemFontCss([ws('seh', evil), ws(evil, 'Andika')])!);
    added.push(style);
    const rules = [...style.sheet!.cssRules] as CSSStyleRule[];
    expect(rules).toHaveLength(4);
    expect(rules.slice(1).every(r => r.selectorText.startsWith('[data-ws'))).toBe(true);
    // Every name still parsed as one font family followed by the app font
    expect(rules[2].style.fontFamily).toMatch(/var\(--font-app\)$/);
    expect(rules[2].style).toHaveLength(1);
  });

  it('selects writing systems whose id needs escaping', () => {
    const div = document.createElement('div');
    div.dataset.ws = 'a"b\\c\nd';
    expect(div.matches(`[data-ws=${cssString(div.dataset.ws)}]`)).toBe(true);
  });

  it('measures the line height a font needs', () => {
    const height = measureLineHeight('"No such font"');
    expect(height).toBeGreaterThan(0.9);
    expect(height).toBeLessThan(1.75);
  });
});
