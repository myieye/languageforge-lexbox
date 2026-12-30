import type {ICreateEntryOptions} from '$lib/dotnet-types';

// Mirrors the C# CreateEntryOptions presets (MiniLcm/CreateEntryOptions.cs).
export const createEntryOptions: Record<'asIs' | 'withMainPublication' | 'restore', ICreateEntryOptions> = {
  asIs: {includeComplexFormsAndComponents: true, autoAddMainPublication: false},
  withMainPublication: {includeComplexFormsAndComponents: true, autoAddMainPublication: true},
  restore: {includeComplexFormsAndComponents: true, autoAddMainPublication: false, leaveOutExistingParts: true},
};
