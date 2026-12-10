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
const sitesSource = await readFile(new URL('./sites.js', import.meta.url), 'utf8');
vm.runInContext(sitesSource + await readFile(new URL('./content.js', import.meta.url), 'utf8'), context);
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
const background = vm.createContext({ chrome, URL, AbortSignal, crypto: webcrypto, importScripts: () => vm.runInContext(sitesSource, background), fetch: async (url, options) => {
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

// --- Netflix, Udemy, Coursera ---
const sites = vm.createContext({ URL });
vm.runInContext(sitesSource + ';globalThis.S = LiveCaptionSites;', sites);
const S = sites.S;
assert.equal(S.find('https://www.netflix.com/watch/81234567?trackId=1').id, 'netflix-81234567');
assert.equal(S.find('https://www.netflix.com/browse'), null);
assert.equal(S.find('https://acme.udemy.com/course/react/learn/lecture/1234567#overview').id, 'udemy-1234567');
assert.equal(S.find('https://www.coursera.org/learn/ml/lecture/AbC12/intro').id, 'coursera-AbC12');
assert.equal(S.find('https://www.youtube.com/watch?v=video123').id, 'video123');
assert.equal(S.find('https://evil.example/watch/81234567'), null);
assert.equal(S.looksEnglish(['Hôm nay chúng ta sẽ học về mạng nơ-ron và cách nó hoạt động trong thực tế nhé.']), false);
assert.equal(S.looksEnglish(['Hoy vamos a aprender cómo funciona una red neuronal en la práctica diaria.']), false);
assert.equal(S.looksEnglish(['Today we are going to learn how a neural network works and what it can do for you.']), true);
assert.equal(S.looksEnglish(['Hello there']), null);
assert.equal(S.guessLanguage(['今日はニューラルネットワークの仕組みを学びます。']), 'ja');
assert.equal(S.guessLanguage(['오늘은 신경망이 어떻게 작동하는지 배워 보겠습니다.']), 'ko');
assert.equal(S.guessLanguage(['今天我们来学习神经网络是如何工作的。']), 'zh');
assert.equal(S.guessLanguage(['Сегодня мы узнаем, как работает нейронная сеть.']), 'ru');
assert.equal(S.guessLanguage(['Hoy vamos a aprender cómo funciona una red neuronal en la práctica diaria y por qué es útil.']), 'es');
assert.equal(S.guessLanguage(['Today we are going to learn how a neural network works and what it can do for you.']), 'en');
assert.equal(S.guessLanguage(['Hôm nay chúng ta sẽ học về mạng nơ-ron và cách nó hoạt động trong thực tế nhé.']), 'vi');
assert.equal(S.guessLanguage(['Hello there']), null);
assert.equal(S.guessLanguage(['Vous êtes sûrs que le bateau est prêt ? Nous sommes à côté du dépôt et le vent est fort pour nous.']), 'fr');
assert.ok(S.supported('ja') && S.supported('zh-Hans') && S.supported('pt-BR') && !S.supported('vi') && !S.supported('it'));
assert.equal(S.tidy('- What money?\n- Don’t “pretend”.'), "What money? Don't \"pretend\".");
assert.equal(S.tidy('It costs -5 dollars - or more.'), 'It costs -5 dollars - or more.');

const siteCaptionsSource = await readFile(new URL('./site-captions.js', import.meta.url), 'utf8');
function pageScript(href) {
  class Xhr {
    constructor() { this.listeners = {}; }
    open(method, url) { this.method = method; this.url = url; }
    send() {}
    addEventListener(type, callback) { this.listeners[type] = callback; }
    getResponseHeader() { return this.type; }
    respond(body, type = 'text/xml', responseType = '') {
      this.status = 200; this.type = type; this.responseType = responseType;
      if (responseType === 'arraybuffer') this.response = new TextEncoder().encode(body).buffer; else this.responseText = body;
      this.listeners.load?.();
    }
  }
  const node = { dataset: {}, textContent: '' };
  let reply;
  const ctx = vm.createContext({ URL, location: { href }, Date, JSON, Number, String, Math, Array, TextDecoder, XMLHttpRequest: Xhr,
    document: { head: { append() {} }, createElement: () => node },
    window: { fetch: async () => reply } });
  vm.runInContext('var window = globalThis.window;' + sitesSource + siteCaptionsSource, ctx);
  const get = url => { const request = new ctx.XMLHttpRequest(); request.open('GET', url); request.send(); return request; };
  return { node, get,
    fetch: async (body, type) => {
      reply = { ok: true, headers: { get: name => name === 'content-type' ? type : String(body.length) },
        clone: () => ({ arrayBuffer: async () => new TextEncoder().encode(body).buffer }) };
      await ctx.window.fetch('https://cdn.example/captions');
      for (let i = 0; i < 4; i++) await new Promise(setImmediate);
    } };
}
const ttml = `<?xml version="1.0" encoding="utf-8"?>
<tt xmlns="http://www.w3.org/ns/ttml" xmlns:ttp="http://www.w3.org/ns/ttml#parameter" ttp:tickRate="10000000" xml:lang="en">
<body><div>
<p begin="20000000t" end="45000000t" region="r1">- Where are you going?<br/>- Home &amp; away.</p>
<p begin="60000000t" end="80000000t"><span style="s1">I think you know</span> exactly what I mean.</p>
<p begin="80000000t" end="90000000t">- What money?<br/>- Don’t pretend you don&rsquo;t know.</p>
<p begin="0:00:09.500" end="0:00:11.000">We should talk about it now.</p>
</div></body></tt>`;
const netflix = pageScript('https://www.netflix.com/watch/81234567');
netflix.get('https://ipv4.nflxvideo.net/range/0-1000').respond('\u0000\u0001binary', 'application/octet-stream', 'arraybuffer');
assert.equal(netflix.node.dataset.revision, undefined);
netflix.get('https://ipv4.nflxvideo.net/?o=2').respond(ttml.replace('xml:lang="en"', 'xml:lang="it"'), 'application/octet-stream', 'arraybuffer');
assert.equal(netflix.node.dataset.revision, undefined);
netflix.get('https://ipv4.nflxvideo.net/?o=3').respond(ttml, 'application/octet-stream', 'arraybuffer');
const netflixTrack = JSON.parse(netflix.node.textContent);
assert.equal(netflixTrack.id, 'netflix-81234567');
assert.deepEqual(netflixTrack.tracks[0].pieces, [[2000, 3563, 'Where are you going?'], [3563, 4500, 'Home & away.'],
  [6000, 8000, 'I think you know exactly what I mean.'], [8000, 8275, 'What money?'], [8275, 9000, "Don't pretend you don't know."],
  [9500, 11000, 'We should talk about it now.']]);
netflix.get('https://ipv4.nflxvideo.net/?o=4').respond(ttml.replace('We should talk', 'Next episode talk'));
assert.equal(JSON.parse(netflix.node.textContent).tracks.at(-1).pieces.at(-1)[2], 'We should talk about it now.');
const spanish = pageScript('https://www.netflix.com/watch/81234567');
spanish.get('https://ipv4.nflxvideo.net/?o=5').respond(ttml.replace('xml:lang="en"', 'xml:lang="es"'));
assert.equal(JSON.parse(spanish.node.textContent).tracks[0].lang, 'es');
const spanishRevision = spanish.node.dataset.revision;
spanish.get('https://ipv4.nflxvideo.net/?o=6').respond(ttml.replace('xml:lang="en"', 'xml:lang="es"').replace('We should talk', 'Next episode talk'));
assert.equal(spanish.node.dataset.revision, spanishRevision, 'same-language download (prefetch) keeps the track');
spanish.get('https://ipv4.nflxvideo.net/?o=7').respond(ttml.replace('xml:lang="en"', 'xml:lang="ja"'));
const spanishFiles = JSON.parse(spanish.node.textContent).tracks;
assert.deepEqual(spanishFiles.map(file => file.lang), ['es', 'ja'], 'another language is kept as a separate candidate, not a replacement');
console.log('PASS extension: Netflix TTML read from the player download (ticks, <br>, entities), media and untranslatable-language tracks ignored, Spanish kept, first track kept');

const udemy = pageScript('https://www.udemy.com/course/react/learn/lecture/1234567');
const vtt = english => `WEBVTT

1
00:00:01.000 --> 00:00:03.500 align:start
${english ? 'Welcome to the course, and thank you for joining.' : 'Chào mừng bạn đến với khóa học và cảm ơn bạn.'}

00:00:03.500 --> 00:00:06.000
${english ? 'In this lecture we will set up <b>the</b> project.' : 'Trong bài này chúng ta sẽ cài đặt dự án nhé.'}

01:00:06.250 --> 01:00:08.000
${english ? 'Let us get started with it.' : 'Bắt đầu thôi nào các bạn ơi.'}
`;
await udemy.fetch(vtt(false), 'text/vtt');
assert.equal(udemy.node.dataset.revision, undefined);
await udemy.fetch(vtt(true), 'text/vtt');
assert.deepEqual(JSON.parse(udemy.node.textContent).tracks[0].pieces, [[1000, 3500, 'Welcome to the course, and thank you for joining.'],
  [3500, 6000, 'In this lecture we will set up the project.'], [3606250, 3608000, 'Let us get started with it.']]);
assert.equal(JSON.parse(udemy.node.textContent).id, 'udemy-1234567');
assert.equal(JSON.parse(udemy.node.textContent).tracks[0].lang, '', 'an untagged file declares no language');
assert.equal(JSON.parse(udemy.node.textContent).tracks[0].guess, 'en');
console.log('PASS extension: Udemy WebVTT read from fetch, untagged Vietnamese track rejected by the language guess');

// Content script on Coursera (<track> cues) and Netflix (on-screen rows).
const contentSource = await readFile(new URL('./content.js', import.meta.url), 'utf8');
function siteContent(href, rowSelector) {
  const states = [];
  const page = { video: { currentTime: 5, playbackRate: 1, readyState: 4, duration: 600, textTracks: [] }, rows: [], cues: null };
  let tick, start;
  const ctx = vm.createContext({ URL, location: { href }, performance: { now: () => 0 }, getComputedStyle: () => ({ visibility: 'visible' }),
    setInterval: callback => { tick = callback; },
    document: { addEventListener() {}, querySelector: () => null,
      querySelectorAll: selector => selector === 'video' ? [page.video] : selector === rowSelector ? page.rows : [],
      getElementById: id => id === 'livecaptionvn-caption-cues' ? page.cues : null },
    chrome: { runtime: { onMessage: { addListener: callback => { start = callback; } },
      sendMessage: async message => { if (message.state) states.push(message.state); return { ok: true }; } } } });
  vm.runInContext(sitesSource + contentSource, ctx);
  start({ type: 'watch', session: 's' });
  return { page, states, tick: async () => { await new Promise(setImmediate); await tick(); } };
}
const coursera = siteContent('https://www.coursera.org/learn/ml/lecture/AbC12/intro', null);
const courseraCues = [{ startTime: 1, endTime: 3, text: 'Welcome back.' }, { startTime: 3, endTime: 6, text: 'Today we cover gradient descent.' }];
coursera.page.video.textTracks = [{ language: 'en', label: 'English', mode: 'disabled', cues: courseraCues, activeCues: [] }];
await coursera.tick();
assert.equal(coursera.states.at(-1).captions, undefined);
assert.equal(coursera.states.at(-1).captionStatus, 'enable');
coursera.page.video.textTracks[0].mode = 'showing';
await coursera.tick();
assert.equal(coursera.states.at(-1).videoId, 'coursera-AbC12');
assert.equal(coursera.states.at(-1).captionLanguage, 'en');
assert.deepEqual(JSON.parse(JSON.stringify(coursera.states.at(-1).captions)), [{ start: 1, end: 3, text: 'Welcome back.' },
  { start: 3, end: 6, text: 'Today we cover gradient descent.' }]);
await coursera.tick();
assert.equal(coursera.states.at(-1).captions, undefined);
const both = siteContent('https://www.coursera.org/learn/ml/lecture/AbC12/intro', null);
both.page.video.textTracks = [{ language: 'en', mode: 'hidden', cues: courseraCues, activeCues: [] },
  { language: 'fr', mode: 'showing', cues: [{ startTime: 1, endTime: 3, text: 'Bon retour.' }], activeCues: [] }];
await both.tick();
assert.equal(both.states.at(-1).captionLanguage, 'fr', 'the showing track wins over an earlier hidden one');
assert.equal(both.states.at(-1).captions[0].text, 'Bon retour.');
console.log('PASS extension: Coursera <track> cues sent as the full track once captions are on');
// A caption file the player preloaded in another language must not replace the track on screen.
const preload = siteContent('https://www.coursera.org/learn/ml/lecture/AbC12/intro', null);
preload.page.cues = { dataset: { revision: 'coursera-AbC12:1' },
  textContent: JSON.stringify({ id: 'coursera-AbC12', lang: 'en', pieces: [[1000, 3000, 'Welcome back.']] }) };
preload.page.video.textTracks = [{ language: 'fr', mode: 'showing', cues: [{ startTime: 1, endTime: 3, text: 'Bon retour.' }], activeCues: [] }];
await preload.tick();
assert.equal(preload.states.at(-1).captions[0].text, 'Bon retour.', 'a preloaded English file does not replace the French track on screen');
// Two tracks translated from one timing (same count and end) are still sent separately.
const twin = siteContent('https://www.coursera.org/learn/ml/lecture/AbC12/intro', null);
const french = { language: 'fr', mode: 'showing', cues: [{ startTime: 1, endTime: 3, text: 'Bon retour.' }], activeCues: [] };
const german = { language: 'de', mode: 'disabled', cues: [{ startTime: 1, endTime: 3, text: 'Willkommen zurück.' }], activeCues: [] };
twin.page.video.textTracks = [french, german];
await twin.tick();
french.mode = 'disabled'; german.mode = 'showing';
await twin.tick();
assert.equal(twin.states.at(-1).captions?.[0].text, 'Willkommen zurück.', 'switching to a same-timing track sends it');
assert.equal(twin.states.at(-1).captionLanguage, 'de');
// Each live cue keeps the language it was observed in.
const live = siteContent('https://www.coursera.org/learn/ml/lecture/AbC12/intro', null);
const liveCue = { startTime: 4, endTime: 6, text: 'Hello again.' };
const liveTrack = { language: 'en', mode: 'showing', cues: [], activeCues: [liveCue] };
live.page.video.textTracks = [liveTrack];
await live.tick();
liveTrack.language = 'ja'; liveTrack.activeCues = [];
await live.tick();
const sentCue = live.states.flatMap(state => state.liveCaptions || []).find(cue => cue.text === 'Hello again.');
assert.equal(sentCue?.language, 'en', 'a cue seen in English stays English after a switch to Japanese');
console.log('PASS extension: preloaded other-language files ignored, same-timing tracks told apart, each live cue keeps its language');
// Two downloaded files (English, then Japanese): the one in the language on screen is used, the first until that is known.
const pick = siteContent('https://www.netflix.com/watch/81234567', '.player-timedtext-text-container');
pick.page.cues = { dataset: { revision: 'netflix-81234567:9' }, textContent: JSON.stringify({ id: 'netflix-81234567', tracks: [
  { lang: 'en', guess: '', pieces: [[2000, 4500, 'Where are you going?']] },
  { lang: 'ja', guess: '', pieces: [[2000, 4500, 'どこへ行くの？']] }] }) };
await pick.tick();
assert.equal(pick.states.at(-1).captions[0].text, 'Where are you going?', 'the first file while the language on screen is unknown');
pick.page.rows = [{ innerText: '今日はとても良い天気ですね。どこへ行くの？', getClientRects: () => [1], querySelectorAll: () => [] }];
await pick.tick();
assert.equal(pick.states.at(-1).captions?.[0].text, 'どこへ行くの？', 'Japanese on screen selects the Japanese file');
assert.equal(pick.states.at(-1).captionLanguage, 'ja');
// A track with no language tag but a label naming its language.
const labelled = siteContent('https://www.coursera.org/learn/ml/lecture/AbC12/intro', null);
labelled.page.video.textTracks = [{ language: '', label: '日本語', mode: 'showing', cues: [{ startTime: 1, endTime: 3, text: 'おかえり。' }], activeCues: [] }];
await labelled.tick();
assert.equal(labelled.states.at(-1).captionLanguage, 'ja', 'the label 日本語 gives the language');
// Two live-only tracks reusing a cue id and start: the new track's cue is its own, in its own language.
const reuse = siteContent('https://www.coursera.org/learn/ml/lecture/AbC12/intro', null);
const enTrack = { language: 'en', mode: 'showing', cues: [], activeCues: [{ id: '1', startTime: 4, endTime: 6, text: 'Hello again.' }] };
const jaTrack = { language: 'ja', mode: 'disabled', cues: [], activeCues: [{ id: '1', startTime: 4, endTime: 6, text: 'また会いましたね。' }] };
reuse.page.video.textTracks = [enTrack, jaTrack];
await reuse.tick();
enTrack.mode = 'disabled'; jaTrack.mode = 'showing';
await reuse.tick();
jaTrack.activeCues = [];
await reuse.tick();
const reused = reuse.states.flatMap(state => state.liveCaptions || []);
assert.equal(reused.find(cue => cue.text === 'また会いましたね。')?.language, 'ja', 'the Japanese cue is sent as Japanese');
assert.equal(reused.find(cue => cue.text === 'Hello again.')?.language, 'en');
console.log('PASS extension: file chosen by the language on screen, label languages, live cues scoped to their track');

const row = text => ({ innerText: text, getClientRects: () => [1], querySelectorAll: () => [] });
const netflixPage = siteContent('https://www.netflix.com/watch/81234567', '.player-timedtext-text-container');
netflixPage.page.rows = [row('Tôi nghĩ là chúng ta nên về nhà ngay bây giờ thôi, trời sắp mưa rồi đó bạn à.')];
await netflixPage.tick();
assert.equal(netflixPage.states.at(-1).captionStatus, 'enable');
for (let i = 0; i < 40; i++) {
  netflixPage.page.rows = [row(`Line ${i} is what we have to do for you and the team.`)];
  await netflixPage.tick();
}
assert.equal(netflixPage.states.at(-1).captionStatus, 'active');
netflixPage.page.rows = [];
await netflixPage.tick();
assert.equal(netflixPage.states.at(-1).captionStatus, 'waiting');
netflixPage.page.cues = { dataset: { revision: 'netflix-81234567:1' },
  textContent: JSON.stringify({ id: 'netflix-81234567', pieces: [[2000, 4500, 'Where are you going?'], [900000, 901000, 'Too late.']] }) };
await netflixPage.tick();
assert.equal(netflixPage.states.at(-1).captions, undefined, 'a track longer than the video is another episode');
netflixPage.page.cues = { dataset: { revision: 'netflix-81234567:2' },
  textContent: JSON.stringify({ id: 'netflix-81234567', pieces: [[2000, 4500, 'Where are you going?']] }) };
await netflixPage.tick();
assert.deepEqual(JSON.parse(JSON.stringify(netflixPage.states.at(-1).captions)), [{ start: 2, end: 4.5, text: 'Where are you going?' }]);
console.log('PASS extension: Netflix on-screen captions need a translatable language, stay on between lines, reject a longer (other episode) track');

httpStatus = 200; mutedInfo = { muted: false };
chrome.tabs.query = async () => [{ id: 7, url: 'https://www.netflix.com/browse' }];
assert.match((await send({ type: 'configure', token }, popup)).error, /Netflix/);
chrome.tabs.query = async () => [{ id: 7, url: 'https://www.netflix.com/watch/81234567' }];
assert.equal((await send({ type: 'configure', token }, popup)).ok, true);
const netflixState = { type: 'state', session: connection.session, state: { position: 3 } };
assert.equal((await send(netflixState, { tab: { id: 7 }, frameId: 0, url: 'https://www.netflix.com/watch/81234567' })).ok, true);
assert.equal((await send(netflixState, { tab: { id: 7 }, frameId: 0, url: 'https://evil.example/watch/1' })).ok, false);
console.log('PASS extension: pairing works on Netflix/Udemy/Coursera video pages only');

// --- Speaker pitch: male/female voice ---
const pitchCtx = vm.createContext({ Math, Float32Array });
vm.runInContext(await readFile(new URL('./pitch.js', import.meta.url), 'utf8') + ';globalThis.P = LiveCaptionPitch;', pitchCtx);
const P = pitchCtx.P;
const voice = (hz, rate = 48000, n = 2048) => Float32Array.from({ length: n }, (_, i) =>
  .3 * Math.sin(2 * Math.PI * hz * i / rate) + .15 * Math.sin(4 * Math.PI * hz * i / rate) + .08 * Math.sin(6 * Math.PI * hz * i / rate));
for (const [hz, rate] of [[110, 48000], [140, 44100], [215, 48000], [250, 44100]])
  assert.ok(Math.abs(P.detect(voice(hz, rate), rate) - hz) < 3, `pitch ${hz} Hz at ${rate}`);
assert.equal(P.detect(new Float32Array(2048), 48000), null, 'silence');
let seed = 7;
const noise = Float32Array.from({ length: 2048 }, () => ((seed = seed * 16807 % 2147483647) / 2147483647 - .5) * .6);
assert.equal(P.detect(noise, 48000), null, 'noise is not voiced');
assert.equal(P.median([200, 120, 210]), 200);
console.log('PASS extension: pitch of male (110–140 Hz) and female (215–250 Hz) voices, silence and noise unvoiced');

// Capture path: the paired tab is listened to (not muted) and pitch rides on each state, on the video clock.
{
  let listener, connection, muted = false, closed = 0;
  const posted = [], toOffscreen = [];
  const mock = {
    tabs: { query: async () => [{ id: 9, url: 'https://www.youtube.com/watch?v=video123' }], sendMessage: async () => {},
      get: async () => ({ mutedInfo: { muted } }), update: async (_, value) => { muted = value.muted; return { mutedInfo: { muted } }; },
      onRemoved: { addListener() {} }, onUpdated: { addListener() {} } },
    tabCapture: { getMediaStreamId: async ({ targetTabId }) => 'stream-' + targetTabId },
    offscreen: { createDocument: async () => {}, closeDocument: async () => { closed++; } },
    runtime: { id: 'test', getURL: path => 'chrome-extension://test/' + path, getContexts: async () => [],
      onMessage: { addListener: cb => { listener = cb; } },
      sendMessage: async message => { toOffscreen.push(message); return { ok: true }; } },
    storage: { session: { get: async () => ({ connection }), set: async value => { connection = value.connection; }, remove: async () => { connection = undefined; } },
      local: { get: async () => ({ originalVolume: stored }), set: async value => { stored = value.originalVolume; } } }
  };
  let stored = 0.1;
  const ctx = vm.createContext({ chrome: mock, URL, AbortSignal, crypto: webcrypto, Date,
    importScripts: () => vm.runInContext(sitesSource, ctx),
    fetch: async (url, options) => { posted.push(JSON.parse(options.body)); return { ok: true, status: 200 }; } });
  vm.runInContext(await readFile(new URL('./background.js', import.meta.url), 'utf8'), ctx);
  const ask = (value, sender) => new Promise(resolve => listener(value, sender, resolve));
  const started = await ask({ type: 'configure', token: 'B'.repeat(48) }, { url: 'chrome-extension://test/popup.html' });
  assert.equal(started.voice, true);
  assert.equal(muted, false, 'tab capture keeps the tab silent; no mute');
  assert.deepEqual(JSON.parse(JSON.stringify(toOffscreen[0])), { target: 'offscreen', type: 'capture', streamId: 'stream-9', volume: 0.1 });
  // The original soundtrack level: saved, sent to the live capture, and only the offered levels.
  assert.deepEqual(JSON.parse(JSON.stringify(await ask({ type: 'volume', volume: 0.25 }, { url: 'chrome-extension://test/popup.html' }))), { ok: true, applied: true });
  assert.equal(stored, 0.25);
  assert.deepEqual(JSON.parse(JSON.stringify(toOffscreen.at(-1))), { target: 'offscreen', type: 'volume', volume: 0.25 });
  assert.equal((await ask({ type: 'volume', volume: 1 }, { url: 'chrome-extension://test/popup.html' })).ok, false, 'full volume is not offered');
  assert.equal(listener({ type: 'volume', volume: 0 }, { url: 'chrome-extension://test/offscreen.html' }, () => {}), undefined, 'only the popup sets the level');
  assert.equal(stored, 0.25);
  const offscreen = { url: 'chrome-extension://test/offscreen.html' };
  const now = Date.now();
  listener({ type: 'pitch', at: now - 1000, hz: 212 }, offscreen, () => {});
  listener({ type: 'pitch', at: now - 500, hz: 9999 }, offscreen, () => {}); // out of range: ignored
  listener({ type: 'pitch', at: now - 250, hz: 208 }, offscreen, () => {});
  const tab = { tab: { id: 9 }, frameId: 0, url: 'https://www.youtube.com/watch?v=video123' };
  await ask({ type: 'state', session: connection.session, state: { videoId: 'video123', position: 30, rate: 2, paused: false, clock: now } }, tab);
  const sent = posted.at(-1);
  assert.equal(sent.clock, undefined);
  assert.deepEqual(sent.pitch, [{ position: 28, hz: 212 }, { position: 29.5, hz: 208 }]);
  await ask({ type: 'state', session: connection.session, state: { videoId: 'video123', position: 31, rate: 1, paused: false, clock: now + 500 } }, tab);
  assert.equal(posted.at(-1).pitch, undefined, 'each frame is sent once');
  listener({ type: 'pitch', at: now, hz: 200 }, offscreen, () => {});
  await ask({ type: 'state', session: connection.session, state: { videoId: 'video123', position: 31, rate: 1, paused: true, clock: now + 900 } }, tab);
  assert.equal(posted.at(-1).pitch, undefined, 'no pitch while paused');
  await ask({ type: 'disconnect' }, { url: 'chrome-extension://test/popup.html' });
  assert.equal(toOffscreen.at(-1).type, 'stop'); assert.equal(closed, 1);
  console.log('PASS extension: tab audio captured instead of muting, original kept at the chosen level, pitch placed on the video clock once, stopped on disconnect');
}

// --- Giọng người nói: a speaker sample, collected only when the app asks ---
{
  const sampleSource = await readFile(new URL('./voice-sample.js', import.meta.url), 'utf8');
  const vsCtx = vm.createContext({ Math, Float32Array, Int16Array, Uint8Array, String, btoa });
  vm.runInContext(sampleSource + ';globalThis.V = LiveCaptionVoiceSample;', vsCtx);
  const V = vsCtx.V;
  const chunk = (voiced, rate = 48000) => voiced ? voice(140, rate, 4096) : new Float32Array(4096);
  const feed = (collector, seconds, voiced, rate = 48000) => {
    for (let fed = 0; fed < seconds * rate; fed += 4096) collector.push(chunk(voiced, rate), rate, voiced);
  };
  const decodedSeconds = base64 => Buffer.from(base64, 'base64').length / 2 / 16000;
  const c = V.create();
  feed(c, 10, false);
  assert.equal(c.ready(), false, 'unvoiced audio never counts');
  feed(c, 7.5, true);
  assert.equal(c.ready(), false, 'not ready before 8 s of speech');
  feed(c, 1, true);
  assert.equal(c.ready(), true, 'ready after 8 s of speech');
  const taken = c.take();
  assert.ok(Math.abs(decodedSeconds(taken) - 8) <= 0.05, `8 s of 16 kHz int16, got ${decodedSeconds(taken)}`);
  assert.equal(c.ready(), false, 'take() empties the collector');
  feed(c, 4.5, true, 44100); c.reset(); feed(c, 4.5, true, 44100);
  assert.equal(c.ready(), false, 'reset() empties the collector');
  feed(c, 4, true, 44100);
  assert.ok(c.ready() && Math.abs(decodedSeconds(c.take()) - 8) <= 0.05, '44.1 kHz input is resampled to 16 kHz');
  console.log('PASS extension: voice sample keeps 8 s of speech at 16 kHz, skips silence, resets and empties');

  // offscreen.js: the processor feeds the collector only while the app wants a sample, once per request.
  let onMessage, processor, sourceNode;
  const sentUp = [];
  const node = () => ({ cut: [], connect(target) { this.to = target; return target || node(); }, disconnect(target) { this.cut.push(target); }, gain: { value: 0 } });
  const offCtx = vm.createContext({ Math, Float32Array, Int16Array, Uint8Array, String, btoa, Date, clearInterval() {}, setInterval: () => 1,
    navigator: { mediaDevices: { getUserMedia: async () => ({ getTracks: () => [] }) } },
    AudioContext: class { constructor() { this.sampleRate = 48000; this.destination = node(); }
      createAnalyser() { return { ...node(), fftSize: 0, getFloatTimeDomainData() {} }; }
      createMediaStreamSource() { return sourceNode = node(); } createGain() { return node(); }
      createScriptProcessor() { processor = node(); return processor; } close() { return Promise.resolve(); } },
    chrome: { runtime: { onMessage: { addListener: cb => { onMessage = cb; } }, sendMessage: async message => { sentUp.push(message); } } } });
  vm.runInContext(await readFile(new URL('./pitch.js', import.meta.url), 'utf8') + sampleSource +
    await readFile(new URL('./offscreen.js', import.meta.url), 'utf8'), offCtx);
  await new Promise(resolve => onMessage({ target: 'offscreen', type: 'capture', streamId: 's', volume: 0 }, {}, resolve));
  // No processor exists until the app asks: then nothing is recorded at all.
  const play = seconds => { for (let fed = 0; fed < seconds * 48000; fed += 4096)
    processor?.onaudioprocess?.({ inputBuffer: { getChannelData: () => chunk(true) } }); };
  const samples = () => sentUp.filter(message => message.type === 'voice-sample-ready');
  const want = (want, videoId) => onMessage({ target: 'offscreen', type: 'voice-sample', want, videoId }, {}, () => {});
  play(10);
  assert.equal(samples().length, 0, 'nothing is collected while the app does not ask');
  assert.equal(processor, undefined, 'no recorder runs while the app does not ask');
  want(true, 'videoAAA'); play(4);
  want(true, 'videoBBB'); play(4);
  assert.equal(samples().length, 0, 'a video change drops the partial sample');
  play(4.5);
  assert.equal(samples().length, 1);
  assert.equal(samples()[0].videoId, 'videoBBB'); assert.equal(samples()[0].sampleRate, 16000);
  assert.ok(Math.abs(decodedSeconds(samples()[0].pcm) - 8) <= 0.05);
  const used = processor;
  assert.ok(used.onaudioprocess === null && used.cut.length > 0 && used.to.cut.length > 0 && sourceNode.cut.includes(used),
    'after sending, the recorder is unhooked from the tab audio and its silent output');
  play(10);
  assert.equal(samples().length, 1, 'one sample per request');
  want(false); play(10); want(true, 'videoBBB'); play(8.5);
  assert.equal(samples().length, 2, 'a new request after a pause collects again');
  console.log('PASS extension: offscreen collects only when asked, drops the sample on a video change, sends once per request');

  // background.js: the /state reply asks offscreen; the sample is posted to /voice-sample with the pairing code.
  let listener, connection;
  const calls = [], toOffscreen = [];
  let answer = { voiceSample: true }, uploadStatus = 200;
  const mock = {
    tabs: { query: async () => [{ id: 9, url: 'https://www.youtube.com/watch?v=video123' }], sendMessage: async () => {},
      get: async () => ({ mutedInfo: { muted: false } }), update: async () => ({ mutedInfo: { muted: true } }),
      onRemoved: { addListener() {} }, onUpdated: { addListener() {} } },
    tabCapture: { getMediaStreamId: async () => 'stream-9' },
    offscreen: { createDocument: async () => {}, closeDocument: async () => {} },
    runtime: { id: 'test', getURL: path => 'chrome-extension://test/' + path, getContexts: async () => [],
      onMessage: { addListener: cb => { listener = cb; } },
      sendMessage: async message => { toOffscreen.push(message); return { ok: true }; } },
    storage: { session: { get: async () => ({ connection }), set: async value => { connection = value.connection; }, remove: async () => { connection = undefined; } },
      local: { get: async () => ({}), set: async () => {} } }
  };
  const ctx = vm.createContext({ chrome: mock, URL, AbortSignal, crypto: webcrypto, Date,
    importScripts: () => vm.runInContext(sitesSource, ctx),
    fetch: async (url, options) => { calls.push({ url, token: options.headers['X-LiveCaption-Token'], body: JSON.parse(options.body) });
      if (url.endsWith('/voice-sample')) return { ok: uploadStatus === 200, status: uploadStatus };
      return { ok: true, status: 200, json: async () => answer }; } });
  vm.runInContext(await readFile(new URL('./background.js', import.meta.url), 'utf8'), ctx);
  const ask = (value, sender) => new Promise(resolve => listener(value, sender, resolve));
  await ask({ type: 'configure', token: 'C'.repeat(48) }, { url: 'chrome-extension://test/popup.html' });
  const tab = { tab: { id: 9 }, frameId: 0, url: 'https://www.youtube.com/watch?v=video123' };
  const asks = () => toOffscreen.filter(message => message.type === 'voice-sample').map(message => `${message.want}:${message.videoId ?? ''}`);
  await ask({ type: 'state', session: connection.session, state: { videoId: 'video123', position: 1, rate: 1, paused: false } }, tab);
  await ask({ type: 'state', session: connection.session, state: { videoId: 'video123', position: 2, rate: 1, paused: false } }, tab);
  assert.deepEqual(asks(), ['true:video123'], 'the app asking for a sample is passed to offscreen once');
  await ask({ type: 'state', session: connection.session, state: { videoId: 'video456', position: 1, rate: 1, paused: false } }, tab);
  answer = {};
  await ask({ type: 'state', session: connection.session, state: { videoId: 'video456', position: 2, rate: 1, paused: false } }, tab);
  assert.deepEqual(asks(), ['true:video123', 'true:video456', 'false:'], 'a new video or the app stopping asking is passed on');
  const pcm = Buffer.alloc(8 * 16000 * 2).toString('base64');
  listener({ type: 'voice-sample-ready', videoId: 'video456', sampleRate: 16000, pcm }, { url: 'chrome-extension://test/offscreen.html' }, () => {});
  await new Promise(resolve => setTimeout(resolve, 20));
  const upload = calls.at(-1);
  assert.equal(upload.url, 'http://127.0.0.1:18765/voice-sample');
  assert.equal(upload.token, 'C'.repeat(48));
  assert.deepEqual({ ...upload.body, pcm: upload.body.pcm.length }, { sessionId: connection.session, videoId: 'video456', sampleRate: 16000, pcm: pcm.length });
  const before = calls.length;
  listener({ type: 'voice-sample-ready', videoId: 'video456', sampleRate: 16000, pcm }, { url: 'chrome-extension://evil/page.html' }, () => {});
  await new Promise(resolve => setTimeout(resolve, 20));
  assert.equal(calls.length, before, 'only offscreen.js can send a voice sample');
  // A lost upload must not leave the app waiting forever: the next request collects again.
  answer = { voiceSample: true };
  await ask({ type: 'state', session: connection.session, state: { videoId: 'video456', position: 3, rate: 1, paused: false } }, tab);
  uploadStatus = 500;
  listener({ type: 'voice-sample-ready', videoId: 'video456', sampleRate: 16000, pcm }, { url: 'chrome-extension://test/offscreen.html' }, () => {});
  await new Promise(resolve => setTimeout(resolve, 20));
  await ask({ type: 'state', session: connection.session, state: { videoId: 'video456', position: 4, rate: 1, paused: false } }, tab);
  assert.deepEqual(asks(), ['true:video123', 'true:video456', 'false:', 'true:video456', 'false:', 'true:video456'], 'a failed upload re-arms the sample');
  console.log('PASS extension: the app request reaches offscreen; the sample goes only to the paired app, with the pairing code');
}
