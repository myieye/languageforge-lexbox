# devicelang
- PR #323 claude/device-language 3a6e9d26d; CI 52639553651 (FwLite), 52639553633 (UI)
- claude/lab-device-language-on-everything 3e1b4d28a; CI 52639916064
- Empty texts: develop 565/1120 (49% done), everything 1107/1683 (34%). Same for all seven languages.
- Auto start at >= 90% (vite-plugin-translated-locales.ts), so nobody gets it today.
- Stored 'en' is always a real choice, in every version since March 2025.
- FwLiteWeb alone uses a random port: choice was lost each start; now also in host preferences.
- Open: navigator.languages in Windows WebView2 may be en-US whatever Windows says (old reports). Needs a non-English Windows.
- Merge clash: i18n/index.ts, take ours + `document.documentElement.lang = lang` after locale.set; faq.md keep both.
- Embedded viewer in the Lexbox website: does not exist in the code.
