import {afterEach, describe, expect, it, vi} from 'vitest';
import {hasVisibleFields, objectTemplateAreas} from './view-service.svelte';
import {isCustomView, BUILT_IN_VIEWS, FW_LITE_VIEW, FW_CLASSIC_VIEW, type View, type TypedViewField} from './view-data';
import {ViewService} from './view-service.svelte';
import {ViewBase, type ICustomView} from '$lib/dotnet-types';
import type {CustomViewService} from '$project/data/custom-view-service.svelte';
import type {CustomFieldService} from '$project/data/custom-field-service.svelte';
import {isCustomFieldId, toCustomFields, type CustomField} from './custom-fields';
import {startView} from '$lib/first-start/start-view.svelte';
import type {FieldId} from './entity-config';
import type {ProjectStorage} from '$lib/storage';

// -- Pure utility tests --

describe('hasVisibleFields', () => {
  it('returns true when at least one field is visible', () => {
    const fields: TypedViewField<FieldId>[] = [
      {fieldId: 'a' as FieldId, show: false},
      {fieldId: 'b' as FieldId, show: true},
    ];
    expect(hasVisibleFields(fields)).toBe(true);
  });

  it('returns false when no fields are visible', () => {
    const fields: TypedViewField<FieldId>[] = [
      {fieldId: 'a' as FieldId, show: false},
      {fieldId: 'b' as FieldId, show: false},
    ];
    expect(hasVisibleFields(fields)).toBe(false);
  });

  it('returns false for an empty array', () => {
    expect(hasVisibleFields([])).toBe(false);
  });
});

describe('objectTemplateAreas', () => {
  it('generates grid template areas for visible fields only', () => {
    const fields: TypedViewField<FieldId>[] = [
      {fieldId: 'word' as FieldId, show: true},
      {fieldId: 'hidden' as FieldId, show: false},
      {fieldId: 'gloss', show: true},
    ];
    expect(objectTemplateAreas(fields)).toBe('"word word word" "gloss gloss gloss"');
  });

  it('returns empty string when no fields are visible', () => {
    const fields: TypedViewField<FieldId>[] = [{fieldId: 'a' as FieldId, show: false}];
    expect(objectTemplateAreas(fields)).toBe('');
  });

  it('returns empty string for empty array', () => {
    expect(objectTemplateAreas([])).toBe('');
  });
});

describe('isCustomView', () => {
  it('returns false for built-in views', () => {
    expect(isCustomView(FW_LITE_VIEW)).toBe(false);
    expect(isCustomView(FW_CLASSIC_VIEW)).toBe(false);
  });

  it('returns true when the view is marked as custom', () => {
    const custom = {
      ...FW_LITE_VIEW,
      id: 'custom-1',
      custom: true as const,
    };
    expect(isCustomView(custom)).toBe(true);
  });
});

// -- ViewService tests --

class MockCustomViewService {
  current = $state<ICustomView[]>([]);
  constructor(views: ICustomView[] = []) {
    this.current = views;
  }
}

const mockProjectStorage = {
  currentView: {
    current: undefined,
  }
} as unknown as ProjectStorage;

function createViewService(customViews: ICustomView[] = [], customFields: CustomField[] = []): {service: ViewService, mockCustomViewService: MockCustomViewService} {
  const mockCustomViewService = new MockCustomViewService(customViews);
  return {service: new ViewService(mockCustomViewService as unknown as CustomViewService, {current: customFields} as CustomFieldService, mockProjectStorage, {persist: false}), mockCustomViewService};
}

