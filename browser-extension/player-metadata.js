// Observe only captions already displayed by the player. No caption requests.
(() => {
  const state = document.createElement('meta');
  state.id = 'livecaptionvn-caption-track';
  document.documentElement.append(state);
  const isEnglish = code => /^en(?:-|$)/i.test(code || '');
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
        id, available: Array.isArray(tracks) ? tracks.some(track => isEnglish(track.languageCode)) : null,
        language: active?.translationLanguage?.languageCode || active?.languageCode || null
      });
    } catch {
      state.textContent = '';
    }
  }
  setInterval(update, 150);
})();
