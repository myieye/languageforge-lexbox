import adapter from '@sveltejs/adapter-node';
import { vitePreprocess } from '@sveltejs/vite-plugin-svelte';

// Svelte 5.62 calls these deprecated. They still work, and a few hundred of them would hide every other warning.
const deprecatedSyntax = new Set(['const_tag_deprecated', 'class_directive_deprecated', 'let_directive_deprecated', 'action_deprecated']);

/** @type {import('@sveltejs/kit').Config} */
const config = {
  compilerOptions: {
    warningFilter: (warning) => warning.code != 'element_invalid_self_closing_tag' && !deprecatedSyntax.has(warning.code),
  },
  onwarn: (warning, handler) => {
    // eslint-plugin-svelte needs its own warning filter, duplicating the one from compilerOptions
    if (warning.code == 'element_invalid_self_closing_tag' || deprecatedSyntax.has(warning.code)) return;
    handler(warning);
  },
  kit: {
    version: {
      pollInterval: 0,
    },
    adapter: adapter({
      precompress: true
    }),
  },
  preprocess: [
    vitePreprocess({
      script: true,
      postcss: true
    })
  ],
};

export default config;
