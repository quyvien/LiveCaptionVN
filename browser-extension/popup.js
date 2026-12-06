document.getElementById('connect').onclick = async () => {
  const result = await chrome.runtime.sendMessage({ type: 'configure', token: document.getElementById('token').value.trim().toUpperCase() });
  document.getElementById('status').textContent = result?.ok && result.muted
    ? (result.voice ? 'Đã hạ tiếng tab video. App tự chọn giọng nam/nữ theo người nói.' : 'Đã tắt tiếng tab video. Giọng Việt phát từ app.')
    : result?.error || 'Không xác nhận được phiên dịch và trạng thái tắt tiếng.';
};
document.getElementById('disconnect').onclick = async () => {
  await chrome.runtime.sendMessage({ type: 'disconnect' });
  document.getElementById('status').textContent = 'Đã ngắt phiên dịch.';
};
const volume = document.getElementById('volume');
chrome.storage.local.get('originalVolume').then(saved => { volume.value = String(saved?.originalVolume ?? 0); });
volume.onchange = async () => {
  const result = await chrome.runtime.sendMessage({ type: 'volume', volume: Number(volume.value) });
  document.getElementById('status').textContent = !result?.ok ? 'Không đổi được mức tiếng gốc.'
    : result.applied ? 'Đã đổi mức tiếng gốc.' : 'Đã lưu. Áp dụng từ lần bấm “Dịch video này” tiếp theo.';
};
