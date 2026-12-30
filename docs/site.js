// The page: keeps the song's time, and draws what is in view.
import { LINES, LENGTH, BEATS } from './song.js';
import { Stage, STYLES, Rim, Glass, fromCover, set, css, mix, clamp, smooth, cut } from './stage.js';

const $ = (query, from = document) => from.querySelector(query), $$ = (query, from = document) => [...from.querySelectorAll(query)];
const calm = matchMedia('(prefers-reduced-motion: reduce)');   // then nothing moves by itself: every picture is a line sung to its end
const upright = matchMedia('(max-aspect-ratio: 1/1), (max-width: 899px) and (min-height: 541px)');   // as in site.css
const seconds = () => performance.now() / 1000;

const lines = LINES.map(([style, words], k) => ({ id: k, style, words: words.map(([text, start, end]) => ({ text, start, end })) }));

// ---------------------------------------------------------------- the song

const LEAD = 0.2, ROUND = 1.2;   // the file starts a little before the song. The song goes round from this far in, so that its last word can ring on over its first beat
let audio, tune, source, playing = false, zero = seconds();   // zero: when the song was at its start

const lag = () => audio.outputLatency || audio.baseLatency || 0;
/** How long the song has been going round, in seconds, whether it can be heard or not. */
const now = () => Math.max(0, playing ? audio.currentTime - zero - lag() : seconds() - zero);
/** How hard the bass hit so many seconds before a time, 0 to 1. */
function beat(t, ago) {
  const at = ((t - ago) % LENGTH + LENGTH) % LENGTH * 50, i = Math.floor(at), level = k => BEATS.charCodeAt(k % BEATS.length) - 48;
  return (level(i) + (level(i + 1) - level(i)) * (at - i)) / 9;
}

const label = $('.big[data-sound] > span'), say = (text, more = '') => { label.innerHTML = `${text}<span class="more">${more}</span>`; };   // small screens show the first word only
function tell() {
  say(...playing ? ['Mute', ' the song'] : ['Play', ' with sound']);
  document.documentElement.classList.toggle('playing', playing);
  $('.mini').setAttribute('aria-label', playing ? 'Mute the song' : 'Play the song');
}
/** Lets the song be heard, from where the words are. Where the browser holds sound back until the first click, this waits for it. */
async function play() {
  try {
    audio ??= new AudioContext();
    tune ??= fetch('song.mp3').then(answer => answer.arrayBuffer()).then(data => audio.decodeAudioData(data));
    tune.catch(() => {});   // told below, once somebody has asked for sound
    await audio.resume();
    if (playing) return;   // asked twice while it was waiting
    say('Loading…');
    const buffer = await tune;
    if (playing) return;
    source = new AudioBufferSourceNode(audio, { buffer, loop: true, loopStart: LEAD + ROUND, loopEnd: LEAD + ROUND + LENGTH });
    const volume = new GainNode(audio, { gain: 0 }), at = audio.currentTime + 0.08;
    zero = audio.currentTime - lag() - now();
    volume.gain.setValueAtTime(0, at); volume.gain.linearRampToValueAtTime(1, at + 0.4);
    source.connect(volume).connect(audio.destination);
    source.start(at, LEAD + (at - zero) % LENGTH);
    playing = true;
  } catch (error) {
    console.error(error);
    tune = null;
    return say('No sound', ' here, sorry');
  }
  for (const kind of ['click', 'keydown']) removeEventListener(kind, wake);
  tell();
}
function mute() {
  const t = now();
  source.stop();
  playing = false; zero = seconds() - t;   // the words go on without it
  tell();
}
/** The first click, tap or scrolling key anywhere starts the song, except on the sound buttons, which do so themselves, and on links that leave the page. */
function wake({ type, key, target }) {
  const fits = type === 'click' ? !target.closest('a[href^="http"]') : /^( |Arrow|Page)/.test(key);
  if (fits && !target.closest('[data-sound]')) play();
}
$$('[data-sound]').forEach(b => b.addEventListener('click', () => playing ? mute() : play()));
document.addEventListener('visibilitychange', () => { if (playing) document.hidden ? audio.suspend() : audio.resume(); });   // no song from a tab nobody sees

