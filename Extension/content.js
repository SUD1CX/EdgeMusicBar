(() => {
  if (window.__embContentLoaded) return;
  window.__embContentLoaded = true;

  function detectApp() {
    const h = location.hostname;
    if (h.includes('spotify.com')) return 'spotify';
    if (h.includes('music.youtube.com')) return 'ytmusic';
    if (h.includes('music.apple.com')) return 'apple';
    return null;
  }

  const app = detectApp();
  if (!app) return;

  let bridgeState = {};

  window.addEventListener('message', ev => {
    if (ev.source === window && ev.data && ev.data.type === 'EMB_BRIDGE_STATE') {
      bridgeState = ev.data.payload || {};
      pushState();
    }
  });

  function parseTime(str) {
    if (!str) return 0;
    const parts = str.trim().split(':').map(Number);
    if (parts.some(isNaN)) return 0;
    if (parts.length === 2) return parts[0] * 60 + parts[1];
    if (parts.length === 3) return parts[0] * 3600 + parts[1] * 60 + parts[2];
    return 0;
  }

  function findTarget(selectors) {
    for (const sel of selectors) {
      const list = document.querySelectorAll(sel);
      for (const el of list) {
        const r = el.getBoundingClientRect();
        if (r.width > 0 && r.height > 0) return el;
      }
      if (list.length > 0) return list[0];
    }
    return null;
  }

  function readState() {
    const meta = navigator.mediaSession && navigator.mediaSession.metadata;
    let title = meta?.title || '';
    let artist = meta?.artist || '';
    let isPlaying = navigator.mediaSession?.playbackState === 'playing';
    let shuffle = 'off';
    let repeat = 'off';
    let position = bridgeState.position || 0;
    let duration = bridgeState.duration || 0;
    let volume = typeof bridgeState.volume === 'number' ? bridgeState.volume : 1;

    if (app === 'spotify') {
      const tEl = document.querySelector('[data-testid="context-item-info-title"] a, [data-testid="context-item-link"]');
      const aEl = document.querySelector('[data-testid="context-item-info-subtitles"], [data-testid="context-item-info-artist"]');
      if (tEl && tEl.textContent.trim()) title = tEl.textContent.trim();
      if (aEl && aEl.textContent.trim()) artist = aEl.textContent.trim();

      const pp = findTarget(['button[data-testid="control-button-playpause"]']);
      if (pp) {
        const lbl = (pp.getAttribute('aria-label') || '').toLowerCase();
        if (lbl) isPlaying = lbl.includes('pause');
      }

      const sh = findTarget([
        'button[data-testid="control-button-shuffle"]',
        '[data-testid="player-controls"] button[aria-label*="shuffle" i]'
      ]);
      if (sh) {
        const ac = sh.getAttribute('aria-checked');
        const ap = sh.getAttribute('aria-pressed');
        const lbl = (sh.getAttribute('aria-label') || '').toLowerCase();
        if (ac === 'mixed' || (lbl.includes('smart shuffle') && (lbl.includes('disable') || lbl.includes('turn off')))) {
          shuffle = 'smart';
        } else if (ac === 'true' || ap === 'true' || lbl.includes('disable shuffle') || lbl.includes('turn off shuffle')) {
          shuffle = 'on';
        }
      }

      const rp = findTarget([
        'button[data-testid="control-button-repeat"]',
        '[data-testid="player-controls"] button[aria-label*="repeat" i]'
      ]);
      if (rp) {
        const ac = rp.getAttribute('aria-checked');
        if (ac === 'mixed') repeat = 'one';
        else if (ac === 'true') repeat = 'all';
      }

      const posEl = document.querySelector('[data-testid="playback-position"]');
      const durEl = document.querySelector('[data-testid="playback-duration"]');
      if (posEl) position = parseTime(posEl.textContent);
      if (durEl) duration = parseTime(durEl.textContent);
    }
    else if (app === 'ytmusic') {
      const tEl = document.querySelector('ytmusic-player-bar .title.ytmusic-player-bar, ytmusic-player-bar yt-formatted-string.title');
      const aEl = document.querySelector('ytmusic-player-bar .byline.ytmusic-player-bar a, ytmusic-player-bar .byline.ytmusic-player-bar');
      if (tEl && tEl.textContent.trim()) title = tEl.textContent.trim();
      if (aEl && aEl.textContent.trim()) artist = aEl.textContent.split('•')[0].trim();
      if (typeof bridgeState.isPlaying === 'boolean') isPlaying = bridgeState.isPlaying;

      const bar = document.querySelector('ytmusic-player-bar');
      const sh = findTarget([
        'ytmusic-player-bar .shuffle',
        'ytmusic-player-bar tp-yt-paper-icon-button.shuffle',
        'ytmusic-player-bar button[aria-label*="shuffle" i]'
      ]);
      if (sh) {
        const innerBtn = sh.shadowRoot?.querySelector('button') || sh.querySelector('button') || sh;
        const ap = sh.getAttribute('aria-pressed') || innerBtn.getAttribute('aria-pressed');
        const lbl = (
          (sh.getAttribute('aria-label') || '') + ' ' +
          (sh.getAttribute('title') || '') + ' ' +
          (innerBtn.getAttribute('aria-label') || '') + ' ' +
          (innerBtn.getAttribute('title') || '')
        ).toLowerCase();
        const iconAttr = (sh.getAttribute('icon') || sh.querySelector('yt-icon')?.getAttribute('icon') || '').toLowerCase();
        const barShuf = (bar?.getAttribute('shuffle-mode') || '').toLowerCase();
        const hasDotCircle = !!(sh.querySelector('svg circle, svg ellipse') || sh.shadowRoot?.querySelector('svg circle, svg ellipse'));

        if (
          ap === 'true' ||
          sh.hasAttribute('active') ||
          sh.classList.contains('active') ||
          iconAttr.includes('shuffle_on') ||
          barShuf === 'on' || barShuf === 'true' ||
          bar?.hasAttribute('shuffle-on') ||
          lbl.includes('turn off') ||
          lbl.includes('turn shuffle off') ||
          lbl.includes('disable') ||
          lbl.includes('shuffle off') ||
          lbl.includes('shuffle is on') ||
          hasDotCircle
        ) {
          shuffle = 'on';
        }
      }

      const rm = (bar?.getAttribute('repeat-mode') || '').toUpperCase();
      if (rm === 'ONE') repeat = 'one';
      else if (rm === 'ALL') repeat = 'all';
      else if (rm === 'NONE') repeat = 'off';
      else {
        const rp = findTarget(['ytmusic-player-bar .repeat']);
        if (rp) {
          const lbl = ((rp.getAttribute('aria-label') || '') + ' ' + (rp.getAttribute('title') || '')).toLowerCase();
          if (lbl.includes('one')) repeat = 'one';
          else if (lbl.includes('all')) repeat = 'all';
        }
      }
    }
    else if (app === 'apple') {
      if (bridgeState.title) title = bridgeState.title;
      if (bridgeState.artist) artist = bridgeState.artist;
      if (typeof bridgeState.isPlaying === 'boolean') isPlaying = bridgeState.isPlaying;
      if (typeof bridgeState.shuffle === 'string') shuffle = bridgeState.shuffle;
      if (typeof bridgeState.repeat === 'string') repeat = bridgeState.repeat;
    }

    return {
      app,
      open: true,
      title: title || (app === 'spotify' ? 'Spotify' : app === 'ytmusic' ? 'YouTube Music' : 'Apple Music'),
      artist: artist || 'Ready to play',
      isPlaying,
      shuffle,
      repeat,
      position,
      duration,
      volume
    };
  }

  let lastPush = 0;
  function pushState(force = false) {
    const now = Date.now();
    if (!force && now - lastPush < 180) return;
    lastPush = now;
    try {
      chrome.runtime.sendMessage({ type: 'EMB_STATE', state: readState() }, () => {
        void chrome.runtime.lastError;
      });
    } catch (_) {}
  }

  chrome.runtime.onMessage.addListener((msg, _sender, sendResponse) => {
    if (msg && msg.type === 'EMB_COMMAND') {
      window.postMessage({ type: 'EMB_CMD', payload: msg.command }, '*');
      sendResponse({ ok: true });
    } else if (msg && msg.type === 'EMB_GET_STATE') {
      window.postMessage({ type: 'EMB_POLL_BRIDGE' }, '*');
      sendResponse(readState());
    }
    return true;
  });

  ['play', 'pause', 'volumechange', 'loadedmetadata', 'seeked'].forEach(evName => {
    document.addEventListener(evName, () => {
      window.postMessage({ type: 'EMB_POLL_BRIDGE' }, '*');
      pushState(true);
    }, true);
  });

  setInterval(() => {
    window.postMessage({ type: 'EMB_POLL_BRIDGE' }, '*');
    pushState(true);
  }, 800);

  setTimeout(() => {
    window.postMessage({ type: 'EMB_POLL_BRIDGE' }, '*');
    pushState(true);
  }, 400);
})();