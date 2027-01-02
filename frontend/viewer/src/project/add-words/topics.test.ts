import {expect, it} from 'vitest';
import {pictureTopics, topicPicture} from './topics';

const topics = ['1.6', '1', '6.3', '9', '6', '1.6.1', '1.10', '1.2'].map(code => ({code}));
const codes = (parent?: {code: string}) => pictureTopics(topics, parent).map(({code}) => code);

it('offers the two top levels by picture, without grammar', () => {
  expect(codes()).toEqual(['1', '6']);
  expect(codes({code: '1'})).toEqual(['1.2', '1.6']);
});

it('a finer topic has the picture of the one above', () => {
  expect(topicPicture('1.6.1.2')).toBe(topicPicture('1.6'));
  expect(topicPicture('x')).toBe('🏷️');
});