// ---------------------------------------------------------------- the stage and its dock

const hero = { root: $('.hero'), stage: new Stage($('#stage')), held: '' };
hero.pick = line => hero.held || line.style;
hero.fit = () => {
  const { width, height, top } = hero.root.getBoundingClientRect(), side = parseFloat(getComputedStyle($('.front')).paddingLeft), y = $('.bar').offsetHeight + 8;
  const h = Math.max(120, $('.front').getBoundingClientRect().top - top - y - 30);
  hero.stage.resize(width, height, { x: side, y, w: width - 2 * side, h }, budget);
  hero.stage.dusk = y + h * 0.3;
  hero.root.style.setProperty('--words', `${y + h}px`);
};
hero.draw = (t, dt) => {
  const name = hero.stage.play(lines, t, dt, hero.pick, { length: LENGTH });
  hero.colours = STYLES[name].own;
  if (name !== hero.name) { hero.name = name; tiles.forEach(tile => tile.button.classList.toggle('on', tile.style === name && !hero.held)); }
};

// Each style writes its own name on its tile. Where it may do so, as parts of the tile: x, y, width, height.
const CAMEO = { flow: [0.13, -0.34, 1, 2.1], elastic: [0.1, 0.17, 0.8, 0.66], ransom: [0.02, -0.2, 0.96, 1.4], neon: [0.08, 0.03, 0.84, 1.15], led: [0, 0, 1, 1], editorial: [0.03, -0.2, 0.94, 1.4], vinyl: [0, -0.42, 1, 2.1], reel: [0, -0.03, 1, 1.06] };
const tiles = Object.entries(CAMEO).map(([style, [x, y, w, h]], k) => {
  const button = document.createElement('button'), canvas = document.createElement('canvas'), name = document.createElement('span'), text = STYLES[style].name;
  button.type = 'button'; button.dataset.style = style; button.setAttribute('aria-pressed', false);
  name.className = 'name'; name.textContent = text;
  button.append(canvas, name); $('.dock').append(button);
  const tile = { style, button, stage: new Stage(canvas, { grid: [24, 14] }), line: [{ id: 100 + k, words: [{ text, start: 0.12, end: style === 'flow' ? 0.6 : 1e6 }] }] };
  tile.fit = () => { const W = button.offsetWidth, H = button.offsetHeight; return tile.stage.resize(W, H, { x: x * W, y: y * H, w: w * W, h: h * H }); };
  tile.draw = t => tile.stage.play(tile.line, t, 1, () => style);
  button.addEventListener('pointerenter', () => { tile.since = seconds(); });   // and once more when pointed at
  return tile;
});
$('.dock').addEventListener('click', ({ target }) => {
  const button = target.closest('button');
  if (!button) return;
  hero.held = hero.held === button.dataset.style ? '' : button.dataset.style;
  $$('.dock button').forEach(b => b.setAttribute('aria-pressed', b.dataset.style === hero.held));
  hero.name = null;
});

// ---------------------------------------------------------------- the desktop

const desk = { root: $('.desk'), pin: $('.pin'), screen: $('.screen'), stage: new Stage($('.words'), { over: true }), paper: $('.paper').getContext('2d', { alpha: false }), step: 0, turned: 0, fresh: 1, faded: 1, covers: {} };
const picks = ['elastic', 'flow', 'ransom'];   // the ones that read best over windows

