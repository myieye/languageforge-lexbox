import {crc32, deflateSync} from 'node:zlib';
import {randomBytes} from 'node:crypto';
import {expect, type Page} from '@playwright/test';

/** A PNG of random grey dots, so that no two are the same file */
export function picture(size: number): Buffer {
  const header = Buffer.alloc(13);
  header.writeUInt32BE(size, 0);
  header.writeUInt32BE(size, 4);
  header[8] = 8; // bits per pixel, and colour type 0 is grey
  const rows = Array.from({length: size}, () => Buffer.concat([Buffer.from([0]), randomBytes(size)]));
  return Buffer.concat([
    Buffer.from('\x89PNG\r\n\x1a\n', 'latin1'),
    chunk('IHDR', header), chunk('IDAT', deflateSync(Buffer.concat(rows))), chunk('IEND', Buffer.alloc(0)),
  ]);
}

function chunk(type: string, data: Buffer): Buffer {
  const typed = Buffer.concat([Buffer.from(type, 'latin1'), data]);
  const [length, checksum] = [Buffer.alloc(4), Buffer.alloc(4)];
  length.writeUInt32BE(data.length);
  checksum.writeUInt32BE(crc32(typed));
  return Buffer.concat([length, typed, checksum]);
}

/** Five seconds of quiet noise as a WAV file */
export function recording(): Buffer {
  const samples = randomBytes(5 * 8000).map(s => 124 + s % 8);
  const header = Buffer.alloc(44);
  header.write('RIFF', 0);
  header.writeUInt32LE(36 + samples.length, 4);
  header.write('WAVEfmt ', 8);
  header.writeUInt32LE(16, 16);
  header.writeUInt16LE(1, 20); // PCM
  header.writeUInt16LE(1, 22); // mono
  header.writeUInt32LE(8000, 24);
  header.writeUInt32LE(8000, 28);
  header.writeUInt16LE(1, 32);
  header.writeUInt16LE(8, 34);
  header.write('data', 36);
  header.writeUInt32LE(samples.length, 40);
  return Buffer.concat([header, samples]);
}

/** The pictures of the open word's first meaning */
function pictures(page: Page) {
  return page.locator('[data-field-id="pictures"]').first();
}

export async function addPicture(page: Page, content: Buffer): Promise<void> {
  await pictures(page).locator('input[type="file"]').setInputFiles({name: 'photo.png', mimeType: 'image/png', buffer: content});
  const dialog = page.getByRole('dialog');
  await dialog.getByRole('button', {name: 'Add picture'}).click();
  await expect(dialog).toHaveCount(0);
}

/** Waits until all pictures really show, each recognized by its width */
export async function expectPictures(page: Page, widths: number[]): Promise<void> {
  await expect.poll(async () => {
    const load = pictures(page).getByRole('button', {name: 'Load picture'}).first();
    if (await load.isVisible()) await load.click();
    return pictures(page).locator('img').evaluateAll(images => images.map(i => (i as HTMLImageElement).naturalWidth));
  }).toEqual(widths);
}
