# Example words of the semantic domains

`example-words.en.json` holds the English example words of the standard semantic domains, by domain id. The words were developed by Ron Moe and SIL International, see [semdom.org](https://semdom.org). They are licensed under [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/), not under the MIT license of the rest of this repository.

We changed two things:

- Words are grouped by domain instead of by question, and repeated words are left out.
- Slurs against people are left out. `generate-semantic-domain-words.js` lists them.

To regenerate the file from the `SemDom.xml` in the SIL.LCModel NuGet package, run this in `frontend/viewer`:

```bash
node generate-semantic-domain-words.js ~/.nuget/packages/sil.lcmodel/<version>/contentFiles/Templates/SemDom.xml
```

# Questions of the semantic domains (experiment)

`questions.en.json` holds the English questions of the same domains, from the same `SemDom.xml`, with the same credit and license as the example words (Ron Moe and SIL, CC BY-SA 4.0). Only the numbers before the questions were removed. `generate-lab-domains.js` writes it. Translations are left out, because their license isn't stated.
