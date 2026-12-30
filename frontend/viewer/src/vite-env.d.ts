/// <reference types="svelte" />
/// <reference types="vite/client" />

/** See vite-plugin-translated-locales.ts */
declare module 'virtual:translated-locales' {
  const translatedLocales: Record<string, number>;
  export default translatedLocales;
}
