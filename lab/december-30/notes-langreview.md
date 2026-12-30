# langreview: my own risk list (written after the code, before the tests and description)
1 WebView2 navigator.languages follows the app language, not Windows. 2 Preference read hangs -> blank app (top-level await). 3 localStorage throws (blocked) -> no start / host write skipped.
4 Old localStorage on a reused port beats a newer host choice. 5 Remote browser writes/reads the host's choice. 6 Failed write -> unhandled rejection. 7 Script/region mapping, bad tags, empty list. 8 Share counts plural/obsolete/fuzzy wrong.
9 Service not there yet when main.ts runs. 10 .po chunk fails -> no start. 11 Flip under 90%. 12 Several windows. 13 Way back for someone who can't read it. 14 locale also used for data (sorting, dates)?
# Evidence for Windows (public sources read)
- MAUI WebView2WebViewManager.cs: creates an environment with args.EnvironmentOptions, then calls EnsureCoreWebView2Async() WITHOUT it, so WinUI makes its own.
- microsoft-ui-xaml WebView2.cpp (1.8-stable and main): options.Language = ApplicationLanguages::Languages()[0] (one language, limited to those the package declares).
- WebView2Feedback 1162: Language only counts when the user data folder is first made; Microsoft saw navigator.language stay en-us. Docs: no default stated. tauri 2735: ["en-US","en"] on an Arabic Windows.
- No Photino in the code; FwLiteWeb opens the system browser. => host passes languages on Windows only.
- .NET CultureInfo.CurrentUICulture on Windows = GetUserPreferredUILanguages = the display language. Android WebView: LocaleList.getDefault() (follows per-app language). WebKit: CFLocaleCopyPreferredLanguages, only the first is exposed. Both fine, no change.
# Decisions
- FwLiteConfig.UiLanguage set on Windows only, put before navigator.languages. Not in FwLiteWeb (browser may be on another machine).
- Flipping: remember the automatically started language, keep while >= 50%. Host read gets a time limit. Unknown local value must not hide the host's choice.
- 651b35e0c committed: UiLanguage, 50% stay, timeouts, blocked storage. 9 undo checks each fail a test. 5 UI tests + real FwLiteWeb (FwLite__UiLanguage=fr, browser en-US) pass.
- Port 5392 belongs to another helper; mine 5493/5391.
- Final heads: #323 ebd4e46be, lab ade11f81a. Devin on 651b35e0c: 1 finding (Storybook), fixed. CI: 52642982525, 52642982469, lab 52642987227, platforms 52642151774 (651b35e0c).
