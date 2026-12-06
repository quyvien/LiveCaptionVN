// Listens to the paired tab's audio only to measure the speaker's pitch, so the app can pick a
// male or female Vietnamese voice. Nothing is recorded, stored or sent except one number (Hz)
// per voiced quarter second, relayed to the app on this computer.
let stream = null, context = null, timer = null, gain = null;
// The original soundtrack, turned down under the Vietnamese voice (0: silent).
function setVolume(volume) {
  const value = Number.isFinite(volume) ? Math.min(Math.max(volume, 0), 0.5) : 0;
  if (gain) gain.gain.value = value;
}
function stop() {
  clearInterval(timer); timer = null;
  stream?.getTracks().forEach(track => track.stop()); stream = null;
  context?.close().catch(() => {}); context = null; gain = null;
}
async function start(streamId, volume) {
  stop();
  stream = await navigator.mediaDevices.getUserMedia({
    audio: { mandatory: { chromeMediaSource: 'tab', chromeMediaSourceId: streamId } }, video: false });
  context = new AudioContext();
  const analyser = context.createAnalyser();
  analyser.fftSize = 2048;
  // Capturing silences the tab; the gain plays the original back as quietly as the user chose (silent by default).
  const source = context.createMediaStreamSource(stream);
  source.connect(analyser);
  gain = context.createGain();
  setVolume(volume);
  source.connect(gain).connect(context.destination);
  const buffer = new Float32Array(analyser.fftSize);
  let voiced = [], ticks = 0;
  timer = setInterval(() => {
    analyser.getFloatTimeDomainData(buffer);
    const hz = LiveCaptionPitch.detect(buffer, context.sampleRate);
    if (hz) voiced.push(hz);
    if (++ticks < 5) return;
    // One value per 250 ms when most of it was voiced.
    if (voiced.length >= 3)
      chrome.runtime.sendMessage({ type: 'pitch', at: Date.now() - 125, hz: Math.round(LiveCaptionPitch.median(voiced)) }).catch(() => {});
    voiced = []; ticks = 0;
  }, 50);
}
chrome.runtime.onMessage.addListener((message, sender, reply) => {
  if (message.target !== 'offscreen') return;
  if (message.type === 'capture') {
    start(message.streamId, message.volume).then(() => reply({ ok: true }), () => { stop(); reply({ ok: false }); });
    return true;
  }
  if (message.type === 'stop') { stop(); reply({ ok: true }); }
  if (message.type === 'volume') { setVolume(message.volume); reply({ ok: true }); }
});
