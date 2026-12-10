// Serialize relay requests so a stop cannot arrive before an in-flight sample.
let relay = Promise.resolve();
function post(connection, state) {
  return fetch('http://127.0.0.1:18765/state', {
    method: 'POST', headers: { 'Content-Type': 'application/json', 'X-LiveCaption-Token': connection.token },
    body: JSON.stringify({ ...state, sessionId: connection.session }), signal: AbortSignal.timeout(1500), cache: 'no-store'
  });
}
function serialize(action) {
  const result = relay.then(action);
  relay = result.catch(() => {});
  return result;
}
importScripts('sites.js');
// Any page of a supported site may send state (single-page apps change video without reloading).
const supportedSite = url => !!LiveCaptionSites.site(url || '');
const videoPage = url => !!LiveCaptionSites.find(url || '');
// Speaker pitch from offscreen.js, waiting for the next state sample to place it on the video clock.
let pitchFrames = [];
// What offscreen.js was last told about a voice sample ("Giọng người nói"), to pass on changes only.
let sampleAsk = 'false:';
const offscreenUrl = chrome.runtime.getURL('offscreen.html');
// How loud the original soundtrack stays under the Vietnamese voice: off, low or medium.
const VOLUMES = [0, 0.1, 0.25];
async function originalVolume() {
  const saved = await chrome.storage.local?.get('originalVolume').catch(() => null);
  return VOLUMES.includes(saved?.originalVolume) ? saved.originalVolume : 0;
}
async function startCapture(tabId) {
  // Tab capture also stops the tab playing through the speakers, so no mute is needed.
  const streamId = await chrome.tabCapture.getMediaStreamId({ targetTabId: tabId });
  const open = await chrome.runtime.getContexts?.({ contextTypes: ['OFFSCREEN_DOCUMENT'] }).catch(() => []);
  if (!open?.length) await chrome.offscreen.createDocument({ url: 'offscreen.html', reasons: ['USER_MEDIA'],
    justification: 'Measure the speaker pitch of the paired tab to choose a male or female Vietnamese voice, and, when the user picks the speaker voice, keep a short sample of it for the local app.' });
  const started = await chrome.runtime.sendMessage({ target: 'offscreen', type: 'capture', streamId, volume: await originalVolume() });
  if (!started?.ok) throw new Error('capture failed');
}
async function stopCapture() {
  pitchFrames = []; sampleAsk = 'false:';
  await chrome.runtime.sendMessage({ target: 'offscreen', type: 'stop' }).catch(() => {});
  await chrome.offscreen?.closeDocument().catch(() => {});
}
// Place each pitch frame on the video clock using the sample's position and wall time.
function withPitch(state) {
  const { clock, ...rest } = state;
  const frames = pitchFrames; pitchFrames = [];
  if (!Number.isFinite(clock) || rest.paused || rest.seeking || !frames.length) return rest;
  const pitch = frames.filter(frame => clock - frame.at < 3000)
    .map(frame => ({ position: rest.position - (clock - frame.at) / 1000 * (rest.rate || 1), hz: frame.hz }))
    .filter(frame => frame.position >= 0).slice(-400);
  return pitch.length ? { ...rest, pitch } : rest;
}
async function disconnect(connection) {
  if (!connection) return;
  if (connection.captured) await stopCapture();
  if (connection.mutedBySession) {
    const tab = await chrome.tabs.get(connection.tabId).catch(() => null);
    if (tab?.mutedInfo?.muted && tab.mutedInfo.extensionId === chrome.runtime.id)
      await chrome.tabs.update(connection.tabId, { muted: false });
  }
  await chrome.storage.session.remove('connection');
  await chrome.tabs.sendMessage(connection.tabId, { type: 'watch', session: null }).catch(() => {});
  await post(connection, { stopped: true }).catch(() => {});
}
async function muteTab(connection) {
  const tab = await chrome.tabs.get(connection.tabId);
  if (tab.mutedInfo?.muted) return;
  // Save ownership before muting so disconnect can restore it even after a worker restart.
  if (!connection.mutedBySession) {
    connection.mutedBySession = true;
    await chrome.storage.session.set({ connection });
  }
  const muted = await chrome.tabs.update(connection.tabId, { muted: true });
  if (!muted.mutedInfo?.muted) throw new Error('Không xác nhận được tab video đã tắt tiếng.');
}
chrome.runtime.onMessage.addListener((message, sender, reply) => {
  if (message.target === 'offscreen') return; // For offscreen.js.
  if (sender.url === offscreenUrl) {
    if (message.type === 'pitch' && Number.isFinite(message.at) && message.hz >= 50 && message.hz <= 500)
      pitchFrames = [...pitchFrames.slice(-399), { at: message.at, hz: message.hz }];
    if (message.type === 'voice-sample-ready') void serialize(() => sendVoiceSample(message));
    return;
  }
  void serialize(async () => {
    const { connection } = await chrome.storage.session.get('connection');
    if (sender.url === chrome.runtime.getURL('popup.html')) {
      if (message.type === 'disconnect') { await disconnect(connection); return { ok: true }; }
      if (message.type === 'volume') {
        if (!VOLUMES.includes(message.volume)) return { ok: false };
        await chrome.storage.local?.set({ originalVolume: message.volume });
        // Only a captured tab can be turned down; a muted tab (no capture) stays silent.
        if (connection?.captured) await chrome.runtime.sendMessage({ target: 'offscreen', type: 'volume', volume: message.volume });
        return { ok: true, applied: !!connection?.captured };
      }
      if (message.type !== 'configure') return { ok: false };
      if (!/^[A-F0-9]{48}$/.test(message.token || '')) throw new Error('Mã ghép nối không hợp lệ.');
      const [tab] = await chrome.tabs.query({ active: true, currentWindow: true });
      if (!tab?.id || !videoPage(tab.url)) throw new Error('Mở tiện ích tại trang đang phát video YouTube, Netflix, Udemy hoặc Coursera.');
      await disconnect(connection);
      const current = await chrome.tabs.get(tab.id);
      const next = { tabId: tab.id, token: message.token, session: crypto.randomUUID(),
        mutedBySession: !current.mutedInfo?.muted };
      const result = await post(next, { started: true });
      if (!result.ok) throw new Error('App từ chối kết nối. Kiểm tra mã ghép nối.');
      // Listening to the tab lets the app match the speaker's voice; without it, mute the tab as before.
      try { await startCapture(tab.id); next.captured = true; next.mutedBySession = false; }
      catch { await stopCapture().catch(() => {}); }
      await chrome.storage.session.set({ connection: next });
      try {
        if (!next.captured) await muteTab(next);
        await chrome.tabs.sendMessage(tab.id, { type: 'watch', session: next.session });
      }
      catch {
        await disconnect(next);
        throw new Error('Không bắt đầu được phiên. Tải lại tab video (F5) rồi bấm Dịch video này.');
      }
      return { ok: true, muted: true, voice: !!next.captured };
    }
    if (!connection || sender.tab?.id !== connection.tabId || sender.frameId !== 0 || !supportedSite(sender.url))
      return { ok: false };
    if (message.type === 'ready') {
      await chrome.tabs.sendMessage(connection.tabId, { type: 'watch', session: connection.session });
      return { ok: true };
    }
    if (message.type !== 'state' || message.session !== connection.session) return { ok: false };
    const result = await post(connection, withPitch(message.state || {})).catch(() => null);
    if (!result || result.status === 403 || result.status === 410) await disconnect(connection);
    else if (result.ok && connection.captured) await passSampleAsk(result, message.state?.videoId);
    return { ok: !!result?.ok };
  }).then(reply, error => reply({ ok: false, error: error.message }));
  return true;
});
// The app's reply to a state sample says whether it wants a voice sample of this video.
async function passSampleAsk(result, videoId) {
  const answer = await Promise.resolve().then(() => result.json()).catch(() => null);
  const want = answer?.voiceSample === true && typeof videoId === 'string';
  const ask = want ? `true:${videoId}` : 'false:';
  if (ask === sampleAsk) return;
  sampleAsk = ask;
  await chrome.runtime.sendMessage({ target: 'offscreen', type: 'voice-sample', want, videoId: want ? videoId : undefined }).catch(() => {});
}
// About 8 s of the speaker, once: only to the paired app on this computer, with the pairing code.
async function sendVoiceSample(message) {
  const { connection } = await chrome.storage.session.get('connection');
  if (!connection?.captured || typeof message.pcm !== 'string' || typeof message.videoId !== 'string' || message.sampleRate !== 16000) return;
  const result = await fetch('http://127.0.0.1:18765/voice-sample', {
    method: 'POST', headers: { 'Content-Type': 'application/json', 'X-LiveCaption-Token': connection.token },
    body: JSON.stringify({ sessionId: connection.session, videoId: message.videoId, sampleRate: 16000, pcm: message.pcm }),
    signal: AbortSignal.timeout(5000), cache: 'no-store'
  }).catch(() => null);
  // Lost on the way: stop, and the app's next request (it still wants one) collects a new sample.
  if (!result?.ok && sampleAsk !== 'false:') {
    sampleAsk = 'false:';
    await chrome.runtime.sendMessage({ target: 'offscreen', type: 'voice-sample', want: false }).catch(() => {});
  }
}
function stopTab(tabId) {
  void serialize(async () => {
    const { connection } = await chrome.storage.session.get('connection');
    if (connection?.tabId === tabId) await disconnect(connection);
  });
}
chrome.tabs.onRemoved.addListener(stopTab);
chrome.tabs.onUpdated.addListener((tabId, change) => {
  if (change.url && !videoPage(change.url)) { stopTab(tabId); return; }
  if (change.mutedInfo?.muted === false) {
    void serialize(async () => {
      const { connection } = await chrome.storage.session.get('connection');
      if (connection?.tabId === tabId && !connection.captured) await muteTab(connection);
    }).catch(() => {});
  }
});
