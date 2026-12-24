import type {IWritingSystem} from '$lib/dotnet-types';

/**
 * Shows text in the font FieldWorks has for its writing system.
 *
 * An element that shows text in a known writing system carries `data-ws={wsId}`; nothing else is needed.
 * Text without it (labels, toasts, joined lists) still gets the project's fonts for letters that Noto Sans lacks,
 * through `--project-fonts` (see theme.css).
 */

type WsFont = Pick<IWritingSystem, 'wsId' | 'font' | 'isAudio'>;

/** Version 7 of these fonts dropped the suffix, so a project and a device can disagree about the name. */
const renamedFonts = [
  ['Charis SIL', 'Charis'],
  ['Doulos SIL', 'Doulos'],
  ['Gentium Plus', 'Gentium'],
];

/**
 * FieldWorks (now Charis SIL, formerly Times New Roman) and our project template set these when nobody chose a font,
 * and the data can't tell that from a choice. They come after Noto Sans, so they only draw letters it lacks.
 */
const defaultFonts = ['charis sil', 'charis', 'times new roman'];

/** The font's possible names, best first. Empty for placeholders such as FieldWorks' "<default font>". */
export function fontNames(font: string | undefined | null): string[] {
  const name = font?.trim();
  if (!name || /^<.*>$/.test(name) || /^\?+$/.test(name)) return [];
  const renamed = renamedFonts.find(names => names.some(n => n.toLowerCase() === name.toLowerCase()));
  return renamed ? [name, ...renamed.filter(n => n.toLowerCase() !== name.toLowerCase())] : [name];
}

/** Names come from project data, so everything that could end the string is escaped. */
export function cssString(value: string): string {
  // eslint-disable-next-line no-control-regex
  return `"${value.replace(/[\u0000-\u001f\u007f"\\<>]/g, c => c === '\0' ? '\\fffd ' : `\\${c.charCodeAt(0).toString(16)} `)}"`;
}

/** Fonts such as Nastaliq ones need more room than the app's line heights (at most 1.75) give them. */
const tallFont = 1.75;
const maxLineHeight = 3;

/**
 * @param naturalLineHeight the line height a font asks for, as a multiple of its size
 * @returns undefined when no writing system has a usable font, so nothing changes
 */
export function writingSystemFontCss(
  writingSystems: WsFont[],
  naturalLineHeight: (fontFamily: string) => number | undefined = () => undefined,
): string | undefined {
  const families: Record<string, string> = {};
  const projectFonts = new Set<string>();
  // A writing system can be both vernacular and analysis: the first one with a font wins
  for (const ws of writingSystems) {
    if (ws.isAudio || Object.hasOwn(families, ws.wsId)) continue;
    const names = fontNames(ws.font);
    if (!names.length) continue;
    const family = names.map(cssString).join(', ');
    projectFonts.add(family);
    families[ws.wsId] = defaultFonts.includes(names[0].toLowerCase()) ? `"Noto Sans", ${family}` : family;
  }
  if (!projectFonts.size) return undefined;
  const lineHeights = new Map([...new Set(Object.values(families))].map(family => [family, naturalLineHeight(family) ?? 0]));

  return [
    `:root { --project-fonts: "System Emoji", ${[...projectFonts].join(', ')}; }`,
    // Text nested in another writing system's text must not inherit its font
    '[data-ws] { font-family: var(--font-app); }',
    ...Object.entries(families).map(([wsId, family]) => {
      const needed = lineHeights.get(family)!;
      const lineHeight = needed > tallFont ? ` line-height: ${Math.min(needed, maxLineHeight).toFixed(2)};` : '';
      return `[data-ws=${cssString(wsId)}] { font-family: ${family}, var(--font-app);${lineHeight} }`;
    }),
  ].join('\n');
}

export function measureLineHeight(fontFamily: string): number | undefined {
  const context = document.createElement('canvas').getContext('2d');
  if (!context) return undefined;
  const size = 100;
  // Without the font this measures Noto Sans, which isn't tall
  context.font = `${size}px ${fontFamily}, "Noto Sans", sans-serif`;
  const {fontBoundingBoxAscent, fontBoundingBoxDescent} = context.measureText('x');
  return (fontBoundingBoxAscent + fontBoundingBoxDescent) / size;
}
