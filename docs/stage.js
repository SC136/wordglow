// WordGlow's styles, colours and lights, drawn on a canvas for the website.
// Every frame is worked out from the song's time alone, so any moment can be shown at once.
import { FACES } from './glyphs.js';

export const clamp = (x, low = 0, high = 1) => Math.min(high, Math.max(low, x));
export const smooth = x => (x = clamp(x), x * x * (3 - 2 * x));
const TAU = Math.PI * 2;
const { abs, sin, cos, exp, min, max, sqrt, hypot, round, ceil, floor } = Math;

/** Ease-out that overshoots a little and settles: for things that land. */
const back = x => (x = clamp(x) - 1, 1 + 2.7 * x * x * x + 1.7 * x * x);

/** How far a spring has come, so many seconds after it was let go: past the mark, back, and still. */
const spring = (stiffness, damping) => {
  const a = damping / 2, w = sqrt(stiffness - a * a);
  return since => since <= 0 ? 0 : 1 - exp(-a * since) * (cos(w * since) + a / w * sin(w * since));
};
/** Where a value on a spring is, given its targets as [from when, value]. Springs add up, so no frame depends on the one before. */
const follow = (pull, targets, t) => targets.reduce((v, [at, to], k) => k ? v + (to - targets[k - 1][1]) * pull(t - at) : to, 0);

/** The same series of numbers from 0 to 1 for the same seed. */
const dice = seed => () => {
  seed = seed + 0x6D2B79F5 | 0;
  let x = Math.imul(seed ^ seed >>> 15, 1 | seed);
  x = x + Math.imul(x ^ x >>> 7, 61 | x) ^ x;
  return ((x ^ x >>> 14) >>> 0) / 4294967296;
};

export function sheet(w, h, options) {
  const canvas = document.createElement('canvas');
  canvas.width = max(1, ceil(w)); canvas.height = max(1, ceil(h));
  return canvas.getContext('2d', options);
}

// ---------------------------------------------------------------- colour

const hex = h => [1, 3, 5].map(i => parseInt(h.slice(i, i + 2), 16));
export const css = ([r, g, b], alpha = 1) => `rgba(${round(r)},${round(g)},${round(b)},${clamp(alpha).toFixed(3)})`;
export const mix = (a, b, t) => a.map((v, i) => v + (b[i] - v) * clamp(t));
const WHITE = [255, 255, 255], BLACK = [0, 0, 0];

let palettes = 0;
export const palette = (accent, second, text, ink, field) => ({ id: palettes++, accent, second, text, ink, field });
const own = (accent, second, text, ink, ...field) => palette(hex(accent), hex(second), hex(text), hex(ink), field.map(([h, x, y]) => [hex(h), x, y]));

// Colours are mixed in OKLab, where blue into orange passes through a clean rose instead of grey.
function toLab([r, g, b]) {
  [r, g, b] = [r, g, b].map(v => (v /= 255) <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4);
  const l = Math.cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b), m = Math.cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b), s = Math.cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);
  return [0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s, 1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s, 0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s];
}
const GAMMA = Uint8ClampedArray.from({ length: 4097 }, (_, i) => 255 * (i / 4096 <= 0.0031308 ? 12.92 * i / 4096 : 1.055 * (i / 4096) ** (1 / 2.4) - 0.055));
/** Writes an OKLab colour as red, green and blue bytes. */
function fromLab(L, A, B, to, at) {
  let l = L + 0.3963377774 * A + 0.2158037573 * B, m = L - 0.1055613458 * A - 0.0638541728 * B, s = L - 0.0894841775 * A - 1.2914855480 * B;
  l *= l * l; m *= m * m; s *= s * s;
  to[at] = GAMMA[clamp(4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s) * 4096 | 0];
  to[at + 1] = GAMMA[clamp(-1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s) * 4096 | 0];
  to[at + 2] = GAMMA[clamp(-0.0041960863 * l - 0.7034186147 * m + 1.7076147010 * s) * 4096 | 0];
}

function toHsl(r, g, b) {
  r /= 255; g /= 255; b /= 255;
  const top = max(r, g, b), low = min(r, g, b), d = top - low, l = (top + low) / 2;
  if (d < 1e-9) return [0, 0, l];
  const h = top === r ? (g - b) / d : top === g ? (b - r) / d + 2 : (r - g) / d + 4;
  return [(h * 60 + 360) % 360, min(1, d / (1 - abs(2 * l - 1))), l];
}
function hsl(h, s, l) {
  const f = n => { const k = (n + (h % 360 + 360) % 360 / 30) % 12; return 255 * (l - s * min(l, 1 - l) * max(-1, min(k - 3, 9 - k, 1))); };
  return [f(0), f(8), f(4)];
}

/**
 * Colours from an album cover, as the app finds them: the most vivid hue that covers a fair share of it is the accent, the next one
 * well away from it the second, and the backdrop keeps the cover's own colours in their own places.
 */
export function fromCover(picture) {
  const side = 48, c = sheet(side, side, { willReadFrequently: true });
  c.drawImage(picture, 0, 0, side, side);
  const pixels = c.getImageData(0, 0, side, side).data, bins = 36;
  const hues = Array.from({ length: bins }, () => [0, 0, 0, 0]);   // weight, cosine, sine, saturation
  for (let i = 0; i < pixels.length; i += 4) {
    const [h, s, l] = toHsl(pixels[i], pixels[i + 1], pixels[i + 2]), w = s * (1 - abs(l - 0.55) * 1.6);   // vivid mid-tones count most
    if (s < 0.2 || w <= 0) continue;
    const bin = hues[floor(h / (360 / bins)) % bins];
    bin[0] += w; bin[1] += cos(h * Math.PI / 180) * w; bin[2] += sin(h * Math.PI / 180) * w; bin[3] += s * w;
  }
  const near = b => [hues[(b + bins - 1) % bins], hues[b], hues[(b + 1) % bins]];
  const score = b => { const [p, q, r] = near(b); return q[0] + 0.5 * (p[0] + r[0]); };
  const around = b => { const [w, x, y, s] = near(b).reduce((a, n) => a.map((v, i) => v + n[i])); return [(Math.atan2(y, x) * 180 / Math.PI + 360) % 360, s / (w + 1e-9)]; };
  const best = list => list.reduce((a, b) => score(b) > score(a) ? b : a), all = hues.map((_, b) => b), first = best(all);

  const cells = Array.from({ length: 9 }, () => [0, 0, 0, 1e-9]);
  for (let i = 0; i < side * side; i++) {
    const [r, g, b] = pixels.subarray(i * 4, i * 4 + 3), w = 0.12 + toHsl(r, g, b)[1] ** 2, cell = cells[floor(floor(i / side) * 3 / side) * 3 + floor(i % side * 3 / side)];
    cell[0] += r * w; cell[1] += g * w; cell[2] += b * w; cell[3] += w;
  }
  const field = cells.map(([r, g, b, w], i) => { const [h, s, l] = toHsl(r / w, g / w, b / w); return [hsl(h, min(0.9, s * 1.3), clamp(l * 0.85, 0.07, 0.46)), (i % 3 + 0.5) / 3, (floor(i / 3) + 0.5) / 3]; });
  if (score(first) < side * side * 0.03) return palette(WHITE, hex('#B9BCC8'), hex('#F4F4F6'), hex('#141418'), field);   // barely any colour: a black-and-white cover
  const [hue, vivid] = around(first), next = best(all.filter(b => min((b - first + bins) % bins, (first - b + bins) % bins) >= 5));
  const other = score(next) > score(first) * 0.12 ? around(next)[0] : hue + 42;
  return palette(hsl(hue, clamp(vivid * 1.15, 0.6, 0.95), 0.66), hsl(other, clamp(vivid, 0.55, 0.9), 0.62), hsl(hue, 0.7, 0.94), hsl(hue, 0.55, 0.1), field);
}

/** Film grain. It also hides the banding that smooth dark gradients show on screen. */
let specks;
export function grain() {
  if (specks) return specks;
  const side = 256, c = sheet(side, side), data = c.createImageData(side, side), random = dice(11);
  for (let i = 0; i < data.data.length; i += 4) {
    const g = (random() + random() + random()) / 1.5 - 1;
    data.data.fill(g > 0 ? 255 : 0, i, i + 3);
    data.data[i + 3] = abs(g) * 62;
  }
  c.putImageData(data, 0, 0);
  return specks = c.canvas;
}

/** A palette's colours drifting into each other: worked out on a small grid and stretched, as they are soft anyway. */
export class Field {
  constructor(columns = 72, rows = 45) {
    this.c = sheet(columns, rows);
    this.data = this.c.createImageData(columns, rows);
    this.data.data.fill(255);
    this.melted = 1;
  }
  paint(colours, gloom, t, dt) {
    const { width, height, data } = this.data;
    if (this.colours !== colours) {
      if (this.colours) { this.before = data.slice(); this.melted = 0; }
      this.colours = colours;
      this.lab = colours.field.map(([c, x, y]) => [...toLab(c), x, y]);
    }
    this.gloom = this.gloom === undefined ? gloom : gloom + (this.gloom - gloom) * exp(-dt * 7);
    this.melted = min(1, this.melted + dt / 0.55);
    const blobs = this.lab.map(([l, a, b, x, y], i) => [x + 0.09 * sin(t * 0.13 + i * 2.4), y + 0.09 * cos(t * 0.11 + i * 1.7), l, a, b]), light = 1 - this.gloom, k = smooth(this.melted);
    for (let row = 0, at = 0; row < height; row++) {
      const y = (row + 0.5) / height;
      for (let column = 0; column < width; column++, at += 4) {
        const x = (column + 0.5) / width;
        const u = x + 0.13 * sin(2.6 * y + 0.21 * t) + 0.05 * sin(5.7 * y - 0.17 * t + 2 * x), v = y + 0.13 * sin(2.2 * x - 0.18 * t + 1.3) + 0.05 * sin(6.1 * x + 0.23 * t);
        let l = 0, a = 0, b = 0, total = 0;
        for (const blob of blobs) {
          const dx = u - blob[0], dy = (v - blob[1]) * 0.8, d = dx * dx + dy * dy + 0.012, w = 1 / (d * d);
          l += blob[2] * w; a += blob[3] * w; b += blob[4] * w; total += w;
        }
        total = light / total;
        fromLab(l * total, a * total, b * total, data, at);
        if (k < 1) for (let i = at; i < at + 3; i++) data[i] = this.before[i] + (data[i] - this.before[i]) * k;
      }
    }
    this.c.putImageData(this.data, 0, 0);
  }
}

// ---------------------------------------------------------------- type

/** An outline as rings of points, close enough together to be bent one by one. */
function rings(d) {
  const out = [], parts = d.match(/[mlqcz][^mlqcz]*/g) ?? [];
  let x = 0, y = 0, ring;
  for (const part of parts) {
    const n = (part.slice(1).match(/-?\d+/g) ?? []).map(Number);
    if (part[0] === 'z') { x = ring[0]; y = ring[1]; continue; }
    if (part[0] === 'm') { out.push(ring = [x += n[0], y += n[1]]); continue; }
    if (part[0] === 'l') { ring.push(x += n[0], y += n[1]); continue; }
    const cubic = part[0] === 'c', steps = cubic ? 7 : 5, [ex, ey] = n.slice(-2);
    for (let i = 1; i <= steps; i++) {
      const p = i / steps, q = 1 - p;
      const [a, b, e] = cubic ? [3 * q * q * p, 3 * q * p * p, p * p * p] : [2 * q * p, 0, p * p];
      ring.push(x + a * n[0] + (cubic ? b * n[2] : 0) + e * ex, y + a * n[1] + (cubic ? b * n[3] : 0) + e * ey);
    }
    x += ex; y += ey;
  }
  return out;
}

