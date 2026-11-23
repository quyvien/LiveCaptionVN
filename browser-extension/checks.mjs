import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import vm from 'node:vm';
import { webcrypto } from 'node:crypto';

const sent = [];
const video = { currentTime: 12.5, playbackRate: 1, readyState: 4, textTracks: [] };
let timer, watch, enabled = false, available = true, rows = [];
const line = text => ({ innerText: text, getClientRects: () => [1], querySelectorAll: () => [] });
const location = { href: 'https://www.youtube.com/watch?v=video123' };
let now = 0;
let relayOk = true;
let cuesNode = { dataset: {}, textContent: '' };
const context = vm.createContext({ URL, location, performance: { now: () => now }, getComputedStyle: () => ({ visibility: 'visible' }),
  setInterval: callback => { timer = callback; },
  document: {
    addEventListener() {},
    querySelector: selector => selector === '.ytp-subtitles-button' ? {
      getAttribute: attr => attr === 'aria-pressed' ? String(enabled) : null
    } : selector.startsWith('video') ? video : null,
    querySelectorAll: () => rows,
    getElementById: id => id === 'livecaptionvn-caption-cues' ? cuesNode
      : ({ textContent: JSON.stringify({ id: 'video123', available, language: 'en' }) })
  },
  chrome: { runtime: { onMessage: { addListener: callback => { watch = callback; } },
    sendMessage: async message => { if (message.state) sent.push(message.state); return { ok: relayOk }; } } } });
vm.runInContext(await readFile(new URL('./content.js', import.meta.url), 'utf8'), context);
await timer(); assert.equal(sent.length, 0);
watch({ type: 'watch', session: 'test' }); await new Promise(setImmediate);
assert.equal(sent.at(-1).captionStatus, 'enable');
enabled = true; await timer(); assert.equal(sent.at(-1).captionStatus, 'waiting');
const first = line('I can'); rows = [first]; await timer();
first.innerText = 'We can do it.'; await timer();
assert.equal(sent.at(-1).liveCaptions.length, 0);
rows = [line('We can do it.')]; video.currentTime = 12.7; await timer();
assert.equal(sent.at(-1).liveCaptions[0].text, 'We can do it.');
assert.equal(sent.at(-1).liveCaptions[0].observed, 12.5);
assert.equal(sent.at(-1).liveCaptions[0].start, undefined);
const firstId = sent.at(-1).liveCaptions[0].id;
rows = []; await timer();
assert.ok(sent.at(-1).liveCaptions[0].id > firstId);
console.log('PASS extension: CC off/waiting, revise before finalizing, repeat in a separate rendered line');

const top = line('First line.');
const bottom = line('Second');
rows = [top, bottom]; await timer();
bottom.innerText = 'Second line.';
rows = [bottom, line('Third line.')]; await timer();
assert.equal(sent.at(-1).liveCaptions[0].text, 'First line.');
rows = []; await timer();
assert.equal(sent.at(-1).liveCaptions[0].text, 'Second line. Third line.');
const stable = line('A rolling caption');
rows = [stable]; await timer();
now += 2500; await timer();
assert.equal(sent.at(-1).liveCaptions[0].text, 'A rolling caption');
stable.innerText += ' revised late'; await timer();
rows = []; await timer();
assert.equal(sent.at(-1).liveCaptions[0].text, 'revised late');

const growing = line('I think');
rows = [growing]; await timer();
now += 2500; await timer();
const prefix = sent.at(-1).liveCaptions[0];
assert.equal(prefix.text, 'I think');
growing.innerText = 'I think this will work'; await timer();
rows = []; await timer();
assert.equal(sent.at(-1).liveCaptions[0]?.text, 'this will work');
assert.equal(sent.at(-1).liveCaptions[0]?.continues, prefix.id);
assert.equal(prefix.observedAgeMs, 2500);
rows = [line('I think')]; await timer();
rows[0].innerText = 'I think this will work'; await timer();
relayOk = false;
rows = []; await timer();
const committed = sent.at(-1).liveCaptions[0];
assert.equal(committed?.text, 'I think this will work');
assert.equal(committed?.continues, undefined);
relayOk = true;
await timer();
assert.equal(sent.at(-1).liveCaptions[0]?.id, committed.id);
await timer();
assert.equal(sent.at(-1).liveCaptions.length, 0);

