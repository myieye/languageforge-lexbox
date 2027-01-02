/**
 * What a program can check of the label standard in AGENTS.md ("Labels"): capitals and "...".
 * Looks at translated texts: $t`...`, t`...`, gt`...` and msg`...`.
 */

const TAGS = new Set(['$t', 't', 'gt', 'msg']);

/** Names keep their capitals. Words with two capitals or a digit (USB, HTML, JSON5) do too, without being listed. */
const NAMES = ['FieldWorks', 'Lite', 'Classic', 'Lexbox', 'Google', 'Play', 'Wi-Fi'];

const LABEL_ELEMENTS = /(^button|^a|Button|Link|Anchor|Action|Cancel|Title|Tabs\.Trigger|Collapsible\.Trigger|\.Item|Sidebar\.\w+|Option|GroupHeading|GroupLabel)$/;
const LABEL_ATTRIBUTES = /^(title|tabTitle|label|aria-label|submitLabel|text|action)$/;
const LABEL_VARIABLES = /^(?!field).*(label|title)$/i; // a fieldLabel may join the names of two fields

function elementName(name) {
  return name.type === 'SvelteMemberExpressionName' ? `${elementName(name.object)}.${elementName(name.property)}` : name.name;
}

/** Whether the text is shown as a button, link, menu item, tab, title or label, or is the accessible name of one. */
function isLabel(node) {
  // A list item or button may hold a few nested elements around its text
  let elements = 0;
  for (let parent = node.parent; parent; parent = parent.parent) {
    if (elements === 0) {
      if (parent.type === 'SvelteAttribute') return LABEL_ATTRIBUTES.test(parent.key.name);
      if (parent.type === 'VariableDeclarator') return parent.id.type === 'Identifier' && LABEL_VARIABLES.test(parent.id.name);
      if (parent.type === 'Property') return LABEL_VARIABLES.test(parent.key.name ?? parent.key.value);
      if (/Function/.test(parent.type)) return false;
    }
    if (parent.type === 'SvelteElement') {
      if (LABEL_ELEMENTS.test(elementName(parent.name))) return true;
      if (++elements === 3) return false;
    }
  }
  return false;
}

/** The first word that has a capital without being a name or the start of a sentence. */
function wrongCapital(text) {
  const words = text.replace(/["“][^"“”]*["”]/g, ' x ').split(/\s+/).filter(Boolean);
  return words.find((word, i) => {
    if (i === 0 || /[.!?:]$/.test(words[i - 1])) return false;
    // Without what is around it and without 's, 'm, 've...
    const letters = word.replace(/^[^\p{L}{]+|[^\p{L}\d}]+$/gu, '').replace(/['’]\p{Ll}+$/u, '');
    return /^\p{Lu}/u.test(letters) && !NAMES.includes(letters) && !/\p{Lu}.*[\p{Lu}\d]/u.test(letters) && letters !== 'I';
  });
}

/** @type {import('eslint').Rule.RuleModule} */
export default {
  meta: {
    type: 'suggestion',
    schema: [],
    messages: {
      ellipsisCharacter: 'Write "..." as three dots.',
      dots: 'No "..." on a label, except while something runs ("Syncing..."). See "Labels" in AGENTS.md.',
      capital: 'Only the first word and names have a capital in a label: "{{word}}". See "Labels" in AGENTS.md. A name goes into NAMES in label-style.js.',
    },
  },
  create(context) {
    return {
      TaggedTemplateExpression(node) {
        if (node.tag.type !== 'Identifier' || !TAGS.has(node.tag.name)) return;
        const text = node.quasi.quasis.map(({value}) => value.cooked).join('{}');
        if (text.includes('…')) context.report({node, messageId: 'ellipsisCharacter'});
        if (!isLabel(node)) return;
        if (text.endsWith('...') && !/^\p{L}+ing\b/u.test(text)) context.report({node, messageId: 'dots'});
        const word = wrongCapital(text);
        if (word) context.report({node, messageId: 'capital', data: {word}});
      },
    };
  },
};
