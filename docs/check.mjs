// Checks the page without a browser: node docs/check.mjs
import assert from 'node:assert';
import { existsSync, readFileSync } from 'node:fs';
import { FACES } from './glyphs.js';
import { LINES, LENGTH, BEATS } from './song.js';

const here = name => new URL(name, import.meta.url), page = readFileSync(here('index.html'), 'utf8');
for (const [, file] of page.matchAll(/(?:src|href)="(?!https?:|#)([^"]+)"/g)) assert(existsSync(here(file)), `index.html points to ${file}, which isn't there`);

assert.equal(BEATS.length, Math.round(LENGTH * 50), 'the beat is as long as the song');
let last = 0;
for (const [, words] of LINES) for (const [text, start, end] of words) {
  assert(start >= last - 1e-6 && end > start && end <= LENGTH, `"${text}" is sung out of turn`);
  last = start;
  const bare = text.replace(/[,.!?]+$/, '');   // any line can be shown in any style, and a letter that is missing would leave a gap
  for (const [face, form] of [['sans', text], ['sans', text.toLowerCase()], ['semi', text.toLowerCase()], ['bodoni', text], ['paci', text], ['cooper', text], ['poster', bare.toUpperCase()], ['arch', bare.toLowerCase()], ['arch', bare.toUpperCase()], ['type', bare.toLowerCase()]])
    for (const letter of form) assert(FACES[face].g[letter], `${face} has no "${letter}", for "${text}"`);
}
console.log('The page is whole.');
