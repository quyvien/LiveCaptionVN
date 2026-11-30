// Speaking pitch (fundamental frequency) of one short audio frame, YIN method.
// Returns Hz for a clearly voiced frame in the speech range, or null (silence, noise, music chords).
var LiveCaptionPitch = (() => {
  const minHz = 70, maxHz = 400, threshold = .15, minRms = .01;
  function detect(samples, rate) {
    let energy = 0;
    for (let i = 0; i < samples.length; i++) energy += samples[i] * samples[i];
    if (Math.sqrt(energy / samples.length) < minRms) return null;
    const minLag = Math.floor(rate / maxHz), maxLag = Math.ceil(rate / minHz);
    const width = samples.length - maxLag;
    if (width < maxLag) return null;
    // Cumulative-mean-normalised difference d'(lag).
    const diff = new Float32Array(maxLag + 1);
    let running = 0;
    diff[0] = 1;
    for (let lag = 1; lag <= maxLag; lag++) {
      let sum = 0;
      for (let i = 0; i < width; i++) { const d = samples[i] - samples[i + lag]; sum += d * d; }
      running += sum;
      diff[lag] = running ? sum * lag / running : 1;
    }
    for (let lag = minLag; lag <= maxLag; lag++) {
      if (diff[lag] >= threshold) continue;
      while (lag + 1 <= maxLag && diff[lag + 1] < diff[lag]) lag++;
      // Parabolic interpolation around the minimum for sub-sample precision.
      const a = diff[lag - 1], b = diff[lag], c = lag + 1 <= maxLag ? diff[lag + 1] : b;
      const shift = (a - 2 * b + c) ? (a - c) / (2 * (a - 2 * b + c)) : 0;
      const hz = rate / (lag + shift);
      return hz >= minHz && hz <= maxHz ? hz : null;
    }
    return null;
  }
  const median = values => {
    const sorted = [...values].sort((x, y) => x - y), mid = sorted.length >> 1;
    return sorted.length % 2 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2;
  };
  return { detect, median };
})();
