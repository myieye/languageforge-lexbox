import {normalizeForExactCompare} from '$lib/entry-editor/duplicate-check/duplicate-check';

export const MAX_PROMPTS = 10_000;
const MAX_FILE_BYTES = 10_000_000;

export interface ListColumn {
  prompts: string[];
  /** The project's language that its heading names */
  language?: string;
}

interface Language {
  wsId: string;
  name: string;
}

/** Undefined if it isn't text, such as an Excel or Word file. */
export async function readTextFile(file: File): Promise<string | undefined> {
  if (file.size > MAX_FILE_BYTES) return undefined;
  return decodeText(new Uint8Array(await file.arrayBuffer()));
}

export function decodeText(bytes: Uint8Array): string | undefined {
  const text = new TextDecoder(encodingOf(bytes)).decode(bytes);
  // eslint-disable-next-line no-control-regex -- they show that it isn't text
  return /^PK\x03\x04|[\x00-\x08\x0E-\x1A\x1C-\x1F]/.test(text) ? undefined : text;
}

function encodingOf(bytes: Uint8Array): string {
  if (bytes[0] === 0xFF && bytes[1] === 0xFE) return 'utf-16le';
  if (bytes[0] === 0xFE && bytes[1] === 0xFF) return 'utf-16be';
  try {
    new TextDecoder('utf-8', {fatal: true}).decode(bytes);
    return 'utf-8';
  } catch {
    return 'windows-1252'; // what older Windows programs, Excel among them, save
  }
}

/**
 * One prompt a line. Tabs separate columns, and so do commas or semicolons in a CSV file.
 * In other text they do when it was clearly copied from such a file. When it only looks like that ("big,large"), whole lines come first.
 */
export function readColumns(text: string, isCsv: boolean, languages: Language[]): ListColumn[] {
  if (isCsv) return toColumns(splitRows(text, ['\t', ';', ',']), languages).columns;
  text = withoutNumbers(text);
  const lines = toColumns(splitRows(text, ['\t']), languages).columns;
  const separator = copiedSeparator(text);
  if (!separator) return lines;
  const {columns, hasHeadings, hasNumbers} = toColumns(splitQuoted(text, separator) ?? [], languages);
  return hasHeadings || hasNumbers ? columns : [...lines, ...columns];
}

/** "1. water" and "2. moon" are a numbered list, but only if every line has a number and they count up. */
function withoutNumbers(text: string): string {
  const lines = nonEmptyLines(text);
  const numbers = lines.map(line => /^\s*(\d+)[.)]\s+(?=\S)/.exec(line));
  const isNumbered = lines.length > 1 && numbers.every((number, i) => number && +number[1] === +numbers[0]![1] + i);
  return isNumbered ? lines.map((line, i) => line.slice(numbers[i]![0].length)).join('\n') : text;
}

/** `hasNumbers`: some of the columns, but not all, have no words. */
function toColumns(cells: string[][], languages: Language[]): {columns: ListColumn[], hasHeadings: boolean, hasNumbers: boolean} {
  const rows = cells.map(row => row.map(cleanCell)).filter(row => row.some(cell => cell));
  if (!rows.length) return {columns: [], hasHeadings: false, hasNumbers: false};
  const headings = rows[0].map(heading => languages.find(({name, wsId}) =>
    [name, wsId].some(value => value.toLowerCase() === heading.toLowerCase()))?.wsId);
  const hasHeadings = headings.some(heading => heading);
  if (hasHeadings) rows.shift();
  const width = rows.reduce((max, {length}) => Math.max(max, length), 0);
  const all = Array.from({length: width}, (_, i): ListColumn => {
    const prompts = new Map<string, string>();
    // Upper and lower case can be two meanings, such as German "Arm" and "arm"
    for (const row of rows) {
      const key = normalizeForExactCompare(row[i]);
      if (key && !prompts.has(key)) prompts.set(key, row[i]);
    }
    return {prompts: [...prompts.values()], language: headings[i]};
  });
  // Not the numbers of the lines
  const withWords = all.filter(({prompts}) => prompts.some(prompt => /\p{L}/u.test(prompt)));
  return {
    columns: withWords.length ? withWords : all.filter(({prompts}) => prompts.length),
    hasHeadings,
    hasNumbers: withWords.length > 0 && withWords.length < all.length,
  };
}

function cleanCell(cell: string): string {
  return cell.replace(/[\s\p{Cc}\uFEFF]+/gu, ' ').trim();
}

/** Equally many separators in every line, and never a space behind one, as people write it: "to cut; to slice" is one meaning. */
function copiedSeparator(text: string): string | undefined {
  const lines = bareLines(text);
  if (lines.length < 2 || text.includes('\t')) return undefined;
  return [';', ','].find(separator => {
    const count = lines[0].split(separator).length;
    return count > 1 && lines.every(line => line.split(separator).length === count && !line.includes(`${separator} `));
  });
}

function nonEmptyLines(text: string): string[] {
  return text.split(/\r\n|\r|\n/).filter(line => line.trim());
}

/** Without what is inside quoted cells */
function bareLines(text: string): string[] {
  return nonEmptyLines(text).map(line => line.replace(/"[^"]*"/g, ''));
}

/** Only a CSV file has quoted cells without a separator. */
function splitRows(text: string, separators: string[]): string[][] {
  const isCsv = separators.length > 1;
  const lines = nonEmptyLines(text);
  const bare = isCsv ? bareLines(text) : lines;
  const usedIn = separators.map(separator => bare.filter(line => line.includes(separator)).length);
  const most = Math.max(...usedIn);
  // A few commas are part of the text
  const separator = most * 2 > lines.length ? separators[usedIn.indexOf(most)] : undefined;
  if (!separator && !isCsv) return lines.map(line => [line]);
  return splitQuoted(text, separator) ?? lines.map(line => separator ? line.split(separator) : [line]);
}

/** Undefined when a quotation mark is never closed, and so was just a character. */
function splitQuoted(text: string, separator: string | undefined): string[][] | undefined {
  const rows: string[][] = [];
  let row: string[] = [];
  let cell = '';
  let quoted = false;
  for (let i = 0; i < text.length; i++) {
    const char = text[i];
    if (quoted) {
      if (char !== '"') cell += char;
      else if (text[i + 1] === '"') cell += text[++i];
      else quoted = false;
    } else if (char === '"' && !cell.trim()) {
      quoted = true;
      cell = '';
    } else if (char === separator) {
      row.push(cell);
      cell = '';
    } else if (char === '\n' || char === '\r') {
      rows.push([...row, cell]);
      row = [];
      cell = '';
    } else cell += char;
  }
  return quoted ? undefined : [...rows, [...row, cell]];
}
