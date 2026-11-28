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
async function disconnect(connection) {
  if (!connection) return;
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
  void serialize(async () => {
    const { connection } = await chrome.storage.session.get('connection');
    if (sender.url === chrome.runtime.getURL('popup.html')) {
      if (message.type === 'disconnect') { await disconnect(connection); return { ok: true }; }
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
      await chrome.storage.session.set({ connection: next });
      try {
        await muteTab(next);
        await chrome.tabs.sendMessage(tab.id, { type: 'watch', session: next.session });
      }
      catch {
        await disconnect(next);
        throw new Error('Không bắt đầu được phiên. Tải lại tab video (F5) rồi bấm Dịch video này.');
      }
      return { ok: true, muted: true };
    }
    if (!connection || sender.tab?.id !== connection.tabId || sender.frameId !== 0 || !supportedSite(sender.url))
      return { ok: false };
    if (message.type === 'ready') {
      await chrome.tabs.sendMessage(connection.tabId, { type: 'watch', session: connection.session });
      return { ok: true };
    }
    if (message.type !== 'state' || message.session !== connection.session) return { ok: false };
    const result = await post(connection, message.state).catch(() => null);
    if (!result || result.status === 403 || result.status === 410) await disconnect(connection);
    return { ok: !!result?.ok };
  }).then(reply, error => reply({ ok: false, error: error.message }));
  return true;
});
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
      if (connection?.tabId === tabId) await muteTab(connection);
    }).catch(() => {});
  }
});
