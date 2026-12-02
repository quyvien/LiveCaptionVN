// Read the caption track (any language the app translates) the player itself downloads when CC is on. Issues no requests.
(() => {
  const state = document.createElement('meta');
  state.id = 'livecaptionvn-caption-cues';
  (document.head || document.documentElement).append(state);
  // Stay well inside the app's 20,000-cue / 2 MB request limits.
  const maxPieces = 20000, maxChars = 1_000_000;
  function accept(url, body) {
    let address;
    try { address = new URL(url, location.href); } catch { return; }
    if (!/\/api\/timedtext$/.test(address.pathname)) return;
    const query = address.searchParams;
    // Original tracks in a language the app translates; YouTube's machine-translated tracks (tlang) are skipped.
    if (!/^(en|ja|ko|zh|fr|de|es|ru|th|pt)(?:-|$)/i.test(query.get('lang') || '') || query.get('tlang')) return;
    const id = query.get('v');
    if (!/^[\w-]{6,64}$/.test(id || '')) return;
    let data;
    try { data = typeof body === 'string' ? JSON.parse(body) : body; } catch { return; }
    if (!Array.isArray(data?.events)) return;
    // [startMs, endMs, text]: one entry per word (auto captions) or per line (uploaded captions).
    const pieces = [];
    let chars = 0;
    for (const event of data.events) {
      if (!Array.isArray(event.segs) || !Number.isFinite(event.tStartMs)) continue;
      const eventEnd = event.tStartMs + (Number.isFinite(event.dDurationMs) ? event.dDurationMs : 0);
      const segs = event.segs.map(seg => ({ start: event.tStartMs + (Number.isFinite(seg.tOffsetMs) ? seg.tOffsetMs : 0),
        text: String(seg.utf8 || '').replace(/\s+/g, ' ').trim() })).filter(seg => seg.text);
      segs.forEach((seg, i) => {
        const text = seg.text.slice(0, 4000);
        if (pieces.length >= maxPieces || chars + text.length > maxChars) return;
        chars += text.length;
        const end = i + 1 < segs.length ? segs[i + 1].start : eventEnd;
        pieces.push([seg.start, Math.max(end, seg.start + 1), text]);
      });
    }
    if (!pieces.length) return;
    state.textContent = JSON.stringify({ id, lang: query.get('lang'), kind: query.get('kind') || '', pieces });
    // Set last: readers check this cheap attribute before parsing the track.
    state.dataset.revision = id + ':' + Date.now();
  }
  const open = XMLHttpRequest.prototype.open;
  XMLHttpRequest.prototype.open = function (method, url, ...rest) {
    this.__livecaptionvnUrl = String(url);
    return open.call(this, method, url, ...rest);
  };
  const send = XMLHttpRequest.prototype.send;
  XMLHttpRequest.prototype.send = function (...args) {
    if (/\/api\/timedtext/.test(this.__livecaptionvnUrl || '')) {
      this.addEventListener('load', () => {
        try { accept(this.responseURL || this.__livecaptionvnUrl,
          this.responseType === 'json' ? this.response : this.responseText); } catch {}
      });
    }
    return send.apply(this, args);
  };
  const originalFetch = window.fetch;
  window.fetch = function (input, ...rest) {
    const result = originalFetch.call(this, input, ...rest);
    const url = typeof input === 'string' ? input : input instanceof URL ? input.href : input?.url;
    if (/\/api\/timedtext/.test(url || '')) {
      result.then(response => response.clone().text()).then(text => accept(url, text)).catch(() => {});
    }
    return result;
  };
})();
