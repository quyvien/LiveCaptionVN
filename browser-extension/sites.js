// Supported video sites, shared by the page scripts, content script and service worker.
// The id is what the app sees as the video id: YouTube ids stay bare, other sites get a prefix.
var LiveCaptionSites = (() => {
  const sites = [
    { name: 'youtube', label: 'YouTube', host: /^(www|m)\.youtube\.com$/,
      id: url => url.searchParams.get('v') || /^\/shorts\/([\w-]+)/.exec(url.pathname)?.[1] },
    { name: 'netflix', label: 'Netflix', host: /^www\.netflix\.com$/, prefix: 'netflix-',
      id: url => /^\/watch\/(\d+)/.exec(url.pathname)?.[1],
      rows: ['.player-timedtext-text-container'] },
    // Udemy Business runs on <company>.udemy.com.
    { name: 'udemy', label: 'Udemy', host: /^([\w-]+\.)?udemy\.com$/, prefix: 'udemy-',
      id: url => /\/learn\/lecture\/(\d+)/.exec(url.pathname)?.[1],
      rows: ['[data-purpose="captions-cue-text"]'] },
    { name: 'coursera', label: 'Coursera', host: /^www\.coursera\.org$/, prefix: 'coursera-',
      id: url => /^\/learn\/[\w-]+\/lecture\/([\w-]+)/.exec(url.pathname)?.[1],
      rows: ['.vjs-text-track-display .vjs-text-track-cue', '.vjs-text-track-display > div > div'] }
  ];
  function parse(href) {
    try { const url = new URL(href); return url.protocol === 'https:' ? url : null; } catch { return null; }
  }
  // The site for any page on a supported host (also between videos of a single-page app).
  function site(href) {
    const url = parse(href);
    return url && sites.find(entry => entry.host.test(url.hostname)) || null;
  }
  // The site and video id for a video page; null elsewhere.
  function find(href) {
    const url = parse(href), entry = site(href);
    const raw = entry && entry.id(url);
    if (!raw || !/^[\w-]{1,48}$/.test(raw)) return null;
    const id = (entry.prefix || '') + raw;
    return /^[\w-]{6,64}$/.test(id) ? { site: entry, id } : null;
  }
  // Rough check that caption text is English, for sites whose caption files carry no language.
  // null: too little text to tell.
  const common = new Set(('the and to of a in is it you that we this for on with be are was i what have ' +
    'not can do so your but they at as he she there just if or my me will all one about').split(' '));
  function looksEnglish(texts) {
    let words = 0, hits = 0, foreign = 0;
    for (const text of texts) {
      for (const word of String(text).toLowerCase().split(/\s+/)) {
        if (!word) continue;
        words++;
        if (common.has(word.replace(/^[^a-z']+|[^a-z']+$/g, ''))) hits++;
        if (/[^\x00-\x7f‘’“”–—…♪]/.test(word)) foreign++;
      }
      if (words >= 600) break;
    }
    if (words < 12) return null;
    return hits / words >= .12 && foreign / words < .1;
  }
  // Two-speaker subtitles ("- What money?\n- Don’t pretend.") and typographic quotes confuse the
  // translator: drop the turn dashes at each line start and use plain quotes. Keeps line breaks out.
  function tidy(text) {
    return String(text).replace(/[‘’‛′]/g, "'").replace(/[“”„″]/g, '"')
      .split(/\r?\n|<br\s*\/?>/i).map(line => line.replace(/^\s*[-–—]\s*(?=[^\d\s-])/, '')).join(' ');
  }
  return { site, find, looksEnglish, tidy };
})();
