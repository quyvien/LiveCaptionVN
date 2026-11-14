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
const youtube = url => /^https:\/\/(www|m)\.youtube\.com\//.test(url || '');
async function disconnect(connection) {
  if (!connection) return;
  await chrome.storage.session.remove('connection');
  await chrome.tabs.sendMessage(connection.tabId, { type: 'watch', session: null }).catch(() => {});
  await post(connection, { stopped: true }).catch(() => {});
}
chrome.runtime.onMessage.addListener((message, sender, reply) => {
  void serialize(async () => {
    const { connection } = await chrome.storage.session.get('connection');
    if (sender.url === chrome.runtime.getURL('popup.html')) {
      if (message.type === 'disconnect') { await disconnect(connection); return { ok: true }; }
      if (message.type !== 'configure') return { ok: false };
      if (!/^[A-F0-9]{48}$/.test(message.token || '')) throw new Error('Mã ghép nối không hợp lệ.');
      const [tab] = await chrome.tabs.query({ active: true, currentWindow: true });
      if (!tab?.id || !youtube(tab.url)) throw new Error('Mở tiện ích tại tab YouTube.');
      await disconnect(connection);
      const next = { tabId: tab.id, token: message.token, session: crypto.randomUUID() };
      const result = await post(next, { started: true });
      if (!result.ok) throw new Error('App từ chối kết nối. Kiểm tra mã ghép nối.');
      await chrome.storage.session.set({ connection: next });
      try { await chrome.tabs.sendMessage(tab.id, { type: 'watch', session: next.session }); }
      catch {
        await disconnect(next);
        throw new Error('Tải lại tab YouTube rồi bấm Dịch video này.');
      }
      return { ok: true };
    }
    if (!connection || sender.tab?.id !== connection.tabId || sender.frameId !== 0 || !youtube(sender.url))
      return { ok: false };
    if (message.type === 'ready') {
      await chrome.tabs.sendMessage(connection.tabId, { type: 'watch', session: connection.session });
      return { ok: true };
    }
    if (message.type !== 'state' || message.session !== connection.session) return { ok: false };
    const result = await post(connection, message.state);
    return { ok: result.ok };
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
  if (change.url && !youtube(change.url)) stopTab(tabId);
});
