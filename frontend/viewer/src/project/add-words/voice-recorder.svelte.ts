import {onDestroy} from 'svelte';
import {useEventListener} from 'runed';
import {logError} from '$lib/errors/global-errors';
import type {AddedWord, AddedWords} from './added-words.svelte';

export const MAX_SECONDS = 60;

/** Records one word at a time. Whatever interrupts it ends the recording and keeps it. */
export class VoiceRecorder {
  state = $state<'idle' | 'starting' | 'recording'>('idle');
  /** 0 to 1, so that the button can move with the voice */
  level = $state(0);
  seconds = $state(0);
  blocked = $state(false);
  #recorder: MediaRecorder | undefined;
  #cancelled = false;

  constructor(private readonly words: AddedWords, private readonly onRecorded: (word: AddedWord) => void) {
    // A phone call or another app hides the page
    useEventListener(() => document, 'visibilitychange', () => { if (document.hidden) this.stop(); });
    useEventListener(() => window, 'pagehide', () => this.stop());
    onDestroy(() => this.stop());
  }

  toggle(): void {
    if (this.state === 'idle') void this.words.capture(() => this.#start());
    else this.stop();
  }

  stop(): void {
    this.#cancelled = true; // while the microphone is still starting
    if (this.#recorder?.state === 'recording') this.#recorder.stop();
  }

  async #start(): Promise<void> {
    this.state = 'starting';
    this.#cancelled = false;
    let stream: MediaStream;
    try {
      stream = await navigator.mediaDevices.getUserMedia({audio: true});
    } catch {
      this.blocked = true;
      this.state = 'idle';
      return;
    }
    this.blocked = false;
    const release = () => stream.getTracks().forEach(track => track.stop());
    if (this.#cancelled) {
      release();
      this.state = 'idle';
      return;
    }
    try {
      await this.#record(stream, release);
    } catch (error) {
      release();
      this.#recorder = undefined;
      this.state = 'idle';
      throw error;
    }
  }

  /** Ends when the recording does */
  #record(stream: MediaStream, release: () => void): Promise<void> {
    const recorder = this.#recorder = new MediaRecorder(stream);
    const meter = levelMeter(stream);
    let startedAt = Date.now();
    const recording = this.words.beginRecording(recorder.mimeType || 'audio/webm');
    let end!: () => void;
    const ended = new Promise<void>(resolve => (end = resolve));
    recorder.onstart = () => {
      startedAt = Date.now();
      this.seconds = 0;
      this.state = 'recording';
    };
    recorder.ondataavailable = ({data}) => recording.add(data);
    // Also when the system takes the microphone away
    recorder.onstop = () => {
      const milliseconds = Date.now() - startedAt;
      clearInterval(timer);
      meter?.close();
      release();
      this.#recorder = undefined;
      this.state = 'idle';
      this.level = 0;
      const word = recording.end(milliseconds);
      end();
      if (word) this.onRecorded(word);
    };
    recorder.start(1000);
    const timer = setInterval(() => {
      this.level = meter?.level() ?? 0;
      this.seconds = (Date.now() - startedAt) / 1000;
      if (this.seconds >= MAX_SECONDS) this.stop();
    }, 80);
    return ended;
  }
}

/** Only for the eye: without it, recording works all the same */
function levelMeter(stream: MediaStream) {
  try {
    const context = new AudioContext();
    const analyser = context.createAnalyser();
    context.createMediaStreamSource(stream).connect(analyser);
    const samples = new Uint8Array(analyser.fftSize);
    return {
      level() {
        analyser.getByteTimeDomainData(samples);
        return Math.min(1, Math.max(...samples.map(sample => Math.abs(sample - 128))) / 64);
      },
      close: () => void context.close(),
    };
  } catch (error) {
    logError(error);
    return undefined;
  }
}