/** Gets a picture ready: what it looks like through the glass, and its colours. */
const develop = picture => ({ glass: new Glass(picture), colours: fromCover(picture) });
async function wear(key, picture, title = '', artist = '') {
  if (!desk.covers[key]) { if (picture.decode) await picture.decode(); desk.covers[key] = develop(picture); }
  if (desk.now) { desk.before = desk.now; desk.fresh = 0; }
  desk.now = desk.covers[key];
  $('.player img').src = picture.src ?? picture.toDataURL('image/jpeg', 0.8);
  $('[data-title]').textContent = title; $('[data-artist]').textContent = artist;
  $$('[data-cover]').forEach(b => b.setAttribute('aria-pressed', b.dataset.cover === key));
}
$$('[data-cover]').forEach(button => button.addEventListener('click', () => { const img = $('img', button); wear(button.dataset.cover, img, ...img.alt.split(' by ')); }));
$('.own input').addEventListener('change', async ({ target }) => {
  const file = target.files[0];
  if (!file) return;
  try {
    const picture = await createImageBitmap(file), side = Math.min(picture.width, picture.height), canvas = Object.assign(document.createElement('canvas'), { width: 560, height: 560 });
    canvas.getContext('2d').drawImage(picture, (picture.width - side) / 2, (picture.height - side) / 2, side, side, 0, 0, 560, 560);
    delete desk.covers.own;
    await wear('own', canvas, file.name.replace(/\.[^.]+$/, ''), 'From your PC');
    $('.own span').textContent = 'Try another of yours';
  } catch { $('.own span').textContent = 'That isn’t a picture I can open'; }
  target.value = '';
});

desk.scroll = () => {
  const { top, height } = desk.root.getBoundingClientRect(), p = clamp(-top / (height - innerHeight)), step = p < 0.3 ? 1 : p < 0.66 ? 2 : 3;
  desk.pin.style.setProperty('--g', upright.matches ? 0 : calm.matches ? +(step > 1) : smooth((p - 0.07) / 0.25).toFixed(4));
  if (step === desk.step) return;
  desk.root.dataset.glow = step === 3 ? 1 : 0;
  if (step > 1 !== desk.step > 1) desk.faded = 0;
  desk.step = step;
  desk.screen.classList.toggle('away', step > 1); desk.pin.classList.toggle('full', step > 1);
  $$('.say', desk.root).forEach(one => one.classList.toggle('here', +one.dataset.step === step));
};
desk.fit = () => {
  const w = desk.screen.offsetWidth, h = desk.screen.offsetHeight, scale = Math.min(devicePixelRatio || 1, 2, Math.sqrt(budget / (w * h))), tall = upright.matches, top = Math.max(h * 0.125, $('.bar').offsetHeight + 12);
  if (desk.w !== w || desk.h !== h || desk.scale !== scale) {
    Object.assign(desk, { w, h, scale, light: Glass.light(w, h, scale) });
    desk.paper.canvas.width = Math.round(w * scale); desk.paper.canvas.height = Math.round(h * scale);
  }
  const box = desk.step > 1 ? tall ? { x: w * 0.06, y: h * 0.16, w: w * 0.88, h: h * 0.62 } : { x: w * 0.06, y: top, w: w * 0.88, h: h * 0.505 - top } : { x: w * 0.13, y: h * 0.46, w: w * 0.74, h: h * 0.36 };
  desk.stage.resize(w, h, box, budget);
};
/** What a mouse does on the drawn desktop, through the lyrics: where it is, and how far it has dragged the notes. In parts of the screen. */
const TRACK = [[0, 34, 78, 0], [1.1, 27, 11.5, 0], [1.5, 27, 11.5, 0], [2.9, 33, 20, 1], [3.3, 33, 20, 1], [4.6, 70, 36, 1], [5.4, 70, 36, 1], [6.6, 33, 20, 1], [7, 33, 20, 1], [8.2, 27, 11.5, 0], [8.6, 27, 11.5, 0], [9.6, 34, 78, 0]];
desk.draw = (t, dt) => {
  const c = desk.paper, { w, h, scale } = desk, pace = calm.matches ? 1 : dt / 1.2;
  desk.turned = clamp(desk.turned + (desk.step > 1 ? pace : -pace * 1.6)); desk.fresh = clamp(desk.fresh + pace); desk.faded = clamp(desk.faded + (calm.matches ? 1 : dt / 0.5));
  c.setTransform(scale, 0, 0, scale, 0, 0);
  if (desk.turned < 1) {   // the wallpaper that was there before
    const g = c.createLinearGradient(0, 0, w * 0.5, h);
    g.addColorStop(0, '#1d2c4d'); g.addColorStop(0.5, '#38406b'); g.addColorStop(1, '#121627');
    c.fillStyle = g; c.fillRect(0, 0, w, h);
  }
  if (desk.turned > 0 && desk.now) {
    if (desk.fresh < 1 && desk.before) desk.before.glass.draw(c, w, h, t);
    desk.now.glass.draw(c, w, h, t, Math.min(desk.turned, desk.fresh));
    c.globalAlpha = smooth(desk.turned); c.drawImage(desk.light, 0, 0, w, h); c.globalAlpha = 1;
  }
  if (desk.now) desk.stage.play(lines, t, dt, ({ id }) => picks[id % picks.length], { length: LENGTH, colours: desk.now.colours });
  desk.stage.canvas.style.opacity = smooth(desk.faded * 2 - 1);
  if (desk.step === 1) {
    const at = calm.matches ? 2.2 : seconds() % 9.6, k = TRACK.findIndex(([when]) => when > at), [from, x, y, drag] = TRACK[k - 1], [to, x2, y2, drag2] = TRACK[k], part = smooth((at - from) / (to - from)), go = (a, b) => a + (b - a) * part;
    $('.hand').style.translate = `${go(x, x2) * w / 100}px ${go(y, y2) * h / 100}px`;
    $('.notes').style.translate = `${go(drag, drag2) * w * 0.06}px ${go(drag, drag2) * h * 0.085}px`;
  }
  $('.time i').style.width = `${t % LENGTH / LENGTH * 100}%`;
};

