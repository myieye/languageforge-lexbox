import {defineConfig, mergeConfig, type Plugin, type UserConfig} from 'vite';
import base from './vite.config';

/** Where the page isn't allowed to change its URL, the router keeps the location in memory */
const routerWithoutUrl: Plugin = {
  name: 'router-without-url',
  enforce: 'pre',
  transform(code, id) {
    if (!id.includes('svelte-routing/src/history.js')) return;
    const source = 'canUseDOM() ? window : createMemorySource()';
    if (!code.includes(source)) throw new Error('svelte-routing has changed');
    return code.replace(source, 'window.mergeLabUrl ? createMemorySource(window.mergeLabUrl) : window');
  },
};

/** Builds the merge prototype as one page that works from any folder: vite build -c vite.config.merge-lab.ts */
export default defineConfig((env) => {
  const {build: _, ...rest} = (base as (env: {command: string; mode: string}) => UserConfig)(env);
  return mergeConfig(rest, {
    base: './',
    publicDir: false,
    plugins: [routerWithoutUrl],
    build: {
      outDir: 'dist-merge-lab', emptyOutDir: true, minify: false, modulePreload: false, chunkSizeWarningLimit: 20000,
      rollupOptions: {
        input: ['merge-lab.html'],
        output: {format: 'iife', inlineDynamicImports: true, entryFileNames: 'merge-lab.js', assetFileNames: '[name][extname]'},
      },
    },
  });
});