const rolling = line('We will start start with');
rows = [rolling]; await timer();
rolling.innerText = 'We will begin begin with'; await timer();
rows = [line('begin with the basics.')]; await timer();
rows = []; await timer();
assert.equal(sent.at(-1).liveCaptions[0].text, 'We will begin begin with the basics.');
const repeated = [];
for (const position of [12.8, 12.95]) {
  video.currentTime = position;
  rows = [line('Go go now.')]; await timer();
  rows = []; await timer();
  repeated.push(sent.at(-1).liveCaptions[0]);
}
assert.equal(repeated[0].text, repeated[1].text);
assert.notEqual(repeated[0].observed, repeated[1].observed);
assert.notEqual(repeated[0].id, repeated[1].id);
rows = [line('We should begin with')]; await timer();
now += 2500; await timer();
assert.equal(sent.at(-1).liveCaptions[0].text, 'We should begin with');
rows = [line('begin with the basics.')]; await timer();
rows = []; await timer();
assert.equal(sent.at(-1).liveCaptions[0].text, 'the basics.');
console.log('PASS extension: rolling overlap, middle-word revision and genuine repeated words/cues');

const completed = line('She can hear it.');
rows = [completed]; await timer();
now += 400; await timer();
assert.equal(sent.at(-1).liveCaptions.length, 0);
completed.innerText = 'We can hear it.'; await timer();
now += 479; await timer();
assert.equal(sent.at(-1).liveCaptions.length, 0);
now += 1; await timer();
assert.equal(sent.at(-1).liveCaptions[0].text, 'We can hear it.');
assert.equal(sent.at(-1).liveCaptions[0].observedAgeMs, 880);
await timer();
assert.equal(sent.at(-1).liveCaptions.length, 0);
rows = []; await timer();
assert.equal(sent.at(-1).liveCaptions.length, 0);
console.log('PASS extension: punctuated CC finalizes after 480ms without changes and is relayed only once');

const cue = { startTime: 13, endTime: 14, text: 'Timed English' };
video.textTracks = [{ language: 'en', mode: 'showing', activeCues: [], cues: [cue, {startTime: 18, endTime: 20, text:'Future'}] }];
video.currentTime = 13; video.textTracks[0].activeCues = [cue]; await timer();
assert.equal(sent.at(-1).liveCaptions.length, 0);
video.currentTime = 13.55; await timer();
video.textTracks[0].activeCues = []; await timer();
assert.equal(sent.at(-1).liveCaptions[0].text, 'Timed English');
video.textTracks[0].activeCues = [cue]; await timer();
video.currentTime = 14; video.textTracks[0].activeCues = []; await timer();
assert.equal(sent.at(-1).liveCaptions.length, 0);
const timed = sent.at(-3).liveCaptions[0];
assert.equal(timed.start, 13); assert.equal(timed.end, 14); assert.equal(timed.text, 'Timed English');
const generation = sent.at(-1).generation;
video.paused = true; video.seeking = true; video.currentTime = 40; await timer();
assert.equal(sent.at(-1).paused, true); assert.equal(sent.at(-1).seeking, true);
assert.ok(sent.at(-1).generation > generation);
video.seeking = false; video.textTracks = []; enabled = false; available = false;
await timer(); assert.equal(sent.at(-1).captionStatus, 'unavailable');
location.href = 'https://www.youtube.com/watch?v=nextvid1'; await timer();
assert.equal(sent.at(-1).videoId, 'nextvid1');
console.log('PASS extension: active cues preserve timing, future cues stay unread, seek and video change propagate');

// caption-track.js reads the player's own timedtext response (XHR or fetch) without new requests.
const requests = [];
class FakeXhr {
  constructor() { this.listeners = {}; requests.push(this); }
  open(method, url) { this.url = url; }
  send() {}
  addEventListener(type, callback) { this.listeners[type] = callback; }
  respond(body) { this.responseURL = this.url; this.responseType = ''; this.responseText = JSON.stringify(body); this.listeners.load?.(); }
}
let fetchBody;
const page = vm.createContext({ URL, location: { href: 'https://www.youtube.com/watch?v=nextvid1' }, Date,
  XMLHttpRequest: FakeXhr, JSON, Number, String, Math, Array,
  document: { head: { append: node => { cuesNode = node; } }, createElement: () => ({ dataset: {}, textContent: '' }) },
  window: { fetch: async () => ({ clone: () => ({ text: async () => JSON.stringify(fetchBody) }) }) } });
page.window.window = page.window;
vm.runInContext('var window = globalThis.window;' + await readFile(new URL('./caption-track.js', import.meta.url), 'utf8'), page);
const track = { events: [
  { tStartMs: 1000, dDurationMs: 4000, segs: [{ utf8: 'hello' }, { utf8: ' world', tOffsetMs: 400 }] },
  { tStartMs: 1500, dDurationMs: 10, aAppend: 1, segs: [{ utf8: '\n' }] },
  { tStartMs: 6000, dDurationMs: 2000, segs: [{ utf8: 'Second  line.' }] }] };
