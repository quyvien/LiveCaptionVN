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
  // Rough check that caption text is English.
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
  // Languages the app translates into Vietnamese (mirrors SourceLanguages.All in the app).
  const languages = ['en', 'ja', 'ko', 'zh', 'fr', 'de', 'es', 'ru', 'th', 'pt'];
  const primary = code => {
    const value = String(code || '').split(/[-_]/)[0].toLowerCase();
    return value === 'cmn' || value === 'yue' ? 'zh' : value;
  };
  const supported = code => languages.includes(primary(code));
  // Track labels when a player gives no language code ("English (auto-generated)", "日本語"…).
  const labels = [['en', /english/i], ['ja', /japanese|日本語/i], ['ko', /korean|한국어/], ['zh', /chinese|中文|普通话|國語|国语/i],
    ['fr', /french|français/i], ['de', /german|deutsch/i], ['es', /spanish|español/i], ['ru', /russian|русский/i],
    ['th', /thai|ไทย/i], ['pt', /portuguese|português/i]];
  // The language a track label names, as a code; null when it names none the app translates.
  const labelLanguage = label => labels.find(([, pattern]) => pattern.test(label || ''))?.[0] || null;
  const commonWords = {
    en: common,
    fr: new Set('le la les de des et un une est je tu il elle nous vous ce que qui pas pour dans sur avec mais du au'.split(' ')),
    de: new Set('der die das und ist ich du er sie wir nicht ein eine zu mit auf den dem für von auch es sich was'.split(' ')),
    es: new Set('el la los las de y que en un una es por con para no lo se su al del pero como más yo'.split(' ')),
    pt: new Set('o a os as de e que em um uma é não para com por se do da no na mas eu você isso'.split(' '))
  };
  // Language of caption text, for sites whose caption files carry none: a code ('vi' and 'other'
  // are not translated), or null when there is too little text to tell.
  function guessLanguage(texts) {
    const sample = [];
    let words = 0;
    for (const text of texts) {
      sample.push(String(text));
      words += String(text).split(/\s+/).filter(Boolean).length;
      if (words >= 600) break;
    }
    const joined = sample.join(' ');
    // Scripts first: Japanese uses kana beside Han, so it is checked before Chinese.
    if (/[぀-ヿ]/.test(joined)) return 'ja';
    if (/[가-힯]/.test(joined)) return 'ko';
    if (/[一-鿿]/.test(joined)) return joined.replace(/\s/g, '').length >= 8 ? 'zh' : null;
    if (/[฀-๿]/.test(joined)) return 'th';
    if (/[Ѐ-ӿ]/.test(joined)) return 'ru';
    const list = joined.toLowerCase().split(/\s+/).map(word => word.replace(/^[^\p{L}']+|[^\p{L}']+$/gu, '')).filter(Boolean);
    if (list.length < 12) return null;
    if ((joined.match(/[ăđơưạảấầẩẫậắằẳẵặẹẻẽếềểễệỉịọỏốồổỗộớờởỡợụủứừửữựỳỵỷỹ]/gi) || []).length >= 3) return 'vi';
    let best = 'other', hits = 0;
    for (const [code, set] of Object.entries(commonWords)) {
      const count = list.filter(word => set.has(word)).length;
      if (count > hits) { best = code; hits = count; }
    }
    return hits / list.length >= .12 ? best : 'other';
  }
  // Two-speaker subtitles ("- What money?\n- Don’t pretend.") and typographic quotes confuse the
  // translator: drop the turn dashes at each line start and use plain quotes. Keeps line breaks out.
  function tidy(text) {
    return String(text).replace(/[‘’‛′]/g, "'").replace(/[“”„″]/g, '"')
      .split(/\r?\n|<br\s*\/?>/i).map(line => line.replace(/^\s*[-–—]\s*(?=[^\d\s-])/, '')).join(' ');
  }
  return { site, find, looksEnglish, tidy, supported, labelLanguage, guessLanguage };
})();
