import type {ILanguageSuggestion} from '$lib/dotnet-types';

const languages: ILanguageSuggestion[] = [
  {code: 'seh', name: 'Sena', country: 'Mozambique', moreCountries: 0},
  {code: 'swk', name: 'Sena, Malawi', country: 'Malawi', moreCountries: 0},
  {code: 'pt', name: 'Portuguese', country: 'Brazil', moreCountries: 12},
  {code: 'de', name: 'German, Standard', country: 'Germany', moreCountries: 30},
];

/** A few of the languages that .NET knows */
export function searchDemoLanguages(query: string): ILanguageSuggestion[] {
  const text = query.trim().toLowerCase();
  return text ? languages.filter(l => l.code === text || l.name.toLowerCase().includes(text)) : [];
}
