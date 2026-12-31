import type {IEntry, IMiniLcmJsInvokable} from '$lib/dotnet-types';
import {TASK_SORT, TasksService, type Task} from './tasks-service';

/**
 * How many subjects (senses, examples or entries) a round can still fill from `first` to the end of the task's list, at most `max`.
 * Next only moves down the list, so what is above `first` doesn't count.
 */
export async function subjectsFrom(api: IMiniLcmJsInvokable, task: Task, first: IEntry, max: number): Promise<number> {
  const query = {
    offset: 0,
    count: max,
    filter: {gridifyFilter: task.gridifyFilter},
    order: {field: TASK_SORT.field, writingSystem: 'default', ascending: true},
  };
  const offset = Math.max(0, await api.getEntryIndex(first.id, undefined, query));
  const entries = await api.getEntries({...query, offset});
  // every listed entry has at least one
  if (entries.length >= max) return max;
  const subjects = entries.reduce((sum, entry) => sum + TasksService.subjects(task, entry).length, 0);
  return Math.min(max, subjects);
}
