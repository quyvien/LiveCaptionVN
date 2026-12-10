// Listens to the paired tab's audio to measure the speaker's pitch, so the app can pick a male or
// female Vietnamese voice: one number (Hz) per voiced quarter second goes to the app on this computer.
// Only when the viewer chose "Giọng người nói" and the app asks, it also keeps about 8 seconds of the
// speaker's voice and sends them once to the same app, which makes the reading voice from them.
// Nothing is written to disk or sent anywhere else.
let stream = null, context = null, timer = null, gain = null, source = null, recorder = null, silent = null;
// The video the app wants a voice sample of (null: none), and whether it was already sent.
let wanted = null, sampleSent = false;
const collector = LiveCaptionVoiceSample.create();
// The original soundtrack, turned down under the Vietnamese voice (0: silent).
function setVolume(volume) {
  const value = Number.isFinite(volume) ? Math.min(Math.max(volume, 0), 0.5) : 0;
  if (gain) gain.gain.value = value;
}
function stopSampling() {
  if (recorder) {
    recorder.onaudioprocess = null;
    try { source?.disconnect(recorder); } catch {} // Not connected any more: nothing to undo.
    recorder.disconnect(); silent?.disconnect();
  }
  recorder = null; silent = null; collector.reset();
}
// A contiguous stream for the sample (the pitch timer only peeks at the latest audio).
function startSampling() {
  if (recorder || !context || !source) return;
  recorder = context.createScriptProcessor(4096, 1, 1);
  recorder.onaudioprocess = event => {
    if (!wanted || sampleSent) return;
    const samples = event.inputBuffer.getChannelData(0);
    collector.push(samples, context.sampleRate, !!LiveCaptionPitch.detect(samples.subarray(0, 2048), context.sampleRate));
    if (!collector.ready()) return;
    sampleSent = true;
    chrome.runtime.sendMessage({ type: 'voice-sample-ready', videoId: wanted, sampleRate: 16000, pcm: collector.take() }).catch(() => {});
    stopSampling();
  };
  // A processor only runs when connected onward; through a silent gain it adds nothing to the speakers.
  silent = context.createGain();
  silent.gain.value = 0;
  source.connect(recorder).connect(silent).connect(context.destination);
}
function stop() {
  stopSampling(); wanted = null; sampleSent = false; source = null;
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
  source = context.createMediaStreamSource(stream);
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
  if (message.type === 'voice-sample') {
    const videoId = message.want && typeof message.videoId === 'string' ? message.videoId : null;
    if (videoId !== wanted || !videoId) { stopSampling(); sampleSent = false; }
    wanted = videoId;
    if (wanted && !sampleSent) startSampling();
    reply({ ok: true });
  }
});