// ---------------------------------------------------------------- the wall

/** A line with the eighth each word starts on. The beat is the song's, so the wall keeps time with it. */
const beats = (id, start, text) => {
  const parts = text.split(' ').map(part => part.split('@')), words = parts.map(([text, at], k) => ({ text, start: start + at * 0.3, end: start + (parts[k + 1] ? Math.min(+parts[k + 1][1], +at + 3) : +at + 3) * 0.3 - 0.03 }));
  return { id, words };
};
const WALL = {
  elastic: ['Louder@0 than@2 the@3 thunder@4', 'Let@0 the@1 letters@2 breathe@5'],
  ransom: ['Leave@0 the@1 volume@2 where@5 it@6 is@7', 'More@0 songs@2 by@4 midnight@5 or@8 else@9'],
  flow: ['Paper@0 lanterns@2 drifting@4 over@7 sleeping@8 streets@10', 'Every@0 word@2 you@4 whisper@5 lights@8 another@9 star@11'],
  neon: ['Dance@0 slow@3', 'Open@0 late@4'],
  editorial: ['The@0 art@1 of@4 falling@5 quietly@8', 'Dressed@0 in@3 yesterday’s@4 rain@9'],
  led: ['All@0 change@2 for@5 the@6 chorus@7', 'Mind@0 the@2 gap@3 between@6 the@8 beats@9'],
  vinyl: ['Drop@0 the@2 needle@3 and@6 stay@7', 'Spin@0 me@2 round@3 once@6 more@8'],
  reel: ['Coffee@0 and@3 rain@4 and@7 fire@8', 'A@0 train@1 back@4 home@7'],
};
const wall = $$('.wall figure').map((root, k) => {
  const style = root.dataset.style, one = { root, style, stage: new Stage($('canvas', root), { grid: [48, 30] }), lines: WALL[style].map((text, n) => beats(200 + k * 2 + n, n * 4.8, text)) };
  one.fit = () => { const w = root.offsetWidth, h = root.offsetHeight, caption = $('figcaption', root), side = parseFloat(getComputedStyle(caption).paddingLeft), foot = caption.offsetHeight - 58; one.stage.resize(w, h, { x: side, y: h * 0.09 + 8, w: w - 2 * side, h: h * 0.91 - foot - 22 }, budget * 0.6); };
  one.draw = (t, dt) => one.stage.play(one.lines, t + k * 0.6, dt, () => style, { length: 9.6 });
  return one;
});