const glyphs = new Map(), words = new Map();
function glyph(face, letter) {
  const key = face + letter;
  if (!glyphs.has(key)) {
    const [width, d] = FACES[face].g[letter] ?? [face === 'emoji' ? 1000 : 250, ''], points = rings(d);
    let l = 1e9, t = 1e9, r = -1e9, b = -1e9;
    for (const ring of points) for (let i = 0; i < ring.length; i += 2) { l = min(l, ring[i]); r = max(r, ring[i]); t = min(t, ring[i + 1]); b = max(b, ring[i + 1]); }
    glyphs.set(key, { width, path: new Path2D(d), rings: points, ink: points.length ? { l, t, r, b } : { l: 0, t: 0, r: 0, b: 0 } });
  }
  return glyphs.get(key);
}
/** A word set in a face, on a grid of 1000 to the size: its letters with their places, its whole outline, and what the ink covers. The baseline is at y = 0. */
export function set(face, text) {
  const key = face + '|' + text;
  if (!words.has(key)) {
    const letters = [], path = new Path2D(), ink = { l: 1e9, t: 1e9, r: -1e9, b: -1e9 };
    let x = 0, last = '';
    for (const letter of text) {
      const g = glyph(face, letter);
      x += FACES[face].k?.[last + letter] ?? 0;
      letters.push({ ...g, x, letter });
      path.addPath(g.path, new DOMMatrix([1, 0, 0, 1, x, 0]));
      ink.l = min(ink.l, x + g.ink.l); ink.r = max(ink.r, x + g.ink.r); ink.t = min(ink.t, g.ink.t); ink.b = max(ink.b, g.ink.b);
      x += g.width; last = letter;
    }
    words.set(key, { width: x, letters, path, ink });
  }
  return words.get(key);
}
const cap = face => FACES[face].cap / 1000;

/** Splits words into rows no wider than most, as even as they can be: [first word, how many] for each. */
function wrap(widths, gap, most) {
  const n = widths.length, cost = Array(n + 1).fill(0), next = Array(n + 1).fill(0), rows = [];
  for (let i = n - 1; i >= 0; i--) {
    cost[i] = Infinity;
    for (let j = i, width = 0; j < n; j++) {
      width += widths[j] + (j > i ? gap : 0);
      if (width > most && j > i) break;
      const total = (max(0, most - width) / most) ** 2 + 0.15 + cost[j + 1];   // the constant keeps rows few
      if (total < cost[i]) [cost[i], next[i]] = [total, j + 1];
    }
  }
  for (let i = 0; i < n; i = next[i]) rows.push([i, next[i] - i]);
  return rows;
}
/** Where each word of a row starts, so that the row is centred on x = 0. */
function across(widths, [from, count], gap) {
  const total = widths.slice(from, from + count).reduce((a, b) => a + b + gap, -gap);
  let x = -total / 2;
  return widths.slice(from, from + count).map(w => (x += w + gap) - w - gap);
}
/** The largest size, from a first try down, at which rows of words fit a box. */
function fit(size, widthsAt, tall, gap, wide, high) {
  for (; ; size *= 0.94) {
    const widths = widthsAt(size), rows = wrap(widths, gap * size, wide);
    if (size < 12 || rows.length * tall * size <= high && max(...widths) <= wide) return { size, widths, rows };
  }
}

