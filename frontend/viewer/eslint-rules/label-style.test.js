import {afterAll, describe, it} from 'vitest';
import {RuleTester} from 'eslint';
import rule from './label-style.js';
import svelteParser from 'svelte-eslint-parser';

RuleTester.afterAll = afterAll;
RuleTester.describe = describe;
RuleTester.it = it;

const svelte = new RuleTester({languageOptions: {parser: svelteParser}});

svelte.run('label-style in components', rule, {
  valid: [
    '<Button>{$t`Add meaning`}</Button>',
    '<Button>{pt($t`Add sense`, $t`Add meaning`, view)}</Button>',
    '<Button><span>{$t`Open in FieldWorks`}</span></Button>',
    '<Button>{$t`Paste HTML`}</Button>',
    '<Button>{$t`Go to "To check"`}</Button>',
    '<Button>{busy ? $t`Syncing...` : $t`Sync now`}</Button>',
    '<Button>{$t`Open in ${plugin.name}`}</Button>',
    '<Button title={$t`This plugin can make changes. Click to make it ask.`} />',
    "<Button>{$t`What I'm doing in Lexbox's help`}</Button>",
    // Not labels
    '<p>{$t`Loading Dictionaries...`}</p>',
    '<Input placeholder={$t`Find word...`} />',
    '<Button onclick={() => notify($t`Saved in Dictionaries`)}>{$t`Save`}</Button>',
    '<Button>Not Translated...</Button>',
  ],
  invalid: [
    {code: '<Button>{$t`Add Meaning`}</Button>', errors: [{messageId: 'capital', data: {word: 'Meaning'}}]},
    {code: '<Button>{pt($t`Add sense`, $t`Add Meaning`, view)}</Button>', errors: [{messageId: 'capital'}]},
    {code: '<ResponsiveMenu.Item><Icon /><span>{$t`Delete Word`}</span></ResponsiveMenu.Item>', errors: [{messageId: 'capital'}]},
    {code: '<Dialog.Title>{$t`New Custom view`}</Dialog.Title>', errors: [{messageId: 'capital'}]},
    {code: '<XButton aria-label={$t`Clear Filter`} />', errors: [{messageId: 'capital'}]},
    {code: '<script>const title = $derived($t`Add Picture`);</script>', errors: [{messageId: 'capital'}]},
    {code: "<Button>{$t`See the Word's history`}</Button>", errors: [{messageId: 'capital', data: {word: "Word's"}}]},
    {code: '<Button>{$t`Merge with...`}</Button>', errors: [{messageId: 'dots'}]},
    {code: '<AddDialog title={$t`Add ${name}...`} />', errors: [{messageId: 'dots'}]},
    {code: '<Button>{$t`Sync With...`}</Button>', errors: [{messageId: 'dots'}, {messageId: 'capital'}]},
    {code: '<p>{$t`Loading…`}</p>', errors: [{messageId: 'ellipsisCharacter'}]},
  ],
});

new RuleTester().run('label-style in modules', rule, {
  valid: ['const toast = {label: gt`Try again`, message: gt`Saved in Dictionaries...`}', 'const labels = {label: msg`Part of speech`}'],
  invalid: [
    {code: 'const toast = {label: gt`Try Again`}', errors: [{messageId: 'capital'}]},
    {code: 'const message = gt`Opening…`', errors: [{messageId: 'ellipsisCharacter'}]},
  ],
});