const translatedXhr = new page.XMLHttpRequest();
translatedXhr.open('GET', '/api/timedtext?v=nextvid1&lang=en&tlang=vi&fmt=json3'); translatedXhr.send(); translatedXhr.respond(track);
assert.equal(cuesNode.dataset.revision, undefined);
const xhr = new page.XMLHttpRequest();
xhr.open('GET', '/api/timedtext?v=nextvid1&lang=en&kind=asr&fmt=json3'); xhr.send(); xhr.respond(track);
const captured = JSON.parse(cuesNode.textContent);
assert.deepEqual(JSON.parse(JSON.stringify(captured.pieces)), [[1000, 1400, 'hello'], [1400, 5000, 'world'], [6000, 8000, 'Second line.']]);
assert.equal(captured.kind, 'asr');
assert.ok(cuesNode.dataset.revision.startsWith('nextvid1:'));
await timer();
assert.deepEqual(JSON.parse(JSON.stringify(sent.at(-1).captions)), [{ start: 1, end: 1.4, text: 'hello' }, { start: 1.4, end: 5, text: 'world' },
  { start: 6, end: 8, text: 'Second line.' }]);
await timer();
assert.equal(sent.at(-1).captions, undefined);
watch({ type: 'watch', session: 'test2' }); await new Promise(setImmediate);
assert.equal(sent.at(-1).captions.length, 3);
fetchBody = { events: [{ tStartMs: 0, dDurationMs: 900, segs: [{ utf8: 'Fetched.' }] }] };
await page.window.fetch('https://www.youtube.com/api/timedtext?v=nextvid1&lang=en-GB&fmt=json3');
await new Promise(setImmediate); await new Promise(setImmediate);
assert.deepEqual(JSON.parse(cuesNode.textContent).pieces, [[0, 900, 'Fetched.']]);
await timer();
assert.deepEqual(JSON.parse(JSON.stringify(sent.at(-1).captions)), [{ start: 0, end: .9, text: 'Fetched.' }]);
console.log('PASS extension: full English track read from the player response (XHR/fetch), translated tracks ignored, sent once per session');

let listener, removed, updated, connection;
const fetched = [];
let mutedInfo = { muted: false }, httpStatus = 200;
const popup = { url: 'chrome-extension://test/popup.html' };
const chrome = {
  tabs: { query: async () => [{ id: 7, url: location.href }], sendMessage: async () => {},
    get: async () => ({ mutedInfo }),
    update: async (_, { muted }) => { mutedInfo = { muted, extensionId: 'test' }; return { mutedInfo }; },
    onRemoved: { addListener: cb => { removed = cb; } }, onUpdated: { addListener: cb => { updated = cb; } } },
  runtime: { id: 'test', getURL: path => 'chrome-extension://test/' + path, onMessage: { addListener: cb => { listener = cb; } } },
  storage: { session: { get: async () => ({ connection }), set: async value => { connection = value.connection; }, remove: async () => { connection = undefined; } } }
};
const background = vm.createContext({ chrome, URL, AbortSignal, crypto: webcrypto, fetch: async (url, options) => {
  fetched.push({ url, options });
  const status = JSON.parse(options.body).stopped ? 200 : httpStatus;
  return { ok: status === 200, status };
} });
vm.runInContext(await readFile(new URL('./background.js', import.meta.url), 'utf8'), background);
const send = (value, sender) => new Promise(resolve => listener(value, sender, resolve));
const token = 'A'.repeat(48);
assert.equal((await send({ type: 'configure', token }, { url: 'chrome-extension://test/popup.html' })).ok, true);
assert.equal(mutedInfo.muted, true);
assert.equal(JSON.parse(fetched.at(-1).options.body).started, true);
const state = { type: 'state', session: connection.session, state: { position: 43 } };
const from = id => ({ tab: { id }, frameId: 0, url: location.href });
assert.equal((await send(state, from(8))).ok, false);
assert.equal((await send(state, from(7))).ok, true);
mutedInfo = { muted: false };
updated(7, { mutedInfo });
await send(state, from(7));
assert.equal(mutedInfo.muted, true);
assert.equal(fetched.at(-1).url, 'http://127.0.0.1:18765/state');
assert.equal(fetched.at(-1).options.headers['X-LiveCaption-Token'], token);
assert.equal(JSON.parse(fetched.at(-1).options.body).position, 43);
removed(7);
await send(state, from(7));
assert.equal(JSON.parse(fetched.at(-1).options.body).stopped, true);
assert.equal(mutedInfo.muted, false);
mutedInfo = { muted: true, reason: 'user' };
await send({ type: 'configure', token }, popup);
await send({ type: 'disconnect' }, popup);
assert.equal(mutedInfo.reason, 'user');
mutedInfo = { muted: false };
await send({ type: 'configure', token }, popup);
httpStatus = 410;
await send({ ...state, session: connection.session }, from(7));
assert.equal(mutedInfo.muted, false);
assert.equal(connection, undefined);
console.log('PASS extension: mute only the paired tab, preserve existing mute, restore on desktop Stop');
console.log('PASS extension: one-click start, paired tab only, stop on tab close');
