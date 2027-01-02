import {beforeAll, describe, expect, it} from 'vitest';
import {loadI18n, LOCALE_CONTEXT_KEY} from '$lib/i18n';
import {render} from 'svelte/server';
import {readable} from 'svelte/store';
import ResetWarnings from './ResetWarnings.svelte';

describe('ResetWarnings', () => {
  beforeAll(() => loadI18n());

  function renderWarnings(usesFwLite: boolean): string {
    return render(ResetWarnings, {
      props: { usesFwLite },
      context: new Map([[LOCALE_CONTEXT_KEY, readable('en')]]),
    }).body;
  }

  it('warns about older backups if the project is used in FieldWorks Lite', () => {
    expect(renderWarnings(true)).toContain('Only restore a backup that was made after the last FieldWorks Lite sync.');
  });

  it('only mentions Language Forge for other projects', () => {
    const html = renderWarnings(false);
    expect(html).not.toContain('FieldWorks Lite');
    expect(html).toContain('Language Forge');
  });
});