// ---------------------------------------------------------------- the way out: type that stretches toward the pointer

const end = { root: $('.stretch'), stage: new Stage($('.stretch canvas')), x: 0.5, speed: 0, to: null };
end.fit = () => { const w = end.root.offsetWidth, h = end.root.offsetHeight, side = parseFloat(getComputedStyle($('.how')).paddingLeft); end.stage.resize(w, h, { x: side, y: h * 0.13, w: w - 2 * side, h: h * 0.74 }, budget); };
end.root.addEventListener('pointermove', e => { end.to = e.clientX / innerWidth; });
end.root.addEventListener('pointerleave', () => { end.to = null; });
end.draw = (t, dt) => {
  const s = end.stage, { c, box } = s, colours = STYLES.elastic.own, to = end.to ?? (calm.matches ? 0.22 : 0.5 + 0.5 * Math.sin(seconds() * 0.9));
  for (let left = Math.min(dt, 0.1); left > 0; left -= 1 / 240) { end.speed += (90 * (to - end.x) - 13 * end.speed) / 240; end.x += end.speed / 240; }
  s.field.paint(colours, 0, t, dt);
  c.setTransform(s.scale, 0, 0, s.scale, 0, 0);
  c.imageSmoothingQuality = 'high'; c.drawImage(s.field.c.canvas, 0, 0, s.w, s.h);
  const { letters } = set('poster', 'DOWNLOAD'), hit = calm.matches ? 0 : beat(t, 0);
  // Letters near the pointer take room from the others.
  const near = letters.map((_, i) => Math.exp(-((((i + 0.5) / letters.length - end.x) / 0.17) ** 2))), room = letters.map(({ ink }, i) => (ink.r - ink.l) * (0.62 + (2.1 + 0.5 * hit) * near[i])), gap = box.w * 0.009, unit = (box.w - gap * (letters.length - 1)) / room.reduce((a, b) => a + b);
  let x = box.x;
  letters.forEach(({ path, ink }, i) => {
    const wide = room[i] * unit, tall = box.h * (0.8 + 0.2 * near[i]);
    c.save();
    c.translate(x, box.y + box.h / 2 + tall / 2); c.scale(wide / (ink.r - ink.l), tall / (ink.b - ink.t)); c.translate(-ink.l, -ink.b);
    c.fillStyle = css(mix(colours.text, colours.accent, smooth(near[i] * 1.5 - 0.3))); c.fill(path);
    c.restore();
    x += wide + gap;
  });
};

// ---------------------------------------------------------------- the light round the page

