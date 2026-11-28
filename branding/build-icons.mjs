// Renders the logo SVGs to PNG with headless Chrome and packs the Windows .ico.
//   node branding/build-icons.mjs
// Outputs: branding/png/logo-<size>.png, LiveCaptionVN/LiveCaptionVN.ico,
//          browser-extension/icons/icon-<16|32|48|128>.png
import { execFileSync } from 'node:child_process';
import { copyFileSync, mkdirSync, mkdtempSync, readFileSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { pathToFileURL } from 'node:url';

const here = resolve(import.meta.dirname);
const root = resolve(here, '..');
const chrome = process.env.CHROME || 'C:/Program Files/Google/Chrome/Application/chrome.exe';
// At 32 px and below the simplified mark (three thicker bars) stays legible.
const source = size => size <= 32 ? 'logo-small.svg' : 'logo.svg';
const sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256, 512];

const work = mkdtempSync(join(tmpdir(), 'lcvn-icons-'));
mkdirSync(join(here, 'png'), { recursive: true });
for (const size of sizes) {
  const svg = source(size);
  copyFileSync(join(here, svg), join(work, svg));
  const page = join(work, `i${size}.html`);
  writeFileSync(page, `<!doctype html><body style="margin:0;background:transparent"><img src="${svg}" width="${size}" height="${size}" style="display:block">`);
  execFileSync(chrome, ['--headless=new', '--disable-gpu', '--hide-scrollbars', '--default-background-color=00000000',
    '--force-device-scale-factor=1', `--window-size=${size},${size}`, `--screenshot=${join(here, 'png', `logo-${size}.png`)}`,
    pathToFileURL(page).href], { stdio: 'ignore' });
}

// ICO with PNG-compressed entries (supported since Windows Vista).
const icoSizes = [16, 20, 24, 32, 40, 48, 64, 128, 256];
const images = icoSizes.map(size => readFileSync(join(here, 'png', `logo-${size}.png`)));
const header = Buffer.alloc(6 + 16 * images.length);
header.writeUInt16LE(0, 0); header.writeUInt16LE(1, 2); header.writeUInt16LE(images.length, 4);
let offset = header.length;
images.forEach((png, i) => {
  const at = 6 + 16 * i, size = icoSizes[i];
  header.writeUInt8(size >= 256 ? 0 : size, at); header.writeUInt8(size >= 256 ? 0 : size, at + 1);
  header.writeUInt16LE(1, at + 4); header.writeUInt16LE(32, at + 6);
  header.writeUInt32LE(png.length, at + 8); header.writeUInt32LE(offset, at + 12);
  offset += png.length;
});
writeFileSync(join(root, 'LiveCaptionVN', 'LiveCaptionVN.ico'), Buffer.concat([header, ...images]));

mkdirSync(join(root, 'browser-extension', 'icons'), { recursive: true });
for (const size of [16, 32, 48, 128])
  copyFileSync(join(here, 'png', `logo-${size}.png`), join(root, 'browser-extension', 'icons', `icon-${size}.png`));
console.log(`Rendered ${sizes.length} PNGs, LiveCaptionVN.ico (${icoSizes.length} sizes), 4 extension icons.`);
