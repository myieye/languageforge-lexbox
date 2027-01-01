import {expect, it} from 'vitest';
import {recordingsOf, unwrittenKind, unwrittenName} from './unwritten-word';

const vernacular = [
  {wsId: 'seh', isAudio: false},
  {wsId: 'seh-Zxxx-x-audio', isAudio: true},
];
const recording = {'seh-Zxxx-x-audio': 'sil-media://lexbox.org/1'};
const photo = {pictures: [{}]};

it.each([
  ['recording', {lexemeForm: recording, citationForm: {}, senses: []}],
  ['recording', {lexemeForm: {}, citationForm: recording, senses: [photo]}],
  ['photo', {lexemeForm: {}, citationForm: {}, senses: [{pictures: []}, photo]}],
  [undefined, {lexemeForm: {}, citationForm: {}, senses: [{pictures: []}]}],
  [undefined, {lexemeForm: {'seh-Zxxx-x-audio': ''}, citationForm: {}, senses: []}],
])('a word without text has: %s', (kind, entry) => {
  expect(unwrittenKind(entry as never, vernacular)).toBe(kind);
  expect(unwrittenName(entry as never, vernacular)).toBe(
    {recording: 'Recorded word', photo: 'Photo without a word'}[kind!] ?? 'Untitled',
  );
});

it('lists each recording once, and no text', () => {
  const entry = {lexemeForm: {seh: 'nyumba', ...recording}, citationForm: recording, senses: []};
  expect(recordingsOf(entry as never, vernacular)).toEqual(['sil-media://lexbox.org/1']);
});
