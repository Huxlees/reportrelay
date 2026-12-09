import { readFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { dirname, resolve } from 'node:path';
import { tmpdir } from 'node:os';
import sharp from 'sharp';
import { createWorker, OEM, PSM } from 'tesseract.js';

const require = createRequire(import.meta.url);
let image;
try {
  const input = readFileSync(0);
  const decoder = sharp(input, { limitInputPixels: 12_000_000, failOn: 'error' });
  const { format, width, height, pages } = await decoder.metadata();
  if (!['png', 'jpeg'].includes(format) || width < 200 || height < 200 || (pages ?? 1) !== 1) {
    throw new Error('Expected one JPEG or PNG report image at least 200 × 200 pixels.');
  }
  image = await decoder.rotate().resize({ width: 1700, height: 2200, fit: 'inside' })
    .flatten({ background: '#fff' }).png().toBuffer();
} catch {
  process.stdout.write(JSON.stringify({ invalid: true }));
  process.exit(0);
}

let worker;
let result;
try {
  const modelPath = resolve(dirname(require.resolve('@tesseract.js-data/eng/package.json')), '4.0.0_best_int');
  worker = await createWorker('eng', OEM.LSTM_ONLY, { langPath: modelPath, cachePath: tmpdir() });
  await worker.setParameters({ tessedit_pageseg_mode: PSM.SINGLE_BLOCK, preserve_interword_spaces: '1' });
  const { data } = await worker.recognize(image);
  result = { text: data.text.slice(0, 16000) };
} catch {
  result = { unavailable: true };
} finally {
  if (worker) await worker.terminate();
}
process.stdout.write(JSON.stringify(result));
