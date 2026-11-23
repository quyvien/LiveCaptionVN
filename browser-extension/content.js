// Combine adjacent rolling lines, with a hard deadline for text that stays visible.
const normalize = text => text.replace(/\s+/g, ' ').trim();
const english = code => /^en(?:-|$)/i.test(code || '');
let busy = false, session, previous, visible = [], exact = new Map(), staleLines = [];
const finishedExact = new Set();
let segment = 0, outbox = [], generation = Date.now();
// Full track captured by caption-track.js; sent once per session and track revision.
let sentTrack = '', trackCache = { revision: '', pieces: null }, trackFailures = 0;
function fullTrack(videoId) {
  const node = document.getElementById('livecaptionvn-caption-cues');
  const revision = node?.dataset?.revision || '';
  if (!revision.startsWith(videoId + ':') || revision === sentTrack) return null;
  if (trackCache.revision !== revision) {
    let parsed;
    try { parsed = JSON.parse(node.textContent); } catch {}
    trackCache = { revision, pieces: parsed?.id === videoId && Array.isArray(parsed.pieces) ? parsed.pieces : null };
  }
  return trackCache.pieces ? trackCache : null;
}
let cluster = [], clusterSince = 0;
const maxWait = 2400;
const sentenceStability = 480;
const endsSentence = text => /[.!?]["'”’)]?$/.test(text);
function overlap(left, right) {
  if (endsSentence(left.text)) return 0;
  const a = left.text.split(' '), b = right.text.split(' ');
  const sharedPart = right.parts.some(part => left.parts.includes(part));
  for (let count = Math.min(a.length, b.length - 1); count >= (sharedPart ? 1 : 2); count--) {
    if (a.slice(-count).every((word, i) => word === b[i])) return count;
  }
  return 0;
}
function reset() {
  generation++;
  segment = 0;
  visible = []; exact.clear(); finishedExact.clear(); outbox = []; cluster = [];
}
function add(text, observed, observedAt, timing = {}) {
  if (!text || text.length > 4000 || outbox.length >= 64) return null;
  outbox.push({ id: ++segment, text, observed, observedAt, ...timing });
  return segment;
}
function observeLines(rows, position, now, playing) {
  // Rolling captions keep some displayed lines and replace/extend the last line.
  const same = (line, row) => (line.node === row.node || visible.length > 1 || rows.length > 1) && line.text === row.text ||
    row.text.startsWith(line.text + ' ') || line.text.startsWith(row.text + ' ');
  let keep = Math.min(visible.length, rows.length);
  while (keep && !visible.slice(-keep).every((line, i) => same(line, rows[i]))) keep--;
  if (!keep && visible.length === 1 && rows.length === 1 && visible[0].node === rows[0].node &&
      (rows[0].parts.some(part => visible[0].parts.includes(part)) ||
        !visible[0].final && position - visible[0].observed < 1.25)) {
    // Same rendered line with a recognition correction, including non-prefix edits.
    keep = 1;
  }
  const departed = visible.slice(0, visible.length - keep);
  const tail = departed.at(-1);
  if (!keep && tail && rows.length && position - tail.observed <= 4) {
    const count = overlap(tail, rows[0]);
    if (count) rows[0] = { ...rows[0], carried: count };
  }
  visible = rows.map((row, i) => {
    const old = i < keep ? visible[visible.length - keep + i] : null;
    if (old?.finalId && row.text.startsWith(old.text + ' ')) {
      return { ...row, carried: old.text.split(' ').length, continues: old.finalId,
        observed: position, since: now, changed: now, final: false };
    }
    return { ...row, carried: old?.carried ?? row.carried ?? 0,
      observed: old?.observed ?? position, since: old?.since ?? now, final: old?.final ?? false,
      changed: row.text === old?.text ? old.changed : now,
      continues: old?.continues, finalId: old?.finalId };
  });
  const unfinished = departed.filter(line => !line.final);
  if (unfinished.length && !cluster.length) clusterSince = unfinished[0].since;
  cluster.push(...unfinished);
  const current = visible.filter(line => !line.final);
  const stableSentence = current.length && endsSentence(current.at(-1).text) &&
    current.every(line => now - line.changed >= sentenceStability);
  if (playing && current.length &&
      (stableSentence || now - (cluster.length ? clusterSince : current[0].since) >= maxWait)) {
    cluster.push(...current);
    current.forEach(line => { line.final = true; });
  }
  if (cluster.length && (!rows.length || endsSentence(cluster.at(-1).text) ||
      cluster.some(line => line.final) || now - clusterSince >= maxWait)) {
    let first = 0;
    for (let end = 1; end <= cluster.length; end++) {
      // A continuation must stay associated with its previously finalized segment.
      if (end < cluster.length && !cluster[end].continues) continue;
      const group = cluster.slice(first, end);
      const text = group.map(line => line.text.split(' ').slice(line.carried).join(' ')).filter(Boolean).join(' ');
      group.at(-1).finalId = add(text, group[0].observed, group[0].since, { continues: group[0].continues });
      first = end;
    }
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
  if (!track) {
    for (const selector of selectors) {
      rows = Array.from(document.querySelectorAll(selector))
        .filter(node => !video.ended && node.getClientRects().length && getComputedStyle(node).visibility === 'visible')
        .map(node => ({ node, parts: Array.from(node.querySelectorAll('.ytp-caption-segment')),
          text: normalize(node.innerText || '') })).filter(row => row.text);
      if (rows.length) break;
    }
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
        if (finishedExact.has(key)) continue;
        next.set(key, { text, observed: exact.get(key)?.observed ?? position,
          observedAt: exact.get(key)?.observedAt ?? now, start: cue.startTime, end: cue.endTime });
      }
      for (const [key, cue] of exact) {
        if (!next.has(key)) {
          finishedExact.add(key);
          add(cue.text, cue.observed, cue.observedAt, { start: cue.start, end: cue.end });
        }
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
  const fullCaptions = fullTrack(videoId);
  busy = true;
  try {
    const response = await chrome.runtime.sendMessage({ type: 'state', session, state: {
      videoId, position, paused, rate: video.playbackRate, seeking: video.seeking,
      captionStatus, generation, liveCaptions: outbox.map(({ observedAt, ...cue }) =>
        ({ ...cue, observedAgeMs: Math.max(0, now - observedAt) })),
      ...(fullCaptions && { captions: fullCaptions.pieces.map(([start, end, text]) => ({ start: start / 1000, end: end / 1000, text })) })
    } });
    // A rejected track must not block live captions; fall back after three attempts.
    if (fullCaptions && session === requestSession && (response?.ok || ++trackFailures >= 3)) {
      sentTrack = fullCaptions.revision; trackFailures = 0;
    }
    if (response?.ok && session === requestSession && generation === sentGeneration) outbox.splice(0, sent);
  } catch { /* The next sample retries unsent finalized captions. */ }
  finally { busy = false; }
}
chrome.runtime.onMessage.addListener(message => {
  if (message.type !== 'watch' || message.session === session) return;
  session = message.session;
  previous = null;
  staleLines = [];
  sentTrack = ''; trackFailures = 0;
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
