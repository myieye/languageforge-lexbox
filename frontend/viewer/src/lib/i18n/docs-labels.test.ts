import {readdirSync, readFileSync} from 'node:fs';

import {describe, expect, it} from 'vitest';
import {resolve} from 'node:path';

const root = resolve(import.meta.dirname, '../../../../..');
const docsDir = resolve(root, 'docs/site/fw-lite');

/** Bold text after one of these names something in the app: "choose **Mark reviewed**". Other bold text can be anything. */
const labelInDocs = /\b(?:choose|chose|press|select|selects|tap|open|use|check|under|called|says)\s+\*\*([^*]+)\*\*/gi;
const keyboardKey = /^(?:(?:Ctrl|Alt|Option|Shift|⌘)\+)*(?:Ctrl|Alt|Option|Shift|⌘|Enter|Esc|Escape|Tab|Page (?:Up|Down)|[A-Z↑↓/×])$/;
/** The names of the two views are made of two texts, and one label is on lexbox.org */
const otherLabels = ['FieldWorks Lite', 'FieldWorks Classic', 'Forgot your password?'];

function readMessages(): string[] {
  const po = readFileSync(resolve(root, 'frontend/viewer/src/locales/en.po'), 'utf8');
  return [...po.matchAll(/^msgid ((?:".*"\n)+)/gm)]
    .map(([, lines]) => lines.trim().split('\n').map(line => JSON.parse(line) as string).join(''))
    .filter(message => message);
}

/** "{num, plural, one {# word} other {# words}}" is both "# word" and "# words" */
function pluralForms(message: string): string[] {
  const plural = /\{\w+, plural,((?: \w+ \{[^{}]*\})+)\}/.exec(message);
  if (!plural) return [message];
  return [...plural[1].matchAll(/\{([^{}]*)\}/g)].map(([, form]) => message.replace(plural[0], form.replaceAll('#', '{0}')));
}

function normalize(text: string): string {
  return text.replace(/\s+/g, ' ').trim();
}

/** The docs can quote a whole message, its first sentence, or "Add" of "Add "{0}"" */
function toPattern(message: string): RegExp {
  const quotes = new Set([message, message.split(/(?<=[.?!]) /)[0], message.split(' "{')[0]]);
  // "Meaning {0}" is a number, "Set {0}" would match too much
  const value = /^\w+ \{\w+\}$/.test(message) ? '[\\d.]+' : '.+';
  const patterns = [...quotes].map(quote => normalize(quote).replace(/\.$/, '').split(/\{\w+\}/)
    .map(text => text.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')).join(value));
  return new RegExp(`^(?:${patterns.join('|')})[.,:]?$`);
}

function hasWords(message: string): boolean {
  return /[a-z]{2}/i.test(message.replace(/\{\w+\}/g, ''));
}

const patterns = [...readMessages().flatMap(pluralForms).filter(hasWords), ...otherLabels].map(toPattern);

function isInApp(label: string): boolean {
  return keyboardKey.test(label) || patterns.some(pattern => pattern.test(label));
}

function labelsIn(page: string): string[] {
  const text = readFileSync(resolve(docsDir, page), 'utf8')
    .replaceAll(`{' '}`, ' ')
    .replace(/<strong>(.*?)<\/strong>|<span className="app-chip[^"]*">(.*?)<\/span>/gs, (_, strong?: string, chip?: string) => `**${strong ?? chip}**`);
  return [...text.matchAll(labelInDocs)].map(([, label]) => normalize(label));
}

describe('the labels that the docs quote', () => {
  const pages = readdirSync(docsDir).filter(page => /\.mdx?$/.test(page));

  it('are found', () => {
    expect(pages.flatMap(labelsIn).length).toBeGreaterThan(80);
  });

  // Renamed a button? Change its name in docs/site/fw-lite too
  it.each(pages)('are in the app: %s', page => {
    expect(labelsIn(page).filter(label => !isInApp(label))).toEqual([]);
  });
});
