// "Giọng người nói": keeps a few seconds of the speaker's voice, as 16 kHz mono int16, so the app on
// this computer can read the translation in a similar voice. Used by offscreen.js only when the app
// asks; nothing here stores or sends audio by itself.
var LiveCaptionVoiceSample = (() => {
  function create({ targetSeconds = 8, rate = 16000 } = {}) {
    const target = Math.round(targetSeconds * rate);
    let kept = new Int16Array(target), length = 0;
    // Box-filter down to `rate`: each output sample averages the input samples it covers.
    function push(samples, sampleRate, voiced) {
      if (!voiced || length >= target || !samples?.length || !(sampleRate > 0)) return;
      const step = sampleRate / rate;
      for (let start = 0; start + step <= samples.length + 1e-9 && length < target; start += step) {
        const from = Math.floor(start), to = Math.min(samples.length, Math.max(from + 1, Math.floor(start + step)));
        let sum = 0;
        for (let i = from; i < to; i++) sum += samples[i];
        const value = Math.max(-1, Math.min(1, sum / (to - from)));
        kept[length++] = Math.round(value * 32767);
      }
    }
    function ready() { return length >= target; }
    function take() {
      const bytes = new Uint8Array(kept.buffer, 0, length * 2);
      let binary = '';
      for (let i = 0; i < bytes.length; i += 0x8000) binary += String.fromCharCode(...bytes.subarray(i, i + 0x8000));
      reset();
      return btoa(binary);
    }
    function reset() { kept = new Int16Array(target); length = 0; }
    return { push, ready, take, reset };
  }
  return { create };
})();
