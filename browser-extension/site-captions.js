// Netflix, Udemy, Coursera: read the caption file (WebVTT or TTML) the player itself downloads
// when subtitles are on. Issues no requests; other responses are left untouched.
(() => {
  const state = document.createElement('meta');
  state.id = 'livecaptionvn-caption-cues';
  (document.head || document.documentElement).append(state);
  // Stay well inside the app's 20,000-cue / 2 MB request limits.
  const maxPieces = 20000, maxChars = 1_000_000, maxBytes = 5_000_000;
  let candidates = { id: '', tracks: [] };
  const entities = { amp: '&', lt: '<', gt: '>', quot: '"', apos: "'", nbsp: ' ',
    lsquo: "'", rsquo: "'", ldquo: '"', rdquo: '"', hellip: '…', mdash: '—', ndash: '–' };
  const clean = text => LiveCaptionSites.tidy(text).replace(/<[^>]*>/g, '')
    .replace(/&(#x[\da-f]+|#\d+|\w+);/gi, (all, code) => code[0] === '#'
      ? String.fromCodePoint(parseInt(code.slice(1).replace(/^x/i, ''), /^#x/i.test(code) ? 16 : 10) || 32)
      : entities[code.toLowerCase()] ?? all)
    .replace(/[‘’]/g, "'").replace(/[“”]/g, '"').replace(/\s+/g, ' ').trim();
  // "- What money?<br/>- Don't pretend." holds two speakers' lines.
  function dialogueTurns(raw) {
    const lines = String(raw).split(/\r?\n|<br\s*\/?>/i);
    const turn = line => /^\s*[-–—]\s*[^\d\s-]/.test(line.replace(/<[^>]*>/g, ''));
    if (lines.filter(turn).length < 2) return [raw];
    const turns = [];
    for (const line of lines) {
      if (turn(line) || !turns.length) turns.push(line); else turns[turns.length - 1] += '\n' + line;
    }
    return turns;
  }
  const vttTime =/(?:(\d+):)?(\d{1,2}):(\d{2})[.,](\d{1,3})/;
  function seconds(match) {
    return (+(match[1] || 0)) * 3600 + (+match[2]) * 60 + (+match[3]) + (+match[4].padEnd(3, '0')) / 1000;
  }
  function parseVtt(text) {
    const lines = text.replace(/\r\n?/g, '\n').split('\n');
    const language = /^Language:\s*(\S+)/im.exec(text.slice(0, 2000))?.[1];
    const cues = [];
    for (let i = 0; i < lines.length; i++) {
      const timing = lines[i].split('-->');
      if (timing.length !== 2) continue;
      const start = vttTime.exec(timing[0]), end = vttTime.exec(timing[1]);
      if (!start || !end) continue;
      const body = [];
      while (i + 1 < lines.length && lines[i + 1].trim()) body.push(lines[++i]);
      cues.push([seconds(start), seconds(end), body.join('\n')]);
    }
    return { language, cues };
  }
  function ttmlTime(value, tickRate, frameRate) {
    let match = /^\s*([\d.]+)(h|ms|m|s|f|t)\s*$/.exec(value || '');
    if (match) {
      const n = +match[1];
      return { h: n * 3600, m: n * 60, s: n, ms: n / 1000, f: n / frameRate, t: n / tickRate }[match[2]];
    }
    match = /^\s*(\d+):(\d{2}):(\d{2}(?:\.\d+)?)(?::(\d+))?\s*$/.exec(value || '');
    return match ? +match[1] * 3600 + +match[2] * 60 + +match[3] + (match[4] ? +match[4] / frameRate : 0) : NaN;
  }
  function parseTtml(text) {
    const root = /<tt[\s>][^>]*>/i.exec(text)?.[0] || '';
    const attr = (source, name) => new RegExp('\\s' + name + '\\s*=\\s*"([^"]*)"', 'i').exec(source)?.[1];
    const tickRate = +attr(root, 'ttp:tickRate') || 1e7;
    const frameRate = +attr(root, 'ttp:frameRate') || 30;
    const cues = [];
    for (const match of text.matchAll(/<p(\s[^>]*)?>([\s\S]*?)<\/p>/gi)) {
      const start = ttmlTime(attr(match[1] || '', 'begin'), tickRate, frameRate);
      let end = ttmlTime(attr(match[1] || '', 'end'), tickRate, frameRate);
      if (!Number.isFinite(end)) end = start + ttmlTime(attr(match[1] || '', 'dur'), tickRate, frameRate);
      cues.push([start, end, match[2]]);
    }
    return { language: attr(root, 'xml:lang'), cues };
  }
  const kind = head => {
    head = head.replace(/^﻿/, '').trimStart();
    return /^WEBVTT/.test(head) ? 'vtt' : /^(<\?xml[^>]*>\s*)?(<!--[\s\S]*?-->\s*)*<tt[\s>]/i.test(head) ? 'ttml' : null;
  };
  function accept(text) {
    if (typeof text !== 'string' || text.length > maxBytes) return;
    const format = kind(text.slice(0, 512));
    if (!format) return;
    const parsed = format === 'vtt' ? parseVtt(text) : parseTtml(text);
    const page = LiveCaptionSites.find(location.href);
    if (!page) return;
    if (parsed.language && !LiveCaptionSites.supported(parsed.language)) return;
    // A download does not show which track is on screen: players may preload other languages or prefetch the
    // next episode. Keep the first file per language as a candidate; content.js uses the one in the language
    // being displayed (the first when that is not known yet).
    const primary = code => String(code || '').split(/[-_]/)[0].toLowerCase();
    if (candidates.id !== page.id) candidates = { id: page.id, tracks: [] };
    const known = code => candidates.tracks.some(track => primary(track.lang || track.guess) === primary(code));
    if (parsed.language && known(parsed.language)) return;
    const pieces = [];
    let chars = 0;
    for (const [start, end, raw] of parsed.cues) {
      if (!Number.isFinite(start) || !(end > start) || start < 0) continue;
      // One piece per speaker turn: the translator drops a short line ("What money?") when two
      // turns arrive as one input. The cue's time is shared out by length.
      const turns = dialogueTurns(raw).map(turn => clean(turn).slice(0, 4000)).filter(Boolean);
      const length = turns.reduce((sum, turn) => sum + turn.length, 0);
      let at = start;
      for (const [i, text] of turns.entries()) {
        if (pieces.length >= maxPieces || chars + text.length > maxChars) break;
        const stop = i === turns.length - 1 ? end : at + (end - start) * text.length / length;
        chars += text.length;
        pieces.push([Math.round(at * 1000), Math.round(stop * 1000), text]);
        at = stop;
      }
    }
    if (!pieces.length) return;
    // A file without a language tag: tell it from the text, and skip languages the app does not translate.
    const language = parsed.language || LiveCaptionSites.guessLanguage(pieces.map(piece => piece[2]));
    if (language && !LiveCaptionSites.supported(language)) return;
    if ((language ? known(language) : candidates.tracks.length > 0) || candidates.tracks.length >= 4) return;
    pieces.sort((a, b) => a[0] - b[0]);
    // lang: only a language the file declares. guess: one read from the text, which the app's picker may overrule.
    candidates.tracks.push({ lang: parsed.language || '', guess: parsed.language ? '' : language || '', pieces });
    state.textContent = JSON.stringify({ id: page.id, tracks: candidates.tracks });
    // Set last: readers check this cheap attribute before parsing the track.
    state.dataset.revision = page.id + ':' + Date.now();
  }
  // Caption files are text, XML or small untyped bodies; sniff the first bytes before decoding the rest.
  const named = type => /vtt|xml|ttml|dfxp|text\/plain/i.test(type || '');
  const textual = type => !type || named(type) || /octet-stream/i.test(type);
  const decode = buffer => buffer.byteLength <= maxBytes &&
    kind(new TextDecoder().decode(buffer.slice(0, 512))) ? new TextDecoder().decode(buffer) : '';
  const open = XMLHttpRequest.prototype.open;
  XMLHttpRequest.prototype.open = function (method, url, ...rest) {
    this.__livecaptionvnWatch = /^get$/i.test(method);
    return open.call(this, method, url, ...rest);
  };
  const send = XMLHttpRequest.prototype.send;
  XMLHttpRequest.prototype.send = function (...args) {
    if (this.__livecaptionvnWatch) {
      this.addEventListener('load', () => {
        try {
          if (this.status < 200 || this.status >= 300 || !textual(this.getResponseHeader('content-type'))) return;
          if (this.responseType === '' || this.responseType === 'text') accept(this.responseText);
          else if (this.responseType === 'arraybuffer' && this.response) accept(decode(this.response));
        } catch {}
      });
    }
    return send.apply(this, args);
  };
  const originalFetch = window.fetch;
  window.fetch = function (input, ...rest) {
    const result = originalFetch.call(this, input, ...rest);
    result.then(response => {
      const type = response.headers?.get('content-type'), size = response.headers?.get('content-length');
      // Untyped bodies are read only when small and of known length (never media streams).
      if (!response.ok || +size > maxBytes || !named(type) && !(textual(type) && size)) return;
      return response.clone().arrayBuffer().then(buffer => accept(decode(buffer)));
    }).catch(() => {});
    return result;
  };
})();