const rim = { light: new Rim(), c: $('.rim').getContext('2d'), power: 0 };
const zones = $$('[data-glow]');
rim.draw = (t, dt) => {
  const zone = zones.find(z => { const { top, bottom } = z.getBoundingClientRect(); return top <= innerHeight * 0.55 && bottom > innerHeight * 0.55; });
  const goal = zone ? Math.max(+zone.dataset.glow, playing ? 0.8 : 0) : 0;
  rim.power += (goal - rim.power) * (calm.matches ? 1 : 1 - Math.exp(-dt * 3.5));
  rim.c.canvas.style.opacity = rim.power.toFixed(3);
  if (rim.power < 0.01) return;
  const middle = wall.find(({ root }) => { const { top, bottom } = root.getBoundingClientRect(); return top <= innerHeight / 2 && bottom > innerHeight / 2; });
  const colours = zone === hero.root ? hero.colours : zone === desk.root ? desk.now?.colours : zone === end.root.parentNode ? STYLES.elastic.own : middle ? STYLES[middle.style].own : rim.light.colours;
  const { canvas } = rim.c, w = innerWidth, h = innerHeight;
  if (canvas.width !== w || canvas.height !== h) { canvas.width = w; canvas.height = h; }
  if (calm.matches && rim.light.colours !== colours) rim.light.colours = null;
  rim.light.paint(colours ?? STYLES.flow.own, calm.matches ? 0 : dt, ago => calm.matches ? 0.25 : beat(t, ago), Math.min(170, 60 + w * 0.075));
  rim.c.clearRect(0, 0, w, h);
  rim.light.draw(rim.c, w, h);
};

// ---------------------------------------------------------------- every frame

let budget = 2.6e6, slow = 0, last = seconds(), count = 0;   // budget: the most pixels a stage may have; it shrinks where frames come late
const inView = new Set(), watch = new IntersectionObserver(all => all.forEach(({ target, isIntersecting }) => inView[isIntersecting ? 'add' : 'delete'](target)), { rootMargin: '60px' });
[hero.root, desk.root, end.root, ...wall.map(one => one.root)].forEach(root => watch.observe(root));

function fit() {
  hero.fit(); desk.fit(); end.fit(); wall.forEach(one => one.fit());
  tiles.forEach(tile => { if (tile.fit()) tile.draw(1.6); });
}
function frame() {
  requestAnimationFrame(frame);   // first, so that one bad frame can't stop the rest
  const at = seconds(), late = at - last, dt = calm.matches ? 1 : Math.min(0.1, late);   // where nothing moves, what changes does so at once
  last = at; count++;
  if (calm.matches && count % 20) return;
  let t = now();
  if (calm.matches) { const line = lines[playing ? Math.max(0, lines.findLastIndex(line => cut(line) <= t % LENGTH)) : 0]; t = line.words.at(-1).end - 0.02; }
  desk.scroll();
  if (inView.has(hero.root)) {
    hero.draw(t, dt);
    for (const tile of tiles) if (tile.since) { const age = at - tile.since; if (!calm.matches) tile.draw(Math.min(1.6, age)); if (age > 1.6) tile.since = 0; }
  }
  if (inView.has(desk.root)) { desk.fit(); desk.draw(t, dt); }
  wall.forEach((one, k) => { if (inView.has(one.root) && (calm.matches || (count + k) % 2)) one.draw(calm.matches ? one.lines[0].words.at(-1).end - 0.02 - k * 0.6 : t, dt * 2); });
  if (inView.has(end.root)) end.draw(t, dt);
  rim.draw(t, dt);
  $('.mini').hidden = inView.has(hero.root) && !playing;
  // Where frames keep coming late, draw fewer pixels.
  slow = clamp(slow + (late > 0.024 ? 1 : -0.5), 0, 90);
  if (slow > 80 && budget > 5e5 && count > 120) { budget *= 0.6; slow = 0; fit(); }
}

// The words on the page come first, then the stage, and then the cover that is only seen further down.
document.fonts.ready.then(() => requestAnimationFrame(() => setTimeout(() => {
  desk.scroll();
  fit();
  addEventListener('resize', fit);
  calm.addEventListener('change', fit);
  document.documentElement.classList.add('live');
  last = seconds(); zero = last - cut(lines[0]);
  requestAnimationFrame(frame);
  if (!calm.matches) {
    if (matchMedia('(hover: hover)').matches) say('Click', ' for sound');
    for (const kind of ['click', 'keydown']) addEventListener(kind, wake);
    play();
  }
  setTimeout(() => wear('blob', $('[data-cover=blob] img'), 'Soft Landing', 'Velvet Abacus'), 150);
})));
