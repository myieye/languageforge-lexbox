import {beforeEach, describe, expect, it, vi} from 'vitest';

import type {IFwEvent} from '$lib/dotnet-types/generated-types/FwLiteShared/Events/IFwEvent';
import {FwEventType} from '$lib/dotnet-types/generated-types/FwLiteShared/Events/FwEventType';
import {EventBus} from './event-bus';

interface Read {
  number: number;
  answer: (events: IFwEvent[]) => void;
  fail: (error: Error) => void;
}

let reads: Read[];
vi.mock('$lib/services/service-provider', () => ({
  useService: () => ({
    nextEventsAsync: (number: number) => new Promise<IFwEvent[]>((answer, fail) => reads.push({number, answer, fail})),
  }),
}));

const blazorOnConnectionUp = vi.fn();
let received: string[];

function startEventBus() {
  new EventBus().onEvent(event => received.push((event as unknown as {name: string}).name));
}

function event(name: string): IFwEvent {
  return {type: FwEventType.UserNotification, isGlobal: true, name} as IFwEvent;
}

function settle() {
  return new Promise(resolve => setTimeout(resolve, 5));
}

function reconnect() {
  window.Blazor!.defaultReconnectionHandler!.onConnectionUp();
}

describe('EventBus', () => {
  beforeEach(() => {
    reads = [];
    received = [];
    blazorOnConnectionUp.mockClear();
    window.Blazor = {defaultReconnectionHandler: {onConnectionUp: blazorOnConnectionUp}};
  });

  it('numbers its reads, so the backend can tell a repeated one from the next', async () => {
    startEventBus();
    reads[0].answer([event('a')]);
    await settle();
    expect(reads.map(r => r.number)).toEqual([1, 2]);
    expect(received).toEqual(['a']);
  });

  it('repeats the unanswered read after a reconnect and carries on from there', async () => {
    startEventBus();
    reads[0].answer([event('a')]);
    await settle();

    reconnect();
    expect(blazorOnConnectionUp).toHaveBeenCalledOnce();
    expect(reads.map(r => r.number)).toEqual([1, 2, 2]);

    reads[2].answer([event('missed')]);
    await settle();
    expect(reads.map(r => r.number)).toEqual([1, 2, 2, 3]);
    reads[3].answer([event('later')]);
    await settle();
    expect(received).toEqual(['a', 'missed', 'later']);
  });

  it('ignores the read from before a reconnect, whatever it answers', async () => {
    startEventBus();
    reconnect();
    reconnect();
    reads[0].answer([]);
    reads[1].answer([event('also sent to the newest read')]);
    await settle();
    expect(received).toEqual([]);
    expect(reads).toHaveLength(3);

    reads[2].answer([event('b')]);
    await settle();
    expect(received).toEqual(['b']);
    expect(reads.map(r => r.number)).toEqual([1, 1, 1, 2]);
  });

  it('skips a read that failed, so one bad event is not asked for forever', async () => {
    vi.useFakeTimers();
    try {
      startEventBus();
      reads[0].fail(new Error('test: unreadable event'));
      await expect(vi.advanceTimersByTimeAsync(1)).rejects.toThrow('test: unreadable event');
      await vi.advanceTimersByTimeAsync(1000);
      expect(reads.map(r => r.number)).toEqual([1, 2]);
    } finally {
      vi.useRealTimers();
    }
  });

  it('works where the backend is in-process, without a connection to lose', async () => {
    window.Blazor = {};
    startEventBus();
    reads[0].answer([event('a')]);
    await settle();
    expect(received).toEqual(['a']);
  });
});
