import {EmailTemplate, componentMap, type EmailTemplateProps} from '../../routes/email/emails';
import {beforeAll, expect, test} from 'vitest';
import {render} from './emailRenderer.server';
import {loadI18n} from '$lib/i18n';
import type {Component} from 'svelte';

function renderMail(count: number, projectName = 'My dictionary'): {subject: string; html: string} {
  const props: EmailTemplateProps = {template: EmailTemplate.PeopleWaiting, name: 'Manager', baseUrl: 'https://lexbox.example', projectName, projectCode: 'my-code', count};
  // eslint-disable-next-line @typescript-eslint/no-unnecessary-type-assertion -- as in routes/email/+server.ts
  return render(componentMap[EmailTemplate.PeopleWaiting] as unknown as Component<EmailTemplateProps>, props, 'en');
}

beforeAll(() => loadI18n('en'));

test('says how many people wait and leads to the project', () => {
  expect(renderMail(1).subject).toBe('1 person wants to join My dictionary');
  const {subject, html} = renderMail(3);
  expect(subject).toBe('3 people want to join My dictionary');
  expect(html).toContain('3 people are waiting for approval');
  expect(html).toContain('href="https://lexbox.example/project/my-code"');
  // never the link that people join with
  expect(html).not.toContain('/join');
});

test('a project name is only text', () => {
  expect(renderMail(1, 'Dictionary {draft').subject).toBe('1 person wants to join Dictionary {draft');
  expect(renderMail(1, 'A {draft} & <more>').subject).toBe('1 person wants to join A {draft} & <more>');
  expect(renderMail(1, '<a href="https://other.example">x</a>').html).not.toContain('<a href="https://other.example"');
});
