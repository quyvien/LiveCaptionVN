// Combine adjacent rolling lines, with a hard deadline for text that stays visible.
const normalize = text => text.replace(/\s+/g, ' ').trim();
const english = code => /^en(?:-|$)/i.test(code || '');
let busy = false, session, previous, visible = [], exact = new Map(), staleLines = [];
const finishedExact = new Set();
let segment = 0, outbox = [], generation = Date.now();
// Full track captured by caption-track.js (YouTube) or site-captions.js (other sites);
// sent once per session and track revision.
let sentTrack = '', trackCache = { revision: '', pieces: null }, trackFailures = 0;
// A track longer than the video belongs to another video (for example a prefetched next episode).
const fitsVideo = (pieces, video) => !Number.isFinite(video.duration) || video.duration <= 0 ||
  pieces.at(-1)[0] / 1000 <= video.duration + 120;
function fullTrack(videoId, video) {
  const node = document.getElementById('livecaptionvn-caption-cues');
  const revision = node?.dataset?.revision || '';
  if (!revision.startsWith(videoId + ':') || revision === sentTrack) return null;
  if (trackCache.revision !== revision) {
    let parsed;
    try { parsed = JSON.parse(node.textContent); } catch {}
    const pieces = parsed?.id === videoId && Array.isArray(parsed.pieces) && parsed.pieces.length ? parsed.pieces : null;
    trackCache = { revision, pieces: pieces && fitsVideo(pieces, video) ? pieces : null };
  }
  return trackCache.pieces ? trackCache : null;
}
// Sites that hand the browser a <track>: its cues are the whole caption file.
function textTrackCaptions(videoId, track, video) {
  const cues = Array.from(track?.cues || []);
  if (!cues.length) return null;
  const revision = `${videoId}:track:${cues.length}:${cues.at(-1).endTime}`;
  if (revision === sentTrack) return null;
  if (trackCache.revision !== revision) {
    const pieces = [];
    let chars = 0;
    for (const cue of cues) {
      const text = normalize(LiveCaptionSites.tidy(cue.getCueAsHTML?.().textContent || cue.text || '')).slice(0, 4000);
      if (!text || !(cue.endTime > cue.startTime) || pieces.length >= 20000 || chars + text.length > 1_000_000) continue;
      chars += text.length;
      pieces.push([Math.round(cue.startTime * 1000), Math.round(cue.endTime * 1000), text]);
    }
    trackCache = { revision, pieces: pieces.length && fitsVideo(pieces, video) ? pieces : null };
  }
  return trackCache.pieces ? trackCache : null;
}
function pickVideo(site) {
  if (site.name === 'youtube') return document.querySelector('video.html5-main-video') || document.querySelector('video');
  // Other players may keep previews or ads beside the main video: take the largest one.
  let best = null, area = -1;
  for (const node of document.querySelectorAll('video')) {
    const box = node.getBoundingClientRect?.();
    const size = box ? box.width * box.height : 0;
    if (size > area) { best = node; area = size; }
  }
  return best;
}
// Sites without a caption language: on-screen text must look English before it is translated.
let shown = { id: '', texts: [], seen: false };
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
  const page = LiveCaptionSites.find(location.href);
  if (!page) return;
  const { site, id: videoId } = page;
  const youtube = site.name === 'youtube';
  const video = pickVideo(site);
  if (!video || !Number.isFinite(video.currentTime)) return;
  const requestSession = session;
  const position = video.currentTime;
  const ad = youtube && !!document.querySelector('.ad-showing');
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
  // Other players may keep the track hidden and draw the cues themselves.
  const track = tracks.find(track => (track.mode === 'showing' || !youtube && track.mode === 'hidden') &&
    (english(track.language) || /english/i.test(track.label || '')));
  const button = youtube ? document.querySelector('.ytp-subtitles-button') : null;
  let metadata;
  if (youtube) try { metadata = JSON.parse(document.getElementById('livecaptionvn-caption-track')?.textContent); } catch {}
  if (metadata?.id !== videoId) metadata = null;
  const selectors = site.rows || ['.ytp-caption-window-container .caption-visual-line',
    '.ytp-caption-window-container .caption-window', '.ytp-caption-window-container .ytp-caption-segment',
    '.ytp-caption-window-container'];
  let rows = [];
  if (!track) {
    for (const selector of selectors) {
      rows = Array.from(document.querySelectorAll(selector))
        .filter(node => !video.ended && node.getClientRects().length && getComputedStyle(node).visibility === 'visible')
        .map(node => ({ node, parts: youtube ? Array.from(node.querySelectorAll('.ytp-caption-segment')) : [],
          text: normalize(youtube ? node.innerText || '' : LiveCaptionSites.tidy(node.innerText || '')) })).filter(row => row.text);
      if (rows.length) break;
    }
  }
  let notEnglish = false;
  if (!youtube) {
    if (shown.id !== videoId) shown = { id: videoId, texts: [], seen: false };
    // A rolling window, so switching the player to English subtitles is picked up.
    for (const row of rows) if (!shown.texts.includes(row.text)) shown.texts.push(row.text);
    shown.texts.splice(0, Math.max(0, shown.texts.length - 40));
    notEnglish = !track && LiveCaptionSites.looksEnglish(shown.texts) === false;
    if (notEnglish) rows = [];
    if (track || rows.length) shown.seen = true;
  }
  if (staleLines.length && rows.length === staleLines.length &&
      rows.every((row, i) => row.node === staleLines[i].node && row.text === staleLines[i].text))
    rows = [];
  else staleLines = [];
  const fullCaptions = fullTrack(videoId, video) || (!youtube && track ? textTrackCaptions(videoId, track, video) : null);
  if (!youtube && fullCaptions) shown.seen = true;
  // Pop-on captions disappear between lines; once seen, captions count as on.
  const enabled = !!track || button?.getAttribute('aria-pressed') === 'true' || (!button && rows.length > 0) ||
    !youtube && shown.seen && !notEnglish;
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
        const raw = cue.getCueAsHTML?.().textContent || cue.text || '';
        const text = normalize(youtube ? raw : LiveCaptionSites.tidy(raw));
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
  busy = true;
  try {
    const response = await chrome.runtime.sendMessage({ type: 'state', session, state: {
      videoId, position, paused, rate: video.playbackRate, seeking: video.seeking, clock: Date.now(),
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
