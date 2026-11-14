document.getElementById('connect').onclick = async () => {
  const result = await chrome.runtime.sendMessage({ type: 'configure', token: document.getElementById('token').value.trim().toUpperCase() });
  document.getElementById('status').textContent = result?.ok ? 'Đã bắt đầu phiên YouTube. Xem phụ đề và trạng thái trong app.' : result?.error || 'Không kết nối được.';
};
document.getElementById('disconnect').onclick = async () => {
  await chrome.runtime.sendMessage({ type: 'disconnect' });
  document.getElementById('status').textContent = 'Đã ngắt phiên YouTube.';
};