const MINOR = new Set("a an the in on of to and or at for is it be by as so but are was am it's my me i i'm you your we our he she they oh with from that this if up no out over".split(' '));
const bare = text => text.replace(/^[\s,.!?"“”()…:;–—-]+|[\s,.!?"“”()…:;–—、。-]+$/g, '') || text;
const plain = text => bare(text).toLowerCase().replace(/'/g, '’');
const minor = word => MINOR.has(bare(word.text).toLowerCase());
/** The word that carries the line: held longest for its place, and not a joining word. */
const stressed = list => list.map((w, i) => (w.end - w.start) * (minor(w) ? 0.2 : 1) * (i === list.length - 1 ? 1.25 : 1)).reduce((a, v, i, all) => v > all[a] ? i : a, 0);

/** When a line takes over from the one before. */
export const cut = line => line.words[0].start - 0.12;

// ---------------------------------------------------------------- the stage

/**
 * A canvas that styles draw on. Box: where the words may go; pictures and boards may use all of it. Over: drawn on top of other
 * things, as on the desktop, so there is no backdrop and the words bring their own shade.
 */
export class Stage {
  constructor(canvas, { over = false, grid } = {}) {
    Object.assign(this, { canvas, over, c: canvas.getContext('2d', { alpha: over }), field: over ? null : new Field(...(grid ?? [])), kept: new Map(), grained: 0, shift: [0, 0] });
  }
  /** Fits the stage to its place on the page. Returns whether anything changed. */
  resize(w, h, box, most = 2.6e6) {
    const scale = min(devicePixelRatio || 1, 2, sqrt(most / (w * h)));
    if (this.w === w && this.h === h && this.scale === scale && ['x', 'y', 'w', 'h'].every(k => this.box[k] === box[k])) return false;
    Object.assign(this, { w, h, box, scale });
    this.canvas.width = round(w * scale); this.canvas.height = round(h * scale);
    this.kept.clear();
    return true;
  }
  /** Something worth working out once and keeping, such as a line's layout. The oldest go first. */
  keep(key, make) {
    if (!this.kept.has(key)) {
      if (this.kept.size > 23) this.kept.delete(this.kept.keys().next().value);
      this.kept.set(key, make());
    }
    return this.kept.get(key);
  }
  /**
   * Draws one frame: the line being sung at song time t, in the style that pick names for it, and what is left of the line before.
   * Length: how long the song is, if it goes round. Returns that style's name.
   */
  play(lines, t, dt, pick, { length = 0, colours } = {}) {
    const { c } = this, clock = t;
    if (length) {   // round and round: all lines are there once more before and after, so that each has its neighbours
      if (this.song !== lines) {
        const again = by => lines.map(line => ({ ...line, key: `${line.id} ${by}`, words: line.words.map(w => ({ ...w, start: w.start + by, end: w.end + by })) }));
        this.song = lines; this.round = [...again(-length), ...lines, ...again(length)];
      }
      const rounds = max(0, floor((t - cut(lines[0])) / length));   // it starts over where the first line takes over from the last
      t -= rounds * length;
      lines = rounds ? this.round : this.round.slice(lines.length);   // the first time, nothing comes before the first line
    }
    let i = lines.length - 1;
    while (i > 0 && cut(lines[i]) > t) i--;
    const name = pick(lines[i]), before = i > 0 ? pick(lines[i - 1]) : null, since = t - cut(lines[i]);
    const style = STYLES[name];
    this.pal = colours ?? style.own;
    c.setTransform(this.scale, 0, 0, this.scale, 0, 0);
    c.globalAlpha = 1;
    if (this.over) c.clearRect(0, 0, this.w, this.h);
    else {
      this.field.paint(this.pal, style.gloom ?? 0, clock, dt);
      c.imageSmoothingQuality = 'high';
      c.drawImage(this.field.c.canvas, 0, 0, this.w, this.h);
      if (this.dusk) {   // the colours sink into black toward the bottom, behind the words
        const g = c.createLinearGradient(0, this.dusk, 0, this.h);
        for (let n = 0; n <= 8; n++) g.addColorStop(n / 8, css(BLACK, smooth(n / 5)));
        c.fillStyle = g; c.fillRect(0, this.dusk, this.w, this.h - this.dusk);
      }
    }
    const first = before !== name;
    style.draw(this, { lines, i, t, first });
    if (first && before && since < 0.9) {
      this.pal = colours ?? STYLES[before].own;
      c.save();
      STYLES[before].leave(this, { lines, i: i - 1, t, first: true }, since);
      c.restore();
      this.pal = colours ?? style.own;
    }
    if (!this.over) {
      if (abs(clock - this.grained) > 0.09) { this.grained = clock; this.shift = [Math.random() * 256, Math.random() * 256]; }
      this.speckle ??= c.createPattern(grain(), 'repeat');
      c.setTransform(1, 0, 0, 1, -this.shift[0], -this.shift[1]);
      c.globalAlpha = 0.55; c.fillStyle = this.speckle;
      c.fillRect(0, 0, this.canvas.width + 256, this.canvas.height + 256);
      c.globalAlpha = 1;
    }
    return name;
  }
}

/** Sets a word at a size, with its baseline's left end at a point, and hands over to paint. */
function at(c, x, y, size, paint) {
  c.save();
  c.translate(x, y); c.scale(size / 1000, size / 1000);
  paint(c);
  c.restore();
}

/** Something out of focus, as a small picture to stretch. Only its alpha is blurred, so the colour stays clean. Paint draws in white, in the units of the page. */
function soft(w, h, blur, colour, paint, strength = 1) {
  const k = min(1, 2.6 / blur), pad = blur * 3.2, W = ceil((w + 2 * pad) * k), H = ceil((h + 2 * pad) * k), c = sheet(W, H, { willReadFrequently: true });
  c.scale(k, k); c.translate(pad, pad);
  c.fillStyle = c.strokeStyle = '#fff'; c.lineJoin = 'round';
  paint(c);
  const data = c.getImageData(0, 0, W, H), n = W * H;
  let a = new Float32Array(n), b = new Float32Array(n);
  for (let i = 0; i < n; i++) a[i] = data.data[i * 4 + 3];
  const r = max(1, round(blur * k * 0.98)), run = (from, to, count, step, lines, jump) => {   // three box blurs are as good as a real one
    for (let line = 0; line < lines; line++) {
      const start = line * jump;
      let sum = 0;
      for (let i = -r; i < count; i++) {
        if (i + r < count) sum += from[start + (i + r) * step];
        if (i - r - 1 >= 0) sum -= from[start + (i - r - 1) * step];
        if (i >= 0) to[start + i * step] = sum / (2 * r + 1);
      }
    }
  };
  for (let pass = 0; pass < 3; pass++) { run(a, b, W, 1, H, W); run(b, a, H, W, W, 1); }
  for (let i = 0; i < n; i++) { data.data.set(colour, i * 4); data.data[i * 4 + 3] = a[i] * strength; }
  c.putImageData(data, 0, 0);
  return { image: c.canvas, x: -pad, y: -pad, w: W / k, h: H / k };
}
const lay = (c, s, x = 0, y = 0) => c.drawImage(s.image, x + s.x, y + s.y, s.w, s.h);

/** Light around a point. It falls off fast, then slowly, so it shows no edge. */
function shine(c, x, y, r, colour, strength, high = r) {
  if (strength <= 0 || r <= 0) return;
  c.save();
  c.translate(x, y); c.scale(1, high / r);
  const g = c.createRadialGradient(0, 0, 0, 0, 0, r);
  for (const [stop, part] of [[0, 1], [0.14, 0.66], [0.3, 0.38], [0.45, 0.2], [0.62, 0.09], [0.8, 0.03], [1, 0]]) g.addColorStop(stop, css(colour, strength * part));
  c.fillStyle = g;
  c.fillRect(-r, -r, 2 * r, 2 * r);
  c.restore();
}
const fading = seconds => function (s, scene, gone) { if (gone < seconds) { s.c.globalAlpha = 1 - smooth(gone / seconds); this.draw(s, scene); } };

// ---------------------------------------------------------------- the nine styles

/** Lines scroll through soft focus. The one being sung comes forward and fills with light, word by word. */
const flow = {
  name: 'Flow',
  own: own('#7FA2FF', '#FF7A6B', '#F3F5FF', '#0B1030', ['#0A1450', 0.05, 0.1], ['#2347F5', 0.3, 0.35], ['#7A3BF0', 0.62, 0.2], ['#FF5F62', 0.98, 0.62], ['#0B0C2C', 0.2, 0.98], ['#3A1C8C', 0.7, 0.95]),
  pull: spring(120, 19), away: 0.6,
  leave: fading(0.2),
  verse(s, line) {
    return s.keep(`flow ${line.key ?? line.id} ${s.pal.id}`, () => {
      const { box } = s, set1 = line.words.map(w => set('sans', w.text)), { size, widths, rows } = fit(min(box.h * 0.37, 28 + box.w * 0.075), size => set1.map(w => w.width * size / 1000), 1.16, 0.25, box.w, box.h), tall = size * 1.16, cells = [];
      rows.forEach((row, r) => {
        const xs = across(widths, row, size * 0.25), left = s.over ? box.w / 2 : -xs[0] - set1[row[0]].ink.l * size / 1000;   // on the stage, big type hangs from the left edge
        xs.forEach((x, k) => cells.push({ word: line.words[row[0] + k], set: set1[row[0] + k], x: x + left, y: (r - rows.length / 2) * tall + size * 0.91 }));
      });
      const height = rows.length * tall, half = height / 2, all = c => cells.forEach(cell => at(c, cell.x, cell.y + half, size, c => c.fill(cell.set.path)));
      const shade = c => { c.lineWidth = 110; cells.forEach(cell => at(c, cell.x, cell.y + half, size, c => { c.fill(cell.set.path); c.stroke(cell.set.path); })); };
      const out = soft(box.w, height, size * 0.034, s.pal.text, all);
      cells.forEach(cell => cell.glow = soft(cell.set.width * size / 1000, size * 1.2, size * 0.17, s.pal.accent, c => at(c, 0, size, size, c => c.fill(cell.set.path)), 1.15));
      return { size, height, cells, out, shade: s.over && soft(box.w, height, size * 0.09, BLACK, shade, 0.8) };
    });
  },
  /** Where lines are when line k is sung: index to [middle, focus, alpha]. */
  places(s, lines, k) {
    const { box } = s, places = new Map(), here = this.verse(s, lines[k]), between = here.size * 0.2, next = s.over && lines[k + 1] ? between + this.verse(s, lines[k + 1]).height * this.away : 0;
    const middle = box.y + (s.over ? (box.h - (here.height + next > box.h ? 0 : next)) / 2 : clamp(box.h * 0.4, here.height / 2, box.h - here.height / 2));   // on the desktop, a line and the next one stand in the middle together
    places.set(k, [middle, 1, 1]);
    for (const [step, shown] of [[1, [0.62, 0.32, 0.14]], [-1, [0.3, 0.12]]])
      for (let n = 0, y = middle + step * here.height / 2; n < (s.over ? step > 0 : shown.length); n++) {
        const line = lines[k + step * (n + 1)];
        if (!line) break;
        const tall = this.verse(s, line).height * this.away, end = y + step * (between + tall);
        places.set(k + step * (n + 1), [y + step * (between + tall / 2), 0, end < box.y - 6 || end > box.y + box.h + 6 ? 0 : shown[n]]);
        y = end;
      }
    return places;
  },
  draw(s, { lines, i, t, first }) {
    const { c, box } = s, since = t - cut(lines[i]), now = this.places(s, lines, i), old = first || !i ? null : this.places(s, lines, i - 1), size = this.verse(s, lines[i]).size;
    const moved = this.pull(since), eased = 1 - exp(-9 * max(0, since)), alpha = c.globalAlpha;
    for (const k of new Set([...now.keys(), ...(old?.keys() ?? [])])) {
      const to = now.get(k) ?? [box.y + box.h * 0.4 - size * 1.8, 0, 0], from = old ? old.get(k) ?? [box.y + box.h + size, 0, 0] : [to[0] + size * 1.1, to[1], 0];
      const y = from[0] + (to[0] - from[0]) * moved, focus = smooth(from[1] + (to[1] - from[1]) * eased), shown = from[2] + (to[2] - from[2]) * eased;
      if (shown < 0.01) continue;
      const verse = this.verse(s, lines[k]), scale = this.away + (1 - this.away) * focus;
      c.save();
      c.translate(box.x + (s.over ? box.w / 2 : 0), y); c.scale(scale, scale);
      if (s.over) { c.translate(-box.w / 2, 0); c.globalAlpha = alpha * shown; lay(c, verse.shade, 0, -verse.height / 2); }
      if (focus < 0.99) { c.globalAlpha = alpha * shown * (1 - focus); lay(c, verse.out, 0, -verse.height / 2); }
      if (focus > 0.01) for (const { word, set, x, y, glow } of verse.cells) {
        const length = max(0.12, word.end - word.start), p = (t - word.start + 0.03) / length, lit = smooth(p * length / 0.2), light = lit * (p <= 1 ? 1 : exp(-(p - 1) * length / 0.5));
        const wide = set.width * size / 1000, swell = 1 + clamp(length - 0.45, 0, 0.6) * 0.12 * sin(Math.PI * clamp(p));   // held words swell
        c.save();
        c.translate(x + wide / 2, y - size * 0.3 + size * 0.1 * (1 - lit)); c.scale(swell, swell); c.translate(-wide / 2, size * 0.3);
        if (light > 0.02) { c.globalAlpha = alpha * shown * focus * light; lay(c, glow, 0, -size); }
        c.globalAlpha = alpha * shown * focus;
        c.scale(size / 1000, size / 1000);
        if (p < 1) { c.fillStyle = css(s.pal.text, s.over ? 0.55 : 0.36); c.fill(set.path); }
        if (p > 0) {
          // Light crosses the word with a soft edge, in time with it.
          const edge = clamp(p) * (set.width + 450), g = c.createLinearGradient(edge - 450, 0, edge, 0);
          g.addColorStop(0, css(s.pal.text)); g.addColorStop(1, css(s.pal.text, p < 1 ? 0 : 1));
          c.fillStyle = g; c.fill(set.path);
        }
        c.restore();
      }
      c.restore();
    }
    c.globalAlpha = alpha;
  },
};

/** A poster that never sits still: every row of type is stretched to fill the same block, and the row being sung swells while the others give way. */
const elastic = {
  name: 'Elastic',
  own: own('#FFD42E', '#FF7A2E', '#FFF3E2', '#2B0509', ['#7E0A1C', 0.02, 0.05], ['#EE2B12', 0.32, 0.3], ['#FF6A1F', 0.85, 0.12], ['#C40F2A', 0.7, 0.7], ['#3A0514', 0.1, 0.98], ['#F5480F', 0.98, 0.95]),
  pull: spring(150, 17),
  leave: fading(0.14),
  strips(s, line) {
    return s.keep(`elastic ${line.key ?? line.id}`, () => {
      const { box } = s, tall = FACES.poster.cap, gap = 200, all = line.words.map(w => set('poster', bare(w.text).toUpperCase())), widths = all.map(w => w.width);
      const wide = ([from, count]) => widths.slice(from, from + count).reduce((a, b) => a + b + gap, -gap);
      // Of every number of rows, keep the one whose letters need the least stretching to fill the block.
      let best, least = Infinity;
      for (let most = max(...widths); most < widths.reduce((a, b) => a + b + gap, 1); most *= 1.08) {
        const rows = wrap(widths, gap, most), natural = rows.reduce((a, row) => a + tall * box.w / wide(row), 0), stretch = abs(Math.log(natural / (box.h - this.gap(s) * (rows.length - 1)))) + rows.length * 0.02;
        if (stretch < least) [least, best] = [stretch, rows];
      }
      return best.map(row => {
        const xs = across(widths, row, gap), parts = xs.map((x, k) => ({ word: line.words[row[0] + k], set: all[row[0] + k], x }));
        const left = parts[0].x + parts[0].set.ink.l, end = parts.at(-1), right = end.x + end.set.ink.r;
        return { parts, left, width: right - left, base: (tall * box.w / (right - left)) ** 0.55, from: parts[0].word.start, to: end.word.end };
      });
    });
  },
  gap: s => max(4, s.box.h * 0.026),
  draw(s, { lines, i, t, first }) {
    const { c, box, pal } = s, gap = this.gap(s), since = t - cut(lines[i]), pull = this.pull;
    // Rows keep most of their natural proportions; the one being sung takes over twice its share.
    const share = (strip, own) => strip.base * max(0, own + 1.3 * pull(t - strip.from + 0.06) - 1.3 * pull(t - strip.to - 0.05)) * (1 + 0.05 * sin(t * 1.9 + strip.width));
    const rows = this.strips(s, lines[i]).map(strip => ({ strip, weight: share(strip, first ? 1 : pull(since)) }));
    if (!first && since < 1) rows.unshift(...this.strips(s, lines[i - 1]).map(strip => ({ strip, old: true, weight: share(strip, 1 - pull(since) * 1.02) * (1 - smooth(since / 0.6)) })));
    const total = rows.reduce((a, r) => a + r.weight, 0), seen = rows.reduce((a, r) => a + min(1, r.weight), 0), open = first ? pull(since + 0.03) : 1;
    const high = (box.h - gap * max(0, seen - 1)) * open, letters = [];
    let y = box.y + box.h / 2 - (high + gap * max(0, seen - 1)) / 2;
    for (const { strip, weight, old } of rows) {
      const tall = high * weight / total;
      if (tall > 1) for (const { word, set, x } of strip.parts) {
        const path = new Path2D(), a = box.w / strip.width;
        path.addPath(set.path, new DOMMatrix([a, 0, 0, tall / FACES.poster.cap, box.x + (x - strip.left) * a, y + tall]));   // stretching the shape rather than the drawing keeps outlines even
        letters.push([word, path, old]);
      }
      y += tall + gap * min(1, weight);
    }
    c.lineJoin = 'round';
    if (s.over) { c.strokeStyle = c.fillStyle = css(pal.ink); c.lineWidth = max(9, box.h * 0.05); for (const [, path] of letters) { c.stroke(path); c.fill(path); } }   // on the desktop it is cut out like a sticker
    c.lineWidth = max(1.1, box.h * 0.0042);
    for (const [word, path, old] of letters) {
      const on = old ? 1 : smooth((t - word.start + 0.05) / 0.09), over = old ? 1 : smooth((t - word.end) / 0.25);
      if (on < 1) { c.fillStyle = css(pal.text, 0.1 * (1 - on)); c.fill(path); c.strokeStyle = css(pal.text, 0.7 * (1 - on)); c.stroke(path); }
      if (on > 0) { c.fillStyle = css(mix(pal.accent, pal.text, over), on); c.fill(path); }
    }
  },
};

/** A ransom note: letters cut from different magazines, slapped down as they are sung. When the line ends, the glue gives. */
const ransom = {
  name: 'Ransom',
  own: own('#FFE02B', '#1FC7B6', '#FFF7E6', '#17120E', ['#FF3D8B', 0.25, 0.25], ['#FF8A3C', 0.95, 0.1], ['#C1126B', 0.8, 0.75], ['#4B0F6B', 0.05, 0.95], ['#F0206F', 0.5, 0.55]),
  magazines: [['poster', 1], ['arch', 0], ['play', 0], ['abril', 0], ['type', 0], ['sans', 0], ['cooper', 0], ['slab', 1], ['goth', 0], ['deco', 1], ['west', 1]],
  note(s, line) {
    return s.keep(`ransom ${line.key ?? line.id} ${s.pal.id}`, () => {
      const { box } = s;
      for (let tall = box.h * 0.47; ; tall *= 0.94) {
        const random = dice(line.id * 7919 + line.words.length), cuts = line.words.map(word => this.cut(s, word, tall, random)), widths = cuts.map(cut => cut.reduce((a, scrap) => a + scrap.w * 0.96, 2));
        const gap = tall * 0.2, row = tall * 1.04, rows = wrap(widths, gap, box.w - tall * 0.3);
        if (tall > 22 && (rows.length * row > box.h || max(...widths) > box.w)) continue;
        const scraps = [], top = box.y + (box.h - rows.length * row) / 2;
        rows.forEach((r, n) => {
          const lean = (random() - 0.5) * tall * 0.4;
          across(widths, r, gap).forEach((x, k) => {
            x += box.x + box.w / 2 + lean;
            for (const scrap of cuts[r[0] + k]) {
              scraps.push({ ...scrap, x: x + scrap.w * 0.48, y: top + (n + 0.5) * row + (random() - 0.5) * tall * 0.13 });
              x += scrap.w * 0.96;
            }
          });
        });
        for (const scrap of scraps) scrap.image = scrap.print();
        return { tall, scraps };
      }
    });
  },
  /** Cuts a word out: letter by letter, or in one strip of typewriting for the little words. */
  cut(s, word, tall, random) {
    const text = bare(word.text), strip = minor(word) && text.length > 1, letters = strip ? [text.toLowerCase()] : [...text], step = min(0.06, (word.end - word.start) * 0.75 / letters.length);
    let last;
    return letters.map((letter, i) => {
      let face = 'type', size = tall * 0.52;
      if (!strip) {
        let pick;
        do pick = this.magazines[floor(random() * this.magazines.length)]; while (pick === last);
        [face] = last = pick;
        letter = pick[1] || random() < 0.45 ? letter.toUpperCase() : letter.toLowerCase();
        if (!FACES[face].g[letter]) face = 'arch';
        size = tall * (0.6 + 0.12 * random()) / (face === 'goth' ? 0.72 : cap(face));   // every face's capitals stand about as tall
      }
      const { path, ink } = set(face, letter), k = size / 1000, w = (ink.r - ink.l) * k + 2 * tall * (0.07 + 0.07 * random()), h = (ink.b - ink.t) * k + 2 * tall * (0.07 + 0.08 * random());
      const black = [23, 19, 16], cream = [246, 236, 214], papers = [[cream, black], [black, cream], [s.pal.accent, black], [WHITE, black], [s.pal.second, black], [black, s.pal.accent], [[226, 43, 43], WHITE]];
      const [paper, ink1] = papers[floor(random() * (strip ? 2 : papers.length))], seed = random() * 1e9;
      return {
        w, at: word.start - 0.07 + i * step, tilt: (random() - 0.5) * (strip ? 9 : 17), spin: (random() - 0.5) * 260, drift: (random() - 0.5) * 260,
        print: () => {
          const pad = tall * 0.16, W = w + 2 * pad, H = h + 2 * pad, c = sheet(W * s.scale, H * s.scale), random = dice(seed), j = () => (random() - 0.5) * tall * 0.09, edge = new Path2D();
          c.scale(s.scale, s.scale); c.translate(W / 2, H / 2);
          // As scissors leave it: no corner square, no side quite straight.
          [[-w / 2 + j(), -h / 2 + j()], [(random() - 0.5) * w * 0.5, -h / 2 + j() * 0.5], [w / 2 + j(), -h / 2 + j()], [w / 2 + j(), h / 2 + j()], [(random() - 0.5) * w * 0.5, h / 2 + j() * 0.5], [-w / 2 + j(), h / 2 + j()]].forEach(([x, y]) => edge.lineTo(x, y));
          edge.closePath();
          c.save();
          c.shadowColor = 'rgba(0,0,0,.5)'; c.shadowBlur = tall * 0.09 * s.scale; c.shadowOffsetX = tall * 0.012 * s.scale; c.shadowOffsetY = tall * 0.036 * s.scale;
          c.fillStyle = css(paper); c.fill(edge);
          c.restore();
          c.save();
          c.clip(edge);
          const sheen = c.createLinearGradient(-w / 2, -h / 2, w / 2, h / 2);   // it never lies quite flat
          sheen.addColorStop(0, 'rgba(255,255,255,.2)'); sheen.addColorStop(0.45, 'rgba(255,255,255,0)'); sheen.addColorStop(1, 'rgba(0,0,0,.16)');
          c.fillStyle = sheen; c.fillRect(-W, -H, 2 * W, 2 * H);
          c.save(); c.scale(k, k); c.translate(-(ink.l + ink.r) / 2, -(ink.t + ink.b) / 2); c.fillStyle = css(ink1); c.fill(path); c.restore();
          c.globalAlpha = 0.5; c.fillStyle = c.createPattern(grain(), 'repeat'); c.fillRect(-W, -H, 2 * W, 2 * H);
          c.restore();
          c.strokeStyle = 'rgba(255,255,255,.5)'; c.lineWidth = max(0.7, tall * 0.007); c.stroke(edge);
          return { canvas: c.canvas, W, H };
        },
      };
    });
  },
  paste(s, line, t, gone) {
    const { c } = s, { tall, scraps } = this.note(s, line), hit = max(0, ...scraps.map(({ at }) => t - at >= 0 && t - at < 0.2 ? exp(-(t - at) / 0.05) : 0));
    scraps.forEach((scrap, i) => {
      const since = t - scrap.at, fall = max(0, gone - 0.02 * (i % 7)), e = back(since / 0.17), alpha = since < 0 ? 0 : min(1, since / 0.05) * (1 - smooth((fall - 0.4) / 0.3));   // they let go one after another
      if (alpha <= 0) return;
      const u = tall / 104, size = 1.55 - 0.55 * e;
      c.save();
      c.globalAlpha *= alpha;
      c.translate(scrap.x + scrap.drift * fall * u, scrap.y + (3 * hit - 26 * (1 - e) - 70 * fall + 950 * fall * fall) * u);   // the table jumps with every slap
      c.rotate((scrap.tilt + 16 * (1 - e) * Math.sign(scrap.tilt) + 0.7 * sin(t * 1.3 + i) + scrap.spin * fall) * Math.PI / 180);
      c.scale(size, size);
      c.drawImage(scrap.image.canvas, -scrap.image.W / 2, -scrap.image.H / 2, scrap.image.W, scrap.image.H);
      c.restore();
    });
  },
  leave(s, { lines, i, t }, gone) { this.paste(s, lines[i], t, gone); },
  draw(s, { lines, i, t, first }) {
    const since = t - cut(lines[i]);
    this.paste(s, lines[i], t, 0);
    if (!first && since < 0.9) this.paste(s, lines[i - 1], t, since);   // the old note falls in front
  },
};

/** A neon sign: the line hangs there in dark glass, and each word stutters alight as it is sung. */
const neon = {
  name: 'Neon', gloom: 0.42, face: 'paci',
  own: own('#FF2D9B', '#1FE0FF', '#FFF0FA', '#1C0216', ['#0A0618', 0.1, 0.1], ['#3B0F6E', 0.75, 0.25], ['#0B0A26', 0.45, 0.55], ['#7A1160', 0.95, 0.9], ['#0A1B45', 0.05, 0.9]),
  /** How bright a tube is this long after the switch: a flash, a dropout, another flash, then steady. */
  stutter(since, seed) {
    const s = since / (0.75 + 0.5 * seed);
    return s < 0.045 ? 0.9 : s < 0.085 ? 0.12 : s < 0.13 ? 1 : s < 0.155 ? 0.35 : 1;
  },
  sign(s, line) {
    return s.keep(`neon ${line.key ?? line.id} ${s.pal.id}`, () => {
      const { box, pal } = s, all = line.words.map(w => set(this.face, w.text)), star = stressed(line.words), random = dice(line.id * 7919 + 5), row = 1.2;
      const { size, widths, rows } = fit(box.h * 0.72, size => all.map(w => w.width * size / 1000), row, 0.26, box.w * 0.96, box.h * 0.96), tubes = [], top = box.y + (box.h - rows.length * row * size) / 2;
      rows.forEach((r, n) => across(widths, r, size * 0.26).forEach((x, k) => {
        const w = r[0] + k, gas = w === star ? pal.second : pal.accent, { path, width } = all[w], line1 = (width, c) => { c.lineWidth = width; at(c, size * 0.2, size, size, c => c.stroke(path)); };
        const glow = (blur, tube, strength) => soft(width * size / 1000 + size * 0.4, size * 1.5, size * blur, gas, c => line1(28 * tube, c), strength);
        tubes.push({ word: line.words[w], x: x + box.x + box.w / 2, y: top + n * row * size + size * 0.8, path, gas, seed: random(), far: glow(0.17, 3, 0.95), near: glow(0.045, 2, 0.8) });
      }));
      return { size, tubes, wide: max(...rows.map(r => -2 * across(widths, r, size * 0.26)[0])), high: rows.length * row * size };
    });
  },
  hang(s, line, t, power, shown) {
    const { c, box, pal } = s, { size, tubes, wide, high } = this.sign(s, line), alpha = c.globalAlpha * shown, on = tubes.map(tube => {
      const since = t - tube.word.start + 0.05;
      return since <= 0 ? 0 : this.stutter(since, tube.seed) * (1 - 0.05 * sin(t * 37 + tube.seed * 60) ** 8) * power;   // then a faint mains hum
    }), lit = on.reduce((a, b) => a + b, 0) / on.length;
    shine(c, box.x + box.w / 2, box.y + box.h / 2, wide / 2 + size * 2.4, pal.accent, 0.42 * lit * shown, high / 2 + size * 1.7);   // the light it throws on the wall behind
    c.lineJoin = 'round';
    tubes.forEach(({ x, y, path, gas, far, near }, i) => {
      const stroke = (colour, width) => at(c, x, y, size, c => { c.strokeStyle = colour; c.lineWidth = width; c.stroke(path); });
      c.globalAlpha = alpha;
      stroke(css(BLACK, 0.35), 60); stroke(css(mix(gas, WHITE, 0.35), 0.34), 28); stroke(css(WHITE, 0.14), 10);
      if (on[i] <= 0) return;
      c.globalAlpha = alpha * on[i];
      c.globalCompositeOperation = 'lighter'; lay(c, far, x - size * 0.2, y - size); lay(c, near, x - size * 0.2, y - size); c.globalCompositeOperation = 'source-over';
      stroke(css(mix(gas, WHITE, 0.18)), 35); stroke(css(mix(gas, WHITE, 0.9)), 17);
    });
    c.globalAlpha = alpha / shown || 1;
  },
  die(s, line, t, gone) { if (gone < 0.34) this.hang(s, line, t, this.stutter(0.34 - gone, 0.4), 1 - smooth((gone - 0.14) / 0.2)); },   // the power dips and dies
  leave(s, { lines, i, t }, gone) { this.die(s, lines[i], t, gone); },
  draw(s, { lines, i, t, first }) {
    const since = t - cut(lines[i]);
    if (!first) this.die(s, lines[i - 1], t, since);
    this.hang(s, lines[i], t, 1, max(0.001, smooth((since + 0.02) / 0.25)));
  },
};

/** A wall of LEDs. Lines roll through like a station board, and every word sung sends a ripple out across the lamps. */
const led = {
  name: 'LED', gloom: 0.3,
  own: own('#FFA51F', '#FF3B30', '#FFE9C7', '#1F1200', ['#1A0E06', 0.1, 0.1], ['#4A2208', 0.6, 0.3], ['#120A08', 0.4, 0.8], ['#6E1B12', 0.95, 0.8], ['#0C0A0C', 0.05, 0.95]),
  leave: fading(0.2),
  board(s) {
    return s.keep(`led board ${s.pal.id}`, () => {
      const { box, w, h, scale, pal } = s, lamp = max(3, round(clamp(min(box.w / 172, box.h / 34), 3.6, 11) * scale)) / scale, columns = ceil(w / lamp), rows = ceil(h / lamp);   // whole pixels, or the dots come out uneven
      const px = round(lamp * scale), hole = sheet(px, px), small = () => { const c = sheet(columns, rows), data = c.createImageData(columns, rows); data.data.fill(255); return { c, data }; };
      hole.fillStyle = '#090809'; hole.fillRect(0, 0, px, px);
      hole.globalCompositeOperation = 'destination-out'; hole.beginPath(); hole.arc(px / 2, px / 2, px * 0.41, 0, TAU); hole.fill();
      const tints = Array.from({ length: columns }, (_, x) => mix(pal.accent, pal.second, smooth(x / columns * 1.15 - 0.1)));
      return { lamp, columns, rows, lamps: small(), bloom: small(), mask: s.c.createPattern(hole.canvas, 'repeat'), tints, top: round(box.y / lamp), tall: floor(box.h / lamp), left: round(box.x / lamp), wide: floor(box.w / lamp), level: new Float32Array((columns + 2) * (rows + 2)) };
    });
  },
  /** Sets a line as big as the board allows, one lamp to a pixel: how bright each lamp is, and which word it belongs to. */
  text(s, line) {
    return s.keep(`led ${line.key ?? line.id}`, () => {
      const { wide, tall } = this.board(s), all = line.words.map(w => set('sans', w.text));
      for (let row = min(tall, 44); ; row--) {
        const size = row * 0.7 / cap('sans'), gap = max(2, row * 0.24), widths = all.map(w => ceil(w.width * size / 1000)), rows = wrap(widths, gap, wide - 2);
        if (row > 9 && (rows.length * row > tall || max(...widths) > wide)) continue;
        const c = sheet(wide, tall, { willReadFrequently: true }), owner = new Uint8Array(wide * tall), places = [], top = floor((tall - rows.length * row) / 2);
        c.fillStyle = '#fff';
        rows.forEach((r, n) => across(widths, r, gap).forEach((x, k) => {
          const w = r[0] + k, y = top + n * row + round(row * 0.79);
          x = round(wide / 2 + x);
          at(c, x, y, size, c => c.fill(all[w].path));
          places[w] = { word: line.words[w], x: x + widths[w] / 2, y: y - row * 0.35, width: widths[w] };
          for (let oy = max(0, top + n * row); oy < min(tall, top + (n + 1) * row); oy++) owner.fill(w, oy * wide + max(0, x - 1), oy * wide + min(wide, x + widths[w] + 1));
        }));
        const data = c.getImageData(0, 0, wide, tall).data;
        return { owner, places, ink: Float32Array.from(owner, (_, i) => smooth((data[i * 4 + 3] / 255 - 0.25) / 0.45)) };   // half-covered lamps go mostly on or mostly off, so the letters stay sharp
      }
    });
  },
  draw(s, { lines, i, t, first }) {
    const { c } = s, board = this.board(s), { lamp, columns, rows, lamps, bloom, tints, top, tall, left, wide, level } = board, since = t - cut(lines[i]), rolled = smooth(since / 0.42), stride = columns + 2;
    // The old line rolls out of the top as the new one rolls in from below, in whole lamps.
    const sheets = [[lines[i], round((1 - rolled) * -tall)]];
    if (!first && rolled < 1) sheets.push([lines[i - 1], round(rolled * tall)]);
    const boards = sheets.map(([line, roll]) => {
      const text = this.text(s, line);
      return { ...text, roll, on: text.places.map(({ word }) => { const lit = smooth((t - word.start + 0.04) / 0.07); return 0.26 + 0.58 * lit + 0.42 * lit * (1 - smooth((t - word.end) / 0.3)); }) };
    });
    const rung = boards[0].places.filter(({ word }) => t >= word.start - 0.03 && t - word.start < 2).map(({ word, x, y, width }) => {
      const age = t - word.start + 0.03, radius = age * 74, strength = 0.4 * clamp(width / 50, 0.45, 1) * exp(-age * 2.1);
      return { x: x + left, y: y + top, radius, near: max(0, radius - 9) ** 2, far: (radius + 9) ** 2, strength };
    });
    for (let y = 0; y < rows; y++) {
      const down = sin(y * 0.13 - t * 0.5), text = y >= top && y < top + tall;
      for (let x = 0, cell = (y + 1) * stride + 1; x < columns; x++, cell++) {
        let wave = 0;
        for (const ring of rung) {
          const dx = x - ring.x, dy = (y - ring.y) * 1.2, square = dx * dx + dy * dy;
          if (square < ring.near || square > ring.far) continue;
          const d = sqrt(square) - ring.radius;
          wave += ring.strength * exp(-d * d / 9);
        }
        let v = min(0.5, wave) + max(0, 0.07 * sin(x * 0.09 + t * 0.7) * down);   // the empty wall breathes
        if (text && x >= left && x < left + wide) {
          v *= 0.45;   // quieter behind the words, to keep them clear
          for (const { ink, owner, roll, on } of boards) {
            const row = y - top + roll;
            if (row < 0 || row >= tall) continue;
            const k = row * wide + x - left;
            if (ink[k] > 0) v = max(v * (1 - ink[k]), ink[k] * on[owner[k]]);
          }
        }
        level[cell] = v;
      }
    }
    const a = lamps.data.data, b = bloom.data.data;
    for (let y = 0, to = 0; y < rows; y++)
      for (let x = 0, k = (y + 1) * stride + 1; x < columns; x++, k++, to += 4) {
        const v = level[k], lit = min(1, v), white = clamp((v - 0.8) * 1.6, 0, 0.6), tint = tints[x];
        const near = 4 * v + 2 * (level[k - 1] + level[k + 1] + level[k - stride] + level[k + stride]) + level[k - stride - 1] + level[k - stride + 1] + level[k + stride - 1] + level[k + stride + 1], glow = clamp(near / 16 - 0.25) * 0.4;
        for (let n = 0; n < 3; n++) { a[to + n] = 24 + (tint[n] - 24) * lit + (255 - tint[n]) * white; b[to + n] = tint[n] * glow; }
      }
    lamps.c.putImageData(lamps.data, 0, 0); bloom.c.putImageData(bloom.data, 0, 0);
    c.imageSmoothingEnabled = false;
    c.drawImage(lamps.c.canvas, 0, 0, columns * lamp, rows * lamp);
    c.imageSmoothingEnabled = true;
    c.save(); c.setTransform(1, 0, 0, 1, 0, 0); c.fillStyle = board.mask; c.fillRect(0, 0, s.canvas.width, s.canvas.height); c.restore();
    c.globalCompositeOperation = 'lighter'; c.drawImage(bloom.c.canvas, 0, 0, columns * lamp, rows * lamp); c.globalCompositeOperation = 'source-over';
  },
};

/** A magazine spread: big italics and tiny sans play off each other, each letter easing into focus as its word is sung. */
const editorial = {
  name: 'Editorial', gloom: 0.06,
  own: own('#FFC7A3', '#E98B8B', '#FFF8EF', '#2A0F16', ['#2B0F1D', 0.05, 0.1], ['#6E2438', 0.35, 0.45], ['#C76A55', 0.85, 0.25], ['#E8B08C', 1.0, 0.7], ['#451327', 0.55, 0.95], ['#1D0A16', 0.05, 0.95]),
  spread(s, line) {
    return s.keep(`editorial ${line.key ?? line.id} ${s.pal.id}`, () => {
      const { box, pal } = s, list = line.words, star = stressed(list), little = list.map((w, k) => minor(w) && k !== star), all = list.map((w, k) => little[k] ? set('semi', w.text.toLowerCase()) : set('bodoni', w.text)), of = (k, size) => k === star ? size : little[k] ? size * 0.25 : size * 0.86;
      const { size, widths, rows } = fit(box.h * 0.66, size => all.map((w, k) => w.width * of(k, size) / 1000), 0.96, 0.2, box.w * 0.96, box.h), letters = [], top = box.y + (box.h - rows.length * 0.96 * size) / 2;
      rows.forEach((r, n) => {
        const xs = across(widths, r, size * 0.2), step = rows.length === 1 ? 0 : clamp((box.w * 0.96 + 2 * xs[0]) * 0.32, 0, size * 0.9) * (n % 2 ? 1 : -1);   // rows step left and right of centre, as far as they have room to
        xs.forEach((x, k) => {
          const w = r[0] + k, tall = of(w, size), { start, end } = list[w], length = clamp(end - start, 0.1, 0.9), colour = w === star ? pal.accent : pal.text;
          for (const [g, letter] of all[w].letters.entries())
            letters.push({ colour, tall, path: letter.path, x: box.x + box.w / 2 + step + x + letter.x * tall / 1000, y: top + n * 0.96 * size + size * 0.74 - (little[w] ? size * 0.13 : 0), at: start - 0.12 + g * min(0.035, length * 0.6 / all[w].letters.length), out: soft(letter.width * tall / 1000 + tall * 0.2, tall * 1.3, max(1.6, tall * 0.045), colour, c => at(c, tall * 0.1, tall, tall, c => c.fill(letter.path))) });
        });
      });
      return letters;
    });
  },
  show(s, line, t, gone) {
    const { c } = s, alpha = c.globalAlpha;
    for (const { colour, tall, path, x, y, at: start, out } of this.spread(s, line)) {
      const p = (t - start) / 0.5, sharp = smooth((p - 0.25) / 0.75) * (1 - gone), blurred = p <= 0 ? 0 : 0.85 * max(sin(Math.PI * clamp(p)), gone * (1 - gone) * 3.4), dy = tall * 0.16 * (1 - smooth(p)) - 26 * gone;
      if (blurred > 0.01) { c.globalAlpha = alpha * min(1, blurred); lay(c, out, x - tall * 0.1, y + dy - tall); }   // out of focus on the way in, and again on the way out
      if (sharp > 0.01) { c.globalAlpha = alpha * sharp; c.fillStyle = css(colour); at(c, x, y + dy, tall, c => c.fill(path)); }
    }
    c.globalAlpha = alpha;
  },
  leave(s, { lines, i, t }, gone) { if (gone < 0.22) this.show(s, lines[i], t, smooth(gone / 0.22)); },
  draw(s, { lines, i, t, first }) {
    const since = t - cut(lines[i]);
    if (!first && since < 0.22) this.show(s, lines[i - 1], t, smooth(since / 0.22));
    this.show(s, lines[i], t, 0);
  },
};

/** A record rises over the edge like a sun, and the lyrics ride round its rim, each word turning to the top as it is sung. */
const vinyl = {
  name: 'Vinyl',
  own: own('#FFC44D', '#FF7A45', '#FFF3DC', '#2A1005', ['#2B0F08', 0.05, 0.05], ['#B8431A', 0.35, 0.3], ['#F0A03C', 0.75, 0.15], ['#1F5A52', 1.0, 0.75], ['#5E1E12', 0.5, 0.8], ['#153A38', 0.05, 0.95]),
  pull: spring(60, 12),
  leave: fading(0.2),
  /** The record: its size, the place of its middle, and its face, lit from two sides, where thousands of fine grooves catch the light in streaks. */
  disc(s) {
    return s.keep(`vinyl disc ${s.pal.id}`, () => {
      const { box, pal } = s, u = min(box.h / 200, max(box.w / 780, 0.8)), R = 560 * u, size = 66 * u, x = box.x + box.w / 2, y = box.y + box.h * 0.58 + R;
      const wide = min(2 * R, s.w + 40), tall = min(2 * R, s.h - y + R + wide * 0.03), scale = min(1, s.scale, sqrt(7e5 / (wide * tall))), W = ceil(wide * scale), H = max(1, ceil(tall * scale)), c = sheet(W, H), data = c.createImageData(W, H), random = dice(8);
      const ridges = Float32Array.from({ length: 4096 }, random), gaps = [0.955, 0.83, 0.715, 0.6, 0.49], bump = (v, wide) => exp(-((v / wide) ** 2));
      // The light depends on the angle and the grooves on the distance, so both come from tables.
      const table = (n, f) => Float32Array.from({ length: n }, (_, i) => f(i)), turned = i => (i / 2048 - 0.5) * TAU, away = i => i / 4;
      const fines = table(2250, i => ridges[away(i) * 1.7 & 4095]), grooves = table(2250, i => gaps.some(g => abs(away(i) / 560 - g) < 0.0035) ? 0.1 : 0.45 + 0.4 * fines[i] + 0.3 * ridges[(away(i) * 0.31 & 4095) ^ 77]), rims = table(2250, i => 0.75 * bump(557.8 - away(i), 1.3) + 0.18 * bump(552 - away(i), 2.2));
      const left = table(2049, i => 0.5 * (bump(turned(i) + 0.42, 0.13) + 0.4 * bump(turned(i) + 0.42, 0.34))), right = table(2049, i => 0.44 * (bump(turned(i) - 0.5, 0.1) + 0.4 * bump(turned(i) - 0.5, 0.3))), top = table(2049, i => 0.16 * bump(turned(i), 0.12));
      for (let row = 0, k = 0; row < H; row++) for (let column = 0; column < W; column++, k += 4) {
        const dy = R - (row + 0.5) / scale, dx = (column + 0.5) / scale - wide / 2, r = sqrt(dx * dx + dy * dy) / u, cover = clamp((560 - r) * u * scale + 0.5);
        if (cover <= 0) continue;
        const track = r * 4 | 0, angle = (Math.atan2(dx, dy) / TAU + 0.5) * 2048 | 0, groove = grooves[track], rim = rims[track], a = groove * left[angle] + rim * 0.55, b = groove * right[angle] + rim * 0.25, base = 13 + 7 * fines[track] + groove * top[angle] * 255;
        for (let n = 0; n < 3; n++) data.data[k + n] = base + a * pal.accent[n] + b * pal.second[n];
        data.data[k + 3] = 255 * cover;
      }
      c.putImageData(data, 0, 0);
      const dust = Array.from({ length: 150 }, () => ({ r: R - (12 + random() * 260) * u, a: random() * TAU, h: (0.5 + random() * 1.1) * u, long: 1 + 5 * random(), alpha: 0.1 + 0.25 * random() }));
      return { u, R, size, x, y, wide, tall, face: c.canvas, dust };
    });
  },
  ring(s, line) {
    return s.keep(`vinyl ${line.key ?? line.id} ${s.pal.id}`, () => {
      const { R, size, u } = this.disc(s), round1 = R + 9 * u, k = size / 1000, gap = size * 0.3 / round1;
      let angle = -gap;
      const cells = line.words.map(word => {
        const w = set('cooper', word.text), start = angle + gap;
        angle = start + w.width * k / round1;
        const middle = (start + angle) / 2, letters = w.letters.map(({ path, x, width }) => ({ path, width, turn: start + (x + width / 2) * k / round1 - middle })), wide = w.width * k + size * 0.4;
        const bent = c => { c.translate(wide / 2, size * 1.1 + round1); letters.forEach(l => { c.save(); c.rotate(l.turn); c.translate(-l.width * k / 2, -round1); c.scale(k, k); c.fill(l.path); c.restore(); }); };
        return { word, middle, letters, wide, glow: soft(wide, size * 1.5, size * 0.13, s.pal.accent, bent, 1.1) };
      });
      return { round1, k, cells };
    });
  },
  /** How far the record has turned for a line: the word being sung goes near the top. */
  turn(s, line, t) {
    const { cells } = this.ring(s, line), a = cells[0].middle, b = cells.at(-1).middle, middle = (a + b) / 2, keep = clamp(((b - a) / 2 * 180 / Math.PI - 9) / 14, 0.25, 0.85);
    return follow(this.pull, [[-1e9, middle + (a - middle) * keep], ...cells.map(({ word, middle: m }) => [word.start - 0.1, middle + (m - middle) * keep])], t);
  },
  draw(s, { lines, i, t, first }) {
    const { c, pal } = s, { u, R, size, x, y, wide, tall, face, dust } = this.disc(s), since = t - cut(lines[i]), further = 64 * Math.PI / 180, moved = this.pull(since + 0.02), alpha = c.globalAlpha;
    const here = this.turn(s, lines[i], t) + (moved - 1) * (first ? 0.5 : 1) * further;
    c.save();
    c.translate(x, y);
    const shade = c.createRadialGradient(0, 0, R - 40 * u, 0, 0, R + 44 * u);
    for (let n = 0; n <= 8; n++) shade.addColorStop(n / 8, css(BLACK, 0.45 * (1 - smooth(n / 8))));
    c.fillStyle = shade; c.beginPath(); c.arc(0, 0, R + 44 * u, 0, TAU); c.fill();
    c.save(); c.rotate(1.6 * sin(t * 1.1) * Math.PI / 180); c.drawImage(face, -wide / 2, -R, wide, tall); c.restore();   // the light slides a little, as it does on a warped record
    c.fillStyle = css(pal.text);
    for (const { r, a, h, long, alpha: faint } of dust) {
      const turn = a - here - t * 0.157, top = -r * cos(turn);
      if (top + y > s.h || abs(r * sin(turn)) > wide / 2) continue;
      c.save(); c.globalAlpha = alpha * faint; c.rotate(turn); c.fillRect(-h * long / 2, -r, h * long, h); c.restore();
    }
    const rings = [[lines[i], here, first ? smooth(since / 0.2) : 1 - exp(-10 * max(0, since))]];
    if (!first && since < 0.8) rings.unshift([lines[i - 1], this.turn(s, lines[i - 1], t) + moved * further, exp(-7 * since)]);   // each line is written further round the record
    for (const [line, turned, shown] of rings) {
      const { round1, k, cells } = this.ring(s, line);
      for (const { word, middle, letters, wide, glow } of cells) {
        if (abs(middle - turned) > 1.2) continue;
        const on = smooth((t - word.start + 0.05) / 0.12), over = smooth((t - word.end) / 0.3), hot = on * (1 - over);
        c.save();
        c.rotate(middle - turned);
        if (hot > 0.01) { c.globalAlpha = alpha * shown * hot; lay(c, glow, -wide / 2, -round1 - size * 1.1); }
        c.globalAlpha = alpha * shown;
        c.fillStyle = css(mix(pal.text, pal.accent, hot), 0.42 + 0.58 * on);
        for (const l of letters) { c.save(); c.rotate(l.turn); c.translate(-l.width * k / 2, -round1); c.scale(k, k); c.fill(l.path); c.restore(); }
        c.restore();
      }
    }
    c.restore();
  },
};

/** Type on a turning drum, large rows and small. Each word flips up as it is sung, on a block of colour, and words that name something bring a picture. */
const PICTURES = {};   // word to a letter of the picture face; filled in at the bottom
const reel = {
  name: 'Reel', gloom: 0.45,
  own: own('#E0607F', '#FFB08A', '#FBE9EE', '#1B060C', ['#A81E42', 0.02, 0.25], ['#1A0710', 0.45, 0.1], ['#5C1230', 0.95, 0.2], ['#12060A', 0.6, 0.6], ['#8E1A38', 0.05, 0.95], ['#3A0C1E', 0.95, 0.95]),
  roll: spring(120, 17), slide: spring(160, 20), swing: spring(45, 9), lead: 0.07,
  leave: fading(0.16),
  settle: since => since <= 0 ? 0 : 1 - exp(-9.5 * since) * (cos(15 * since) + 0.63 * sin(15 * since)),
  /** A row for every word, except that little ones share, and so do words sung too fast to follow one by one. */
  stack(list) {
    const rows = [], size = w => bare(w.text).length;
    for (let i = 0; i < list.length;) {
      const from = i;
      let letters = size(list[i++]);
      for (; i < list.length; i++) {
        const last = list[i - 1], word = list[i], more = size(word), quick = word.start - list[from].start < 0.3;
        if (/[,.!?;:]$/.test(last.text) || !(quick && letters + more <= 10 || minor(last) && (minor(word) ? letters + more <= 8 : letters <= 3 && letters + more <= 9))) break;
        letters += more;
      }
      rows.push([from, i - from]);
    }
    return rows;
  },
  lay(s, line) {
    return s.keep(`reel ${line.key ?? line.id}`, () => {
      const { box } = s, u = min(box.h / 320, max(box.w / 700, 0.62)), big = 138 * u, radius = 250 * u, random = dice(line.id * 7919 + line.words.length), list = line.words, stack = this.stack(list), little = list.map(minor), star = stressed(list), starred = stack.findIndex(([from, count]) => star < from + count);
      let y = 0;
      const rows = stack.map(([from, count], r) => {
        // The word that carries the line is big, and big and small rows take turns from there. Little words stay little.
        const its = list.slice(from, from + count), quiet = its.every(minor);
        let size = big * (quiet ? 0.46 : (r - starred) % 2 ? 0.58 : 1), tall, widths, xs;
        const sets = its.map(w => set('sans', plain(w.text))), pictures = its.map(w => PICTURES[plain(w.text)]);
        for (; ;) {
          tall = its.map((_, k) => little[from + k] && !quiet ? size * 0.52 : size);
          widths = sets.map((w, k) => w.width * tall[k] / 1000 + (pictures[k] ? tall[k] * 0.9 : 0));
          xs = across(widths, [0, count], size * 0.24);
          if (-2 * xs[0] <= box.w * 0.9 || size < 16) break;
          size *= 0.98 * box.w * 0.9 / (-2 * xs[0]);
        }
        const row = { top: y, base: y + size * 0.76, cards: its.map((word, k) => {
          const w = from + k, h = tall[k], right = xs[k] + sets[k].width * h / 1000, foot = max(0, sets[k].ink.b * h / 1000), next = list[w + 1], bend = (g, x, k) => g.rings.map(ring => Float32Array.from(ring, (v, i) => v * k + (i % 2 ? 0 : x)));
          const picture = pictures[k] && glyph('emoji', pictures[k]), ph = h * 0.78 / 1000, middle = picture && [(picture.ink.l + picture.ink.r) / 2, (picture.ink.t + picture.ink.b) / 2];
          return { word, until: next ? min(next.start - this.lead, word.end + 0.5) : word.end + 0.35, left: xs[k], right, size: h, foot: foot + h * 0.09, lean: (random() - 0.5) * 0.5, px: right + h * 0.58,
            letters: sets[k].letters.map(l => ({ rings: bend(l, xs[k] + l.x * h / 1000, h / 1000), middle: xs[k] + (l.x + l.width / 2) * h / 1000 })), picture: picture && picture.rings.map(ring => Float32Array.from(ring, (v, i) => (v - middle[i % 2]) * ph)) };
        }) };
        row.bottom = row.base + max(...row.cards.map(card => card.foot - card.size * 0.09));
        y = row.bottom + big * 0.24;
        return row;
      });
      // Up to three rows stay in view, down to the newest: where that puts the drum at each row, and how each row slides to keep the words sung so far centred.
      const tallOf = (a, b) => 2 * radius * sin(min(1.5, (rows[b].bottom - rows[a].top) / 2 / radius)), stops = rows.map((row, last) => {
        let first = last;
        while (first > 0 && last - first < 2 && tallOf(first - 1, last) <= box.h * 0.84) first--;
        return [row.cards[0].word.start - 0.16, (rows[first].top + row.bottom) / 2];
      });
      for (const row of rows) row.slides = row.cards.map((card, k) => [card.word.start - this.lead, -(row.cards[0].left + (card.picture ? card.px + card.size * 0.35 : card.right)) / 2]);
      const poses = list.map((w, k) => { const side = k % 2 ? -1 : 1; return [w.start - this.lead, side * (7 + 9 * random()), 14 * (random() - 0.5), -side * 3 * random()]; });
      return { u, radius, rows, stops, poses };
    });
  },
  draw(s, { lines, i, t }) {
    const { c, box, pal } = s, { u, radius, rows, stops, poses } = this.lay(s, lines[i]), roll = follow(this.roll, stops, t), pose = n => follow(this.swing, [[-1e9, 0], ...poses.map(p => [p[0], p[n]])], t) * Math.PI / 180;
    const yaw = pose(1) + 0.052 * sin(t * 0.9), pitch = pose(2) + 0.035 * sin(t * 0.7 + 1), lean = pose(3), [cy, sy, cp, sp, cl, sl] = [cos(yaw), sin(yaw), cos(pitch), sin(pitch), cos(lean), sin(lean)];
    // Pale accents, such as yellow, carry dark type; the rest are deepened until white reads on them.
    const pale = (0.3 * pal.accent[0] ** 2 + 0.59 * pal.accent[1] ** 2 + 0.11 * pal.accent[2] ** 2) / 65025 > 0.48, block = pale ? pal.accent : mix(pal.accent, pal.ink, 0.2), hot = pale ? pal.ink : WHITE, sung = mix(pal.accent, pal.text, 0.4), alpha = c.globalAlpha;
    for (const row of rows) {
      const turn = abs((row.top + row.bottom) / 2 - roll) / radius, fade = 1 - smooth((turn - 0.75) / 0.45);
      if (turn > 1.3 || fade < 0.01 || t < row.slides[0][0]) continue;
      const shift = follow(this.slide, row.slides, t);
      /** Where a point of the row shows: so far across, so far below the baseline, and so far out from the drum's face. */
      const see = (x, y, rise = 0) => {
        x += shift;
        const angle = (row.base + y - roll) / radius, r = radius + rise - x * x / (1900 * u);   // the drum is a barrel: its ends fall away
        const y0 = r * sin(angle), z0 = radius - r * cos(angle), x1 = x * cl - y0 * sl, y1 = x * sl + y0 * cl, x2 = x1 * cy + z0 * sy, z2 = -x1 * sy + z0 * cy, y3 = y1 * cp - z2 * sp, z3 = y1 * sp + z2 * cp, k = 1 / (1 + z3 / (950 * u));
        return [box.x + box.w / 2 + x2 * k, box.y + box.h / 2 + y3 * k];
      };
      const fill = (shapes, colour, bend) => {
        c.beginPath();
        for (const ring of shapes) { for (let i = 0; i < ring.length; i += 2) { const [x, y] = bend(ring[i], ring[i + 1]); i ? c.lineTo(x, y) : c.moveTo(x, y); } c.closePath(); }
        c.fillStyle = css(colour); c.fill();
      };
      for (const card of row.cards) {
        const since = t - card.word.start + this.lead;
        if (since <= 0) continue;
        const middle = card.size * -0.36, flipped = x => since > 1 ? 1 : this.settle(since - 0.08 * (x - card.left) / (card.right - card.left));   // a word flips up from left to right, like flaps on a station board
        const bend = (x, y) => { const turn = 1.5 * (1 - flipped(x)), up = y - middle; return see(x, middle + up * cos(turn), -up * sin(turn) + 60 * u * turn); };
        c.globalAlpha = alpha * fade * min(1, since / 0.05);
        const pad = card.size * 0.1, wide = card.right - card.left + 2 * pad, from = card.left - pad + wide * smooth((t - card.until) / 0.16), to = card.left - pad + wide * smooth(since / 0.16);
        if (to - from > 0.5) {
          const edge = [], parts = 12;
          for (let n = 0; n <= parts; n++) edge.push(from + (to - from) * n / parts, card.size * -0.81);
          for (let n = 0; n <= parts; n++) edge.push(to - (to - from) * n / parts, card.foot);
          fill([edge], block, bend);
        }
        const up = card.letters.filter(l => flipped(l.middle) > 0.05), on = l => l.middle >= from && l.middle <= to;
        fill(up.filter(l => !on(l)).flatMap(l => l.rings), sung, bend);
        fill(up.filter(on).flatMap(l => l.rings), hot, bend);
        if (!card.picture || since < 0.1) continue;
        // The picture spins in just after, floating a little off the drum.
        const grown = this.settle(since - 0.1), spin = 2.8 * (1 - grown) + 1.6 * card.lean, tilt = card.lean + 0.07 * sin(t * 2.3 + card.lean * 40);
        c.globalAlpha = alpha * fade * min(1, (since - 0.1) / 0.05);
        fill(card.picture, block, (px, py) => { const x = grown * (px * cos(tilt) - py * sin(tilt)), y = grown * (px * sin(tilt) + py * cos(tilt)); return see(card.px + x * cos(spin), middle + y, 22 * u + x * sin(spin)); });
      }
    }
    c.globalAlpha = alpha;
  },
};

/** Every line is a constellation: a spark runs from star to star, and each word is large while it is sung, then small beside its star. */
const sky = {
  name: 'Night Sky', gloom: 0.42,
  own: own('#C3B2F5', '#F2B3CB', '#F4F0FA', '#0F0C1A', ['#142A5C', 0.02, 0.1], ['#3B2A5E', 0.45, 0.3], ['#6E3560', 0.95, 0.35], ['#1B2350', 0.15, 0.95], ['#7A3A5E', 0.95, 0.95], ['#40295A', 0.6, 0.75]),
  pan: spring(14, 7), lead: 0.07, small: 0.42,
  /** A star's radius, its word's scale, and how far below the star the word's baseline is. */
  stand(ink, side, big, past, grown = 1) {
    const scale = grown * (1 - (1 - this.small) * past), radius = big * 0.4 * grown * (1 - 0.46 * past), gap = big * 0.45 * scale;
    return [radius, scale, side > 0 ? radius + gap - ink.t * scale : -radius - gap - ink.b * scale];
  },
  /** What a word covers, being sung (past = 0) or sung (1), with some room round it. */
  box({ x, y, side }, ink, big, past, rx = 0, ry = 0) {
    const [, scale, down] = this.stand(ink, side, big, past);
    return [x + ink.l * scale - rx, y + down + ink.t * scale - ry, x + ink.r * scale + rx, y + down + ink.b * scale + ry];
  },
  /** How badly a constellation is laid out: words over words, stars or lines, words out of the field, sharp turns, uneven steps, a flat path. */
  faults(stars, inks, field, big, step) {
    const n = stars.length, meet = (a, b) => a[0] < b[2] && b[0] < a[2] && a[1] < b[3] && b[1] < a[3], holds = (a, x, y) => x > a[0] && x < a[2] && y > a[1] && y < a[3];
    const crosses = (a, b, box) => { for (let k = 0; k < 25; k++) if (holds(box, a.x + (b.x - a.x) * k / 24, a.y + (b.y - a.y) * k / 24)) return true; return false; };
    let faults = 0;
    for (let i = 0; i < n; i++) {
      const large = this.box(stars[i], inks[i], big, 0, big * 0.2, big * 0.12), small = this.box(stars[i], inks[i], big, 1, big * 0.16, big * 0.1), whole = this.box(stars[i], inks[i], big, 0);
      faults += 4 * (max(0, field.y - min(whole[1], stars[i].y - big * 0.4)) + max(0, max(whole[3], stars[i].y + big * 0.4) - field.y - field.h)) + 4 * (max(0, field.x - whole[0]) + max(0, whole[2] - field.x - field.w));
      for (let j = 0; j < n; j++) {
        const other = this.box(stars[j], inks[j], big, 1), there = j < i && (meet(large, j === i - 1 ? this.box(stars[j], inks[j], big, 0.4) : other) || holds(large, stars[j].x, stars[j].y));
        if (there || j !== i && (meet(small, other) || holds(small, stars[j].x, stars[j].y) || hypot(stars[j].x - stars[i].x, stars[j].y - stars[i].y) < big * 0.9)) faults += 40;
        if (j > 0 && (j <= i + 1 && crosses(stars[j - 1], stars[j], large) || crosses(stars[j - 1], stars[j], small))) faults += 25;
      }
      if (i > 0) faults += 5 * abs(Math.log(hypot(stars[i].x - stars[i - 1].x, stars[i].y - stars[i - 1].y) / (step * 1.15)));
    }
    if (n > 1) faults += 14 * max(0, 0.6 - (max(...stars.map(s => s.y)) - min(...stars.map(s => s.y))) / field.h);
    return faults;
  },
  /** Finds places for a line's stars: the best of many random paths across the field. Every other line runs from right to left. */
  chart(s, line) {
    return s.keep(`sky ${line.key ?? line.id}`, () => {
      const { box } = s, big = min(box.h / 340, max(box.w / 900, 0.55)) * 74, k = big / 1000, field = { x: box.x + box.w * 0.02, y: box.y, w: box.w * 0.96, h: box.h }, n = line.words.length, random = dice(line.id * 7919 + 3), step = min(field.w / n, big * 3.6), way = line.id % 2 ? -1 : 1;
      const shapes = line.words.map(w => { const one = set('semi', plain(w.text)), fit = min(1, field.w * (n > 1 ? 0.6 : 0.96) / (one.width * k)), half = (one.ink.r - one.ink.l) * k * fit / 2; return { path: one.path, k: k * fit, dx: (one.ink.l + one.ink.r) / 2, ink: { l: -half, r: half, t: one.ink.t * k * fit, b: one.ink.b * k * fit } }; }), inks = shapes.map(shape => shape.ink);
      let best, least = Infinity;
      for (let attempt = 0; attempt < 900 && least > 1; attempt++) {
        const only = attempt < 60 ? -1 : floor(random() * n), stars = best && only >= 0 ? best.map(star => ({ ...star })) : inks.map(() => ({}));   // the first tries are all new; the later ones move one star of the best
        for (let i = 0; i < n; i++) if (only < 0 || only === i) { stars[i].x = clamp(field.x + field.w / 2 + (i + (n > 1 ? 0.7 * (random() - 0.5) : 0) - (n - 1) / 2) * way * step, field.x + inks[i].r, field.x + field.w - inks[i].r); stars[i].y = field.y + field.h * (n > 1 ? random() : 0.3); }
        for (let i = 0; i < n; i++) if (only < 0 || only === i) stars[i].side = (stars[i].y < (stars[max(0, i - 1)].y + stars[min(n - 1, i + 1)].y) / 2) === (random() < 0.85) ? -1 : 1;   // most words stand on the side the lines don't come from
        const faults = this.faults(stars, inks, field, big, step);
        if (faults < least) [least, best] = [faults, stars];
      }
      return { big, stars: best.map((star, i) => ({ ...star, ...shapes[i], word: line.words[i] })) };
    });
  },
  spike(c, x, y, wide, high, waist) {
    const w = high * waist;
    c.beginPath();
    [[0, -high], [w, -w], [wide, 0], [w, w], [0, high], [-w, w], [-wide, 0], [-w, -w]].forEach(([dx, dy]) => c.lineTo(x + dx, y + dy));
    c.closePath(); c.fill();
  },
  /** One constellation, and how far it has faded and drifted up. */
  shine(s, line, t, gone) {
    const { c, pal } = s, { big, stars } = this.chart(s, line), shown = 1 - gone, alpha = c.globalAlpha;
    c.save();
    c.translate(0, -24 * smooth(gone));
    c.lineCap = 'round';
    stars.forEach((to, i) => {
      if (!i) return;
      const from = stars[i - 1], travel = clamp((to.word.start - from.word.start) * 0.8, 0.05, 0.34), since = t - to.word.start + this.lead, run = smooth((since + travel) / travel);
      if (run <= 0) return;
      const x = from.x + (to.x - from.x) * run, y = from.y + (to.y - from.y) * run, lit = shown * (1 - smooth(since / 0.14)), line1 = (ax, ay, stroke, width) => { c.strokeStyle = stroke; c.lineWidth = width; c.beginPath(); c.moveTo(ax, ay); c.lineTo(x, y); c.stroke(); };
      line1(from.x, from.y, css(pal.text, 0.42 * shown), big * 0.034);
      if (lit <= 0) return;
      // A spark draws the line, and goes out as the star comes on.
      const back1 = max(0, run - 0.5), tx = from.x + (to.x - from.x) * back1, ty = from.y + (to.y - from.y) * back1, g = c.createLinearGradient(tx, ty, x, y);
      g.addColorStop(0, css(pal.text, 0)); g.addColorStop(1, css(pal.text, lit));
      line1(tx, ty, g, big * 0.06);
      shine(c, x, y, big * 0.6, pal.accent, 0.9 * lit);
      c.fillStyle = css(pal.text, lit); c.beginPath(); c.arc(x, y, big * 0.055, 0, TAU); c.fill();
    });
    stars.forEach((star, i) => {
      const since = t - star.word.start + this.lead, next = stars[i + 1], past = next ? smooth((t - next.word.start + this.lead) / 0.36) : 0, light = smooth(since / 0.1) * shown;
      if (light <= 0) return;
      const [radius, scale, down] = this.stand(star.ink, star.side, big, past, back(since / 0.42)), flash = exp(-5 * since), twinkle = radius * (1 + 0.07 * past * sin(t * 2.1 + i * 2));
      shine(c, star.x, star.y, radius * (3.6 + 1.8 * flash), pal.accent, light * (0.62 - 0.3 * past + 0.38 * flash));
      c.fillStyle = css(pal.text, light * (0.35 * (1 - past) + 0.5 * flash)); this.spike(c, star.x, star.y, radius * (1.7 + 2.4 * flash), radius * (1.5 + 0.4 * flash), 0.03);
      c.fillStyle = css(pal.text, light); this.spike(c, star.x, star.y, twinkle, twinkle, 0.27);
      c.save();
      c.translate(star.x, star.y + down); c.scale(scale * star.k, scale * star.k); c.translate(-star.dx, 0);
      c.fillStyle = css(mix(pal.text, pal.accent, 0.3 * past), light * (1 - 0.12 * past)); c.fill(star.path);
      c.restore();
    });
    c.restore();
    c.globalAlpha = alpha;
  },
  leave(s, { lines, i, t }, gone) { if (gone < 0.35) this.shine(s, lines[i], t, gone / 0.35); },
  draw(s, { lines, i, t, first }) {
    const { c, box, pal } = s, since = t - cut(lines[i]), { stars } = this.chart(s, lines[i]), alpha = c.globalAlpha;
    const dust = s.keep('sky dust', () => { const random = dice(11); return Array.from({ length: 5 }, () => Array.from({ length: ceil(s.w * s.h / 26000) }, () => [random() * s.w, random() * s.h, 0.6 + 1.3 * random() ** 2])); });
    // The sky turns a little toward the word being sung.
    const pan = axis => follow(this.pan, [[-1e9, 0], ...stars.map(star => [star.word.start - this.lead, (axis === 'x' ? box.x + box.w / 2 - star.x : box.y + box.h / 2 - star.y) * 0.1])], t), px = pan('x'), py = pan('y');
    dust.forEach((layer, k) => {
      c.fillStyle = css(pal.text, 0.13 * (k + 1) * (0.7 + 0.3 * sin(t * (0.6 + 0.3 * k) + k)));
      c.beginPath();
      for (const [x, y, r] of layer) { const dx = x + px * 0.14 * (k + 1), dy = y + py * 0.14 * (k + 1); c.moveTo(dx + r, dy); c.arc(dx, dy, r, 0, TAU); }
      c.fill();
    });
    if (!first && since < 0.35) this.shine(s, lines[i - 1], t, since / 0.35);
    c.save(); c.translate(px, py); this.shine(s, lines[i], t, 0); c.restore();
    c.globalAlpha = alpha;
  },
};

export const STYLES = { flow, elastic, ransom, neon, led, editorial, vinyl, reel, sky };
Object.assign(PICTURES, FACES.emoji?.words);

// ---------------------------------------------------------------- the lights round it

/** Light round the edges of a screen, that swells with the bass. */
export class Rim {
  static across = 96; static down = 60; static rows = 64;
  constructor() {
    this.columns = 2 * (Rim.across + Rim.down);
    this.c = sheet(this.columns, Rim.rows);
    this.data = this.c.createImageData(this.columns, Rim.rows);
    this.now = Array.from({ length: this.columns }, () => [0, 0, 0]);
    this.age = 0;
  }
  /** The palette's colour at a point of the edge, 0 to 1 all the way round. Like the cover's own colours there, but as light. */
  colourAt(along) {
    const { across, down } = Rim;
    let p = (along % 1) * this.columns;
    const [x, y] = p < across ? [p / across, 0] : (p -= across) < down ? [1, p / down] : (p -= down) < across ? [1 - p / across, 1] : [0, 1 - (p - across) / down];
    let l = 0, a = 0, b = 0, total = 0;
    for (const [lx, ly, L, A, B, weight] of this.lights) {
      const d = (x - lx) ** 2 + (y - ly) ** 2 + 0.03, w = weight / (d * d);
      l += L * w; a += A * w; b += B * w; total += w;
    }
    return [l / total, a / total, b / total];
  }
  /** Works out one frame. Beat: how hard the music hit so many seconds ago, 0 to 1. A new palette melts in. */
  paint(colours, dt, beat, reach = 170) {
    this.age += dt;
    const melt = this.colours ? 1 - exp(-dt * 4) : 1, { data } = this.data, deep = reach / Rim.rows, far = reach / 170;
    if (this.colours !== colours) {
      this.colours = colours;
      this.lights = [...colours.field, [colours.accent, 0.2, 0], [colours.second, 0.8, 1]].map(([c, x, y]) => {
        const [h, s] = toHsl(...c);
        return [x, y, ...toLab(hsl(h, min(1, s * 1.3), 0.6 + 0.25 * max(0, 1 - s / 0.35))), 0.04 + s * s];
      });
    }
    const start = (Rim.across + Rim.down + Rim.across / 2) / this.columns, body = [0, 0, 0], hot = [0, 0, 0];   // beats start in the middle of the bottom edge
    for (let i = 0; i < this.columns; i++) {
      const along = (i + 0.5) / this.columns, turn = TAU * along, to = this.colourAt(along + this.age / 70), c = this.now[i];
      for (let n = 0; n < 3; n++) c[n] += (to[n] - c[n]) * melt;
      // Slow swells drift along the edge, from nearly dark to bright.
      const swell = smooth(0.5 + 0.28 * sin(3 * turn - 0.55 * this.age) + 0.2 * sin(5 * turn + 0.4 * this.age + 1) + 0.12 * sin(9 * turn - 0.9 * this.age + 2)), away = abs(along - start), hit = beat(0.6 * min(away, 1 - away));   // it runs up both sides and meets at the top
      const thick = (1 + 7 * swell + hit * (3 + 15 * swell)) * far, spill = (14 + 38 * swell + hit * (18 + 46 * swell)) * far, solid = 0.92 * min(1, 0.3 + 0.7 * swell + 0.5 * hit), fall = exp(-deep / spill), cool = exp(-deep / (2.5 + 0.25 * thick));
      let faint = 0.12 + 0.46 * swell + hit * (0.18 + 0.2 * swell), white = 0.3 + 0.55 * hit;
      fromLab(...c, body, 0); fromLab(c[0] + (1 - c[0]) * 0.75, c[1] * 0.35, c[2] * 0.35, hot, 0);
      for (let row = 0; row < Rim.rows; row++) {
        const y = max(0, row - 0.5) * deep, alpha = 1 - (1 - solid * (1 - smooth((y - thick * 0.5) / (5 * far + thick)))) * (1 - faint * (1 - smooth(y / reach))), k = (row * this.columns + i) * 4;
        for (let n = 0; n < 3; n++) data[k + n] = body[n] * (1 - white) + hot[n] * white;
        data[k + 3] = 255 * alpha;
        faint *= row ? fall : sqrt(fall); white *= row ? cool : sqrt(cool);
      }
    }
    this.c.putImageData(this.data, 0, 0);
    this.reach = reach;
  }
  /** Lays the light along the four edges of a box. */
  draw(c, w, h) {
    const { across, down, rows } = Rim;
    for (let edge = 0; edge < 4; edge++) {
      const first = (edge >> 1) * (across + down) + edge % 2 * across, count = edge % 2 ? down : across, deep = this.reach / rows;
      c.save();
      c.translate(edge === 1 || edge === 2 ? w : 0, edge > 1 ? h : 0); c.rotate(edge * Math.PI / 2);
      c.drawImage(this.c.canvas, first, 0, count, rows, 0, -deep, edge % 2 ? h : w, this.reach);
      c.restore();
    }
  }
}

/** A cover seen through ribbed glass, as large as the screen. */
export class Glass {
  /** Makes a cover ready: softened, going on past its edges, and if it is pale, brought down to where lyrics read on it. */
  constructor(cover) {
    const side = 160, unit = side / 1.4, c = sheet(side, side, { willReadFrequently: true }), small = sheet(unit, unit, { willReadFrequently: true });   // kept off the graphics chip, as fetching pictures back from it is slow
    small.imageSmoothingQuality = 'high'; small.drawImage(cover, 0, 0, unit, unit);
    c.translate(unit * 0.2, unit * 0.2);
    for (let x = -1; x < 2; x++) for (let y = -1; y < 2; y++) { c.save(); c.translate((x + 0.5) * unit, (y + 0.5) * unit); c.scale(x ? -1 : 1, y ? -1 : 1); c.drawImage(small.canvas, -unit / 2 - 0.5, -unit / 2 - 0.5, unit + 1, unit + 1); c.restore(); }
    const data = c.getImageData(0, 0, side, side), px = data.data, lab = [], r = 2;
    for (let pass = 0; pass < 3; pass++) for (const [step, jump] of [[4, side * 4], [side * 4, 4]]) {
      const line = new Float32Array(side);
      for (let l = 0; l < side; l++) for (let n = 0; n < 3; n++) {
        for (let i = 0; i < side; i++) line[i] = px[l * jump + i * step + n];
        let sum = 0;
        for (let i = -r; i <= r; i++) sum += line[clamp(i, 0, side - 1)];
        for (let i = 0; i < side; i++) { px[l * jump + i * step + n] = sum / (2 * r + 1); sum += line[min(side - 1, i + r + 1)] - line[max(0, i - r)]; }
      }
    }
    for (let i = 0; i < px.length; i += 4) lab.push(toLab(px.subarray(i, i + 3)));
    const some = lab.filter((_, i) => i % 23 === 0).map(c => c[0]).sort((a, b) => a - b), brightest = some[floor(some.length * 0.92)], down = 1 - min(1, 0.8 / brightest);
    lab.forEach(([l, a, b], i) => { const light = 1 - down * clamp((l - 0.35) / 0.55), colour = sqrt(1 / light); fromLab(l * light, a * colour, b * colour, px, i * 4); });
    c.putImageData(data, 0, 0);
    this.soft = c.canvas;
  }
  /** The light on the ribs, for a size: it catches the left edge of every rib, and the right one turns away from it. */
  static light(w, h, scale) {
    const c = sheet(w * scale, h * scale), rib = round(h / 21.5);
    c.scale(scale, scale);
    for (let x = 0; x < w; x += rib) {
      const g = c.createLinearGradient(x, 0, x + rib, 0);
      for (const [stop, shade, alpha] of [[0, 255, 0.26], [0.06, 255, 0.12], [0.15, 255, 0.035], [0.3, 255, 0], [0.301, 0, 0], [0.55, 0, 0], [0.7, 0, 0.03], [0.85, 0, 0.13], [1, 0, 0.33]]) g.addColorStop(stop, `rgba(${shade},${shade},${shade},${alpha})`);
      c.fillStyle = g; c.fillRect(x, 0, rib, h);
    }
    c.save(); c.translate(w * 0.36, h * 0.22); c.scale(w * 1.12, h * 1.2);
    const dark = c.createRadialGradient(0, 0, 0, 0, 0, 1);
    for (const [stop, alpha] of [[0.15, 0], [0.5, 0.17], [0.75, 0.34], [1, 0.52]]) dark.addColorStop(stop, `rgba(0,0,0,${alpha})`);
    c.fillStyle = dark; c.fillRect(-1, -1, 2, 2); c.restore();
    c.setTransform(1, 0, 0, 1, 0, 0); c.globalAlpha = 0.4; c.fillStyle = c.createPattern(grain(), 'repeat'); c.fillRect(0, 0, c.canvas.width, c.canvas.height);
    return c.canvas;
  }
  /** Draws the slices where they are at time t. Shown: how many of the ribs have turned to this cover, 0 to 1, from the left. */
  draw(c, w, h, t, shown = 1) {
    const rib = round(h / 21.5), cover = max(w / 1.19, h * 1.06), side = this.soft.width, count = ceil(w / rib), alpha = c.globalAlpha;
    for (let i = 0; i < count; i++) {
      const on = smooth(shown * 1.6 - i / count * 0.6);
      if (on <= 0) continue;
      const x = ((i + 0.5) * rib - w / 2) / cover + 0.012 * sin(i * 0.42 + t * 0.35) + 0.006 * sin(i * 0.9 - t * 0.22), y = 0.02 * sin(i * 0.33 + t * 0.4) + 0.01 * sin(i * 0.71 - t * 0.27) - 0.02, wide = 3 * rib / cover, high = h / cover;
      c.globalAlpha = alpha * on;
      c.drawImage(this.soft, clamp(0.5 + (x - wide / 2) / 1.4) * side, clamp(0.5 + (y - high / 2) / 1.4) * side, wide / 1.4 * side, min(1, high / 1.4) * side, i * rib, 0, rib, h);
    }
    c.globalAlpha = alpha;
  }
}
