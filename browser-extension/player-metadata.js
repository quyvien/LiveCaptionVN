// Observe only captions already displayed by the player. No caption requests.
(() => {
  const state = document.createElement('meta');
  state.id = 'livecaptionvn-caption-track';
  document.documentElement.append(state);
  // Languages the app translates (mirrors LiveCaptionSites.supported; this script runs without sites.js).
  const isSupported = code => /^(en|ja|ko|zh|fr|de|es|ru|th|pt)(?:-|$)/i.test(code || '');
  function update() {
    const url = new URL(location.href);
    const id = url.searchParams.get('v') || /^\/shorts\/([\w-]+)/.exec(url.pathname)?.[1];
    const player = document.querySelector('#movie_player');
    try {
      const response = player?.getPlayerResponse?.();
      if (!id || response?.videoDetails?.videoId !== id) {
        state.textContent = '';
        return;
      }
      const tracks = response.captions?.playerCaptionsTracklistRenderer?.captionTracks;
      const active = player.getOption?.('captions', 'track');
      state.textContent = JSON.stringify({
        id, available: Array.isArray(tracks) ? tracks.some(track => isSupported(track.languageCode)) : null,
        language: active?.translationLanguage?.languageCode || active?.languageCode || null
      });
    } catch {
      state.textContent = '';
    }
  }
  setInterval(update, 150);
})();
