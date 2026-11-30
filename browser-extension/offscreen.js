// Listens to the paired tab's audio only to measure the speaker's pitch, so the app can pick a
// male or female Vietnamese voice. Nothing is recorded, stored or sent except one number (Hz)
// per voiced quarter second, relayed to the app on this computer.
let stream = null, context = null, timer = null;
function stop() {
  clearInterval(timer); timer = null;
  stream?.getTracks().forEach(track => track.stop()); stream = null;
  context?.close().catch(() => {}); context = null;
}
async function start(streamId) {
  stop();
  stream = await navigator.mediaDevices.getUserMedia({
    audio: { mandatory: { chromeMediaSource: 'tab', chromeMediaSourceId: streamId } }, video: false });
  context = new AudioContext();
  const analyser = context.createAnalyser();
  analyser.fftSize = 2048;
  // Not connected to the speakers: the tab stays silent while the app speaks Vietnamese.
  context.createMediaStreamSource(stream).connect(analyser);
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
    start(message.streamId).then(() => reply({ ok: true }), () => { stop(); reply({ ok: false }); });
    return true;
  }
  if (message.type === 'stop') { stop(); reply({ ok: true }); }
});