describe('ViewService', () => {
  it('defaults to the first built-in view', () => {
    const {service} = createViewService();
    expect(service.currentView.id).toBe(BUILT_IN_VIEWS[0].id);
  });

  it('includes built-in and custom views in the views list', () => {
    const custom: ICustomView = {
      id: 'custom-1',
      name: 'My Custom View',
      base: ViewBase.FwLite,
      entryFields: [{fieldId: 'lexemeForm'}],
      senseFields: [],
      exampleFields: [],
    };
    const {service} = createViewService([custom]);
    expect(service.views.map(v => v.id)).toContain('custom-1');
    expect(service.views.map(v => v.id)).toContain(ViewBase.FwLite);
  });

  it('shows custom fields: all in Classic, those with text in Lite, and the saved ones in a custom view', () => {
    const fields = toCustomFields(['a', 'b', 'c', 'notSynced'].map(id =>
      ({id, class: 'LexSense', type: 'String', name: id, label: id, wsSelector: -1, valuesAreSynced: id !== 'notSynced'})));
    const {service} = createViewService([{
      id: 'custom-1', name: 'View', base: ViewBase.FieldWorks, entryFields: [], exampleFields: [],
      senseFields: ['custom-c', 'gloss', 'custom-gone', 'custom-notSynced', 'custom-a'].map(fieldId => ({fieldId})),
    }], fields);
    const custom = service.views.map(view => view.senseFields.filter(f => isCustomFieldId(f.fieldId)));
    const shown = custom.map(view => view.filter(f => f.show).map(f => f.fieldId));
    expect(shown).toEqual([['custom-a', 'custom-b', 'custom-c'], ['custom-a', 'custom-b', 'custom-c'], ['custom-c', 'custom-a']]);
    expect(custom.map(view => view.some(f => f.onlyWithText))).toEqual([true, false, false]);
    expect(service.views.flatMap(view => [...view.entryFields, ...view.exampleFields]).some(f => isCustomFieldId(f.fieldId))).toBe(false);
  });

  it('selectView selects a view from the list by ID', () => {
    const {service} = createViewService();
    service.selectView(ViewBase.FieldWorks);
    expect(service.currentView.id).toBe(ViewBase.FieldWorks);
  });

  it('selectView with unknown ID throw', () => {
    const {service} = createViewService();
    expect(() => service.selectView('nonexistent')).toThrow();
  });

  it('overrideView sets a transient synthetic view', () => {
    const {service} = createViewService();
    const syntheticView: View = {
      ...FW_LITE_VIEW,
      name: 'Override',
      entryFields: FW_LITE_VIEW.entryFields.filter(f => f.fieldId === 'lexemeForm'),
      senseFields: [],
      exampleFields: [],
    };

    service.overrideView(syntheticView);
    expect(service.currentView.name).toBe('Override');
    expect(service.currentView.entryFields).toHaveLength(1);
    expect(service.currentView.entryFields[0].fieldId).toBe('lexemeForm');
  });

  it('selectView clears a previous override', () => {
    const {service} = createViewService();
    service.overrideView({...FW_LITE_VIEW, name: 'Override'});
    expect(service.currentView.name).toBe('Override');

    service.selectView(ViewBase.FieldWorks);
    expect(service.currentView.id).toBe(ViewBase.FieldWorks);
    expect(service.currentView.name).toBe('FieldWorks Classic');
  });

  it('rootView reflects the base of the current view', () => {
    const custom: ICustomView = {
      id: 'custom-1',
      name: 'My Custom View',
      base: ViewBase.FwLite,
      entryFields: [{fieldId: 'lexemeForm'}],
      senseFields: [],
      exampleFields: [],
    };
    const {service} = createViewService([custom]);

    service.selectView(ViewBase.FwLite);
    expect(service.rootView.id).toBe(ViewBase.FwLite);

    service.selectView(ViewBase.FieldWorks);
    expect(service.rootView.id).toBe(ViewBase.FieldWorks);

    service.selectView('custom-1');
    expect(service.rootView.id).toBe(ViewBase.FwLite);

  });

  it('deleting the currently selected custom view reverts to the first built-in view', () => {
    const custom: ICustomView = {
      id: 'custom-1',
      name: 'My Custom View',
      base: ViewBase.FieldWorks,
      entryFields: [{fieldId: 'lexemeForm'}],
      senseFields: [],
      exampleFields: [],
    };
    const {service, mockCustomViewService} = createViewService([custom]);
    service.selectView(custom.id);
    expect(service.currentView.id).toBe(custom.id);

    // Simulate deletion by clearing reactive custom views; currentView falls back to views[0]
    mockCustomViewService.current = [];
    expect(service.currentView.id).toBe(BUILT_IN_VIEWS[0].id);
  });

  describe('with the view that somebody chose to start with', () => {
    function openWith(ownChoice: string): ViewService {
      vi.spyOn(startView, 'view', 'get').mockReturnValue(ViewBase.FieldWorks);
      const storage = {currentView: {current: ownChoice, set: vi.fn()}} as unknown as ProjectStorage;
      return new ViewService(new MockCustomViewService() as unknown as CustomViewService, {current: [] as CustomField[]} as CustomFieldService, storage);
    }
    afterEach(() => void vi.restoreAllMocks());

    it('opens a project where nothing was chosen in it', () => {
      expect(openWith('').currentView.id).toBe(ViewBase.FieldWorks);
    });

    it('opens a project in the view that was chosen there', () => {
      expect(openWith(ViewBase.FwLite).currentView.id).toBe(ViewBase.FwLite);
    });

    it('takes a view that is picked anywhere as the answer, but not one that isn\'t kept', () => {
      const answer = vi.spyOn(startView, 'answer').mockResolvedValue();
      createViewService().service.selectView(ViewBase.FieldWorks);
      expect(answer).not.toHaveBeenCalled();
      openWith('').selectView(ViewBase.FieldWorks);
      expect(answer).toHaveBeenCalledWith(FW_CLASSIC_VIEW);
    });
  });
});
