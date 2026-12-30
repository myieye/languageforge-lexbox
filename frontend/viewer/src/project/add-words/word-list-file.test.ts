import {describe, expect, it} from 'vitest';
import {decodeText, readColumns} from './word-list-file';

const languages = [{wsId: 'en', name: 'English'}, {wsId: 'fr', name: 'French'}];
const prompts = (text: string, isCsv = false) => readColumns(text, isCsv, languages).map(column => column.prompts);
const bytes = (...values: number[]) => new Uint8Array(values);

describe('reading a word list', () => {
  it('takes one prompt a line, without empty and repeated ones', () => {
    expect(prompts('water\r\n\r\n  father  \rwater \n\t\nmoon')).toEqual([['water', 'father', 'moon']]);
  });

  it('keeps meanings that differ only in upper and lower case', () => {
    expect(prompts('Arm\narm\nArm')).toEqual([['Arm', 'arm']]);
  });

  it('keeps commas and quotation marks of plain text', () => {
    expect(prompts('mother, older\nmoon\n"thing" (vague)')).toEqual([['mother, older', 'moon', '"thing" (vague)']]);
  });

  it('keeps prompts that differ in an accent', () => {
    expect(prompts('péché\npêche')).toEqual([['péché', 'pêche']]);
  });

  it.each([',', ';', '\t'])('splits a file at %j', (separator) => {
    const text = ['1', '2'].map((n, i) => [n, ['water', 'moon'][i], ['eau', 'lune'][i]].join(separator)).join('\n');
    expect(prompts(text, true)).toEqual([['water', 'moon'], ['eau', 'lune']]);
  });

  it('splits what is copied from a spreadsheet', () => {
    expect(prompts('water\teau\nmoon\tlune')).toEqual([['water', 'moon'], ['eau', 'lune']]);
  });

  it.each([';', ','])('splits a pasted list at %j when every line has it like a file does', (separator) => {
    expect(prompts(`water${separator}1\nto cut wood${separator}2\nmoon${separator}\n`)).toEqual([['water', 'to cut wood', 'moon']]);
    expect(readColumns(`English${separator}French\nwater${separator}eau`, false, languages)).toEqual([
      {prompts: ['water'], language: 'en'}, {prompts: ['eau'], language: 'fr'}]);
  });

  it('leaves a pasted list alone when a semicolon can belong to the meaning', () => {
    expect(prompts('to cut; to slice\nto run; to jog')).toEqual([['to cut; to slice', 'to run; to jog']]);
    expect(prompts('water;1\nmoon')).toEqual([['water;1', 'moon']]);
    expect(prompts('water;1')).toEqual([['water;1']]);
  });

  it.each([';', ','])('offers whole lines first when each has a %j that can also be between two meanings', (separator) => {
    expect(prompts(`big${separator}large\nsmall${separator}little`)).toEqual([
      [`big${separator}large`, `small${separator}little`], ['big', 'small'], ['large', 'little']]);
  });

  it('splits a pasted list only at the separator that looks copied', () => {
    expect(prompts('to cut; to slice,1\nto run; to jog,2')).toEqual([['to cut; to slice', 'to run; to jog']]);
    expect(prompts('to cut, to slice;1\nto run, to jog;2')).toEqual([['to cut, to slice', 'to run, to jog']]);
  });

  it.each([['1. water\n2. big, large\n\n3. moon'], [' 9) water\n10) big, large\n11) moon'], ['1.\twater\n2.\tbig, large\n3.\tmoon']])('leaves out the numbers of a numbered list: %j', (text) => {
    expect(prompts(text)).toEqual([['water', 'big, large', 'moon']]);
  });

  it.each([['1. water\nmoon'], ['1. water\n3. moon'], ['1. water'], ['2. person\n1. person'], ['1.5 litres\n2.5 litres']])('keeps the numbers when they may belong to the meaning: %j', (text) => {
    expect(prompts(text)).toEqual([text.split('\n')]);
  });

  it('keeps numbers with a comma whole', () => {
    expect(prompts('10,000\n20,000')[0]).toEqual(['10,000', '20,000']);
  });

  it('reads quoted cells, also with line breaks', () => {
    expect(prompts('"mother, older",mère\n"the ""real"" one",vrai\n"two\nlines",deux', true))
      .toEqual([['mother, older', 'the "real" one', 'two lines'], ['mère', 'vrai', 'deux']]);
  });

  it('loses nothing after a quotation mark that is never closed', () => {
    expect(prompts('water,eau\n"moon,lune\nsun,soleil', true)).toEqual([['water', '"moon', 'sun'], ['eau', 'lune', 'soleil']]);
  });

  it('does not take the semicolons inside quoted cells for columns', () => {
    expect(prompts('"water; river",eau\n"moon; month",lune', true)).toEqual([['water; river', 'moon; month'], ['eau', 'lune']]);
  });

  it('does not take the commas of a single column for columns', () => {
    expect(prompts('water\nmother, older\nmoon', true)).toEqual([['water', 'mother, older', 'moon']]);
  });

  it('knows the language from the heading', () => {
    expect(readColumns('No,Lingala,FRENCH\n1,mai,eau', true, languages)).toEqual([
      {prompts: ['mai'], language: undefined}, {prompts: ['eau'], language: 'fr'}]);
    expect(readColumns('English\nwater', false, languages)).toEqual([{prompts: ['water'], language: 'en'}]);
  });

  it('keeps columns apart when cells are missing', () => {
    expect(prompts('water,eau\n,lune\nsun', true)).toEqual([['water', 'sun'], ['eau', 'lune']]);
  });

  it('replaces control characters, which some devices cannot store', () => {
    expect(prompts('wa\u000bter\u001b')).toEqual([['wa ter']]);
  });

  it('has nothing for an empty text', () => {
    expect(prompts('')).toEqual([]);
    expect(prompts('\n , \n', true)).toEqual([]);
  });

  it('reads 10,000 lines quickly', () => {
    const text = Array.from({length: 10_000}, (_, i) => `${i},meaning ${i},sens ${i}`).join('\n');
    const start = performance.now();
    expect(prompts(text, true)[0]).toHaveLength(10_000);
    expect(performance.now() - start).toBeLessThan(2000);
  });
});

describe('the encoding of a file', () => {
  it.each([
    ['UTF-8', bytes(0xC3, 0xA9, 0x61)],
    ['UTF-8 with a mark', bytes(0xEF, 0xBB, 0xBF, 0xC3, 0xA9, 0x61)],
    ['UTF-16', bytes(0xFF, 0xFE, 0xE9, 0, 0x61, 0)],
    ['big-endian UTF-16', bytes(0xFE, 0xFF, 0, 0xE9, 0, 0x61)],
    ['Windows-1252', bytes(0xE9, 0x61)],
  ])('%s', (_, content) => {
    expect(decodeText(content)).toBe('éa');
  });

  it('refuses what is not text', () => {
    expect(decodeText(bytes(0x50, 0x4B, 3, 4, 20, 0))).toBeUndefined(); // Excel
    expect(decodeText(bytes(0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 0, 0))).toBeUndefined(); // old Excel
  });
});
