document.getElementById('connect').onclick = async () => {
  const result = await chrome.runtime.sendMessage({ type: 'configure', token: document.getElementById('token').value.trim().toUpperCase() });
  document.getElementById('status').textContent = result?.ok && result.muted
    ? (result.voice ? 'Đã tắt tiếng tab video. App tự chọn giọng nam/nữ theo người nói.' : 'Đã tắt tiếng tab video. Giọng Việt phát từ app.')
    : result?.error || 'Không xác nhận được phiên dịch và trạng thái tắt tiếng.';
};
document.getElementById('disconnect').onclick = async () => {
  await chrome.runtime.sendMessage({ type: 'disconnect' });
  document.getElementById('status').textContent = 'Đã ngắt phiên dịch.';
};
