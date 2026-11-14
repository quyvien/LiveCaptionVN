// Combine adjacent rolling lines, with a hard deadline for text that stays visible.
const normalize = text => text.replace(/\s+/g, ' ').trim();
const english = code => /^en(?:-|$)/i.test(code || '');
let busy = false, session, previous, visible = [], exact = new Map(), staleLines = [];
let segment = 0, outbox = [], generation = Date.now();
let cluster = [], clusterSince = 0;
const maxWait = 2400;
function reset() {
  generation++;
  segment = 0;
  visible = []; exact.clear(); outbox = []; cluster = [];
}
function add(text, observed, timing = {}) {
  if (text && text.length <= 4000 && outbox.length < 64)
    outbox.push({ id: ++segment, text, observed, ...timing });
}
function observeLines(rows, position, now, playing) {
  // Rolling captions keep some displayed lines and replace/extend the last line.
  const same = (line, row) => (line.node === row.node || visible.length > 1 || rows.length > 1) && line.text === row.text ||
    row.text.startsWith(line.text + ' ') || line.text.startsWith(row.text + ' ');
  let keep = Math.min(visible.length, rows.length);
  while (keep && !visible.slice(-keep).every((line, i) => same(line, rows[i]))) keep--;
  if (!keep && visible.length === 1 && rows.length === 1 && visible[0].node === rows[0].node &&
      (position - visible[0].observed < 1.25 || rows[0].parts.some(part => visible[0].parts.includes(part)))) {
    // Same rendered line with a recognition correction, including non-prefix edits.
    keep = 1;
  }
  const departed = visible.slice(0, visible.length - keep).filter(line => !line.final);
  visible = rows.map((row, i) => {
    const old = i < keep ? visible[visible.length - keep + i] : null;
    return { ...row, observed: old?.observed ?? position, since: old?.since ?? now, final: old?.final ?? false };
  });
  if (departed.length && !cluster.length) clusterSince = departed[0].since;
  cluster.push(...departed);
  const current = visible.filter(line => !line.final);
  if (playing && current.length &&
      (now - (cluster.length ? clusterSince : current[0].since) >= maxWait)) {
    cluster.push(...current);
    current.forEach(line => { line.final = true; });
  }
  if (cluster.length && (!rows.length || /[.!?]["'”’)]?$/.test(cluster.at(-1).text) ||
      cluster.some(line => line.final) || now - clusterSince >= maxWait)) {
    add(cluster.map(line => line.text).join(' '), cluster[0].observed);
    cluster = [];
  }
}
async function sample() {
  if (!session || busy) return;
  const url = new URL(location.href);
  const videoId = url.searchParams.get('v') || /^\/shorts\/([\w-]+)/.exec(url.pathname)?.[1];
  const video = document.querySelector('video.html5-main-video') || document.querySelector('video');
  if (!video || !/^[\w-]{6,64}$/.test(videoId || '') || !Number.isFinite(video.currentTime)) return;
  const requestSession = session;
  const position = video.currentTime;
  const ad = !!document.querySelector('.ad-showing');
  const paused = video.paused || video.ended || ad || video.readyState < 3;
  const now = performance.now();
  if (!previous || previous.id !== videoId || previous.video !== video || previous.ad !== ad ||
      video.seeking && !previous.seeking || position < previous.position - .15 ||
      position - previous.position > Math.max(.65, (now - previous.now) / 1000 * video.playbackRate + .5)) {
    if (visible.length) staleLines = visible.slice();
    reset();
  }
  previous = { id: videoId, video, position, ad, seeking: video.seeking, now };
  const tracks = Array.from(video.textTracks || []);
  const track = tracks.find(track => track.mode === 'showing' && (english(track.language) || /english/i.test(track.label || '')));
  const button = document.querySelector('.ytp-subtitles-button');
  let metadata;
  try { metadata = JSON.parse(document.getElementById('livecaptionvn-caption-track')?.textContent); } catch {}
  if (metadata?.id !== videoId) metadata = null;
  const selectors = ['.ytp-caption-window-container .caption-visual-line',
    '.ytp-caption-window-container .caption-window', '.ytp-caption-window-container .ytp-caption-segment',
    '.ytp-caption-window-container'];
  let rows = [];
  for (const selector of selectors) {
    rows = Array.from(document.querySelectorAll(selector))
    .filter(node => !video.ended && node.getClientRects().length && getComputedStyle(node).visibility === 'visible')
    .map(node => ({ node, parts: Array.from(node.querySelectorAll('.ytp-caption-segment')),
      text: normalize(node.innerText || '') })).filter(row => row.text);
    if (rows.length) break;
  }
  if (staleLines.length && rows.length === staleLines.length &&
      rows.every((row, i) => row.node === staleLines[i].node && row.text === staleLines[i].text))
    rows = [];
  else staleLines = [];
  const enabled = !!track || button?.getAttribute('aria-pressed') === 'true' || (!button && rows.length > 0);
  let captionStatus = 'waiting';
  if (ad || video.seeking) captionStatus = 'waiting';
  else if (!track && (metadata?.available === false && !(enabled && english(metadata.language)) ||
           button?.getAttribute('aria-disabled') === 'true' && !enabled)) captionStatus = 'unavailable';
  else if (!enabled || !track && metadata?.language && !english(metadata.language)) captionStatus = 'enable';
  else {
    const active = Array.from(track?.activeCues || []).filter(cue => cue.startTime <= position && position < cue.endTime);
    if (track) {
      visible = [];
      const next = new Map();
      for (const cue of active) {
        const text = normalize(cue.getCueAsHTML?.().textContent || cue.text || '');
        const key = JSON.stringify([cue.id, cue.startTime]);
        next.set(key, { text, observed: exact.get(key)?.observed ?? position, start: cue.startTime, end: cue.endTime });
      }
      for (const [key, cue] of exact) {
        if (!next.has(key)) add(cue.text, cue.observed, { start: cue.start, end: cue.end });
      }
      exact = next;
      if (active.length) captionStatus = 'active';
    } else {
      observeLines(rows, position, now, !paused);
      if (rows.length) captionStatus = 'active';
    }
  }
  if (captionStatus === 'enable' || captionStatus === 'unavailable') {
    if (visible.length || outbox.length || exact.size || cluster.length) reset();
  }
  const sent = outbox.length;
  const sentGeneration = generation;
  busy = true;
  try {
    const response = await chrome.runtime.sendMessage({ type: 'state', session, state: {
      videoId, position, paused, rate: video.playbackRate, seeking: video.seeking,
      captionStatus, generation, liveCaptions: outbox.slice()
    } });
    if (response?.ok && session === requestSession && generation === sentGeneration) outbox.splice(0, sent);
  } catch { /* The next sample retries unsent finalized captions. */ }
  finally { busy = false; }
}
chrome.runtime.onMessage.addListener(message => {
  if (message.type !== 'watch') return;
  session = message.session;
  previous = null;
  staleLines = [];
  reset();
  void sample();
});
document.addEventListener('seeking', event => {
  if (session && event.target === previous?.video) {
    if (visible.length) staleLines = visible.slice();
    reset();
  }
}, true);
setInterval(sample, 120);
chrome.runtime.sendMessage({ type: 'ready' }).catch(() => {});
