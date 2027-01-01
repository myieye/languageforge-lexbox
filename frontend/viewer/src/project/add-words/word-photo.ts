import {generatedPictureFilename, isSupportedImageType, pictureExtension} from '$lib/entry-editor/field-editors/picture-formats';

const MAX_BYTES = 5 * 1024 * 1024;
const MAX_SIDE = 2048;

/** A photo with its own name, and small enough to be saved: nobody should have to read why it wasn't. */
export async function prepareWordPhoto(file: File): Promise<File> {
  if (isSupportedImageType(file) && file.size <= MAX_BYTES) {
    return new File([file], generatedPictureFilename(pictureExtension(file.type, file.name)), {type: file.type});
  }
  const bitmap = await createImageBitmap(file);
  const scale = Math.min(1, MAX_SIDE / Math.max(bitmap.width, bitmap.height));
  const canvas = new OffscreenCanvas(bitmap.width * scale, bitmap.height * scale);
  canvas.getContext('2d')!.drawImage(bitmap, 0, 0, canvas.width, canvas.height);
  bitmap.close();
  const blob = await canvas.convertToBlob({type: 'image/jpeg', quality: 0.9});
  return new File([blob], generatedPictureFilename('jpg'), {type: blob.type});
}
