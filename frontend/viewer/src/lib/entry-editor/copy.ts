import type {WritableDeep} from 'type-fest';

export function copy<T>(value: T): WritableDeep<T> {
  return JSON.parse(JSON.stringify(value)) as WritableDeep<T>;
}
