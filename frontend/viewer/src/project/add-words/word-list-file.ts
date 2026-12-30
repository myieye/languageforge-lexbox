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

/** One prompt a line. Tabs separate columns, and so do commas or semicolons in a CSV file, or in text that was clearly copied from one. */
export function readColumns(text: string, isCsv: boolean, languages: Language[]): ListColumn[] {
  isCsv ||= looksLikeCsv(text);
  const rows = splitRows(text, isCsv).map(row => row.map(cleanCell)).filter(row => row.some(cell => cell));
  if (!rows.length) return [];
  const headings = rows[0].map(heading => languages.find(({name, wsId}) =>
    [name, wsId].some(value => value.toLowerCase() === heading.toLowerCase()))?.wsId);
  if (headings.some(heading => heading)) rows.shift();
  const width = rows.reduce((max, {length}) => Math.max(max, length), 0);
  const columns = Array.from({length: width}, (_, i): ListColumn => {
    const prompts = new Map<string, string>();
    // Upper and lower case can be two meanings, such as German "Arm" and "arm"
    for (const row of rows) {
      const key = normalizeForExactCompare(row[i]);
      if (key && !prompts.has(key)) prompts.set(key, row[i]);
    }
    return {prompts: [...prompts.values()], language: headings[i]};
  }).filter(({prompts}) => prompts.length);
  // Not the numbers of the lines
  const withWords = columns.filter(({prompts}) => prompts.some(prompt => /\p{L}/u.test(prompt)));
  return withWords.length ? withWords : columns;
}

function cleanCell(cell: string): string {
  return cell.replace(/[\s\p{Cc}\uFEFF]+/gu, ' ').trim();
}

/** Equally many separators in every line, and never a space behind one, as people write it: "to cut; to slice" is one meaning. */
function looksLikeCsv(text: string): boolean {
  const lines = bareLines(text);
  if (lines.length < 2 || text.includes('\t')) return false;
  return [';', ','].some(separator => {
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

function splitRows(text: string, isCsv: boolean): string[][] {
  const lines = nonEmptyLines(text);
  const separators = isCsv ? ['\t', ';', ','] : ['\t'];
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
