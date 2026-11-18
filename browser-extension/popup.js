document.getElementById('connect').onclick = async () => {
  const result = await chrome.runtime.sendMessage({ type: 'configure', token: document.getElementById('token').value.trim().toUpperCase() });
  document.getElementById('status').textContent = result?.ok && result.muted
    ? 'Đã tắt tiếng tab YouTube. Giọng Việt phát từ app.'
    : result?.error || 'Không xác nhận được phiên dịch và trạng thái tắt tiếng.';
};
document.getElementById('disconnect').onclick = async () => {
  await chrome.runtime.sendMessage({ type: 'disconnect' });
  document.getElementById('status').textContent = 'Đã ngắt phiên YouTube.';
};
