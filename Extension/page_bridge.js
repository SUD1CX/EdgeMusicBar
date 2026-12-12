(() => {
  if (window.__embBridgeLoaded) return;
  window.__embBridgeLoaded = true;

  const mediaElements = new Set();

  const origPlay = HTMLMediaElement.prototype.play;
  HTMLMediaElement.prototype.play = function (...args) {
    mediaElements.add(this);
    return origPlay.apply(this, args);
  };

  function trackExistingMedia() {
    document.querySelectorAll('audio, video').forEach(el => mediaElements.add(el));
  }

  function getApp() {
    const h = location.hostname;
    if (h.includes('spotify.com')) return 'spotify';
    if (h.includes('music.youtube.com')) return 'ytmusic';
    if (h.includes('music.apple.com')) return 'apple';
    return null;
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

  function queryDeep(root, predicate) {
    if (!root) return null;
    const all = root.querySelectorAll('*');
    for (const el of all) {
      if (predicate(el)) return el;
      if (el.shadowRoot) {
        const hit = queryDeep(el.shadowRoot, predicate);
        if (hit) return hit;
      }
    }
    return null;
  }

  function clickClean(el) {
    if (!el) return false;
    const target = el.shadowRoot?.querySelector('button') || el;
    if (target.disabled || target.getAttribute('aria-disabled') === 'true') return false;
    target.click();
    return true;
  }

  function setDomSlider(selector, ratio) {
    const bar = document.querySelector(selector);
    if (!bar) return false;
    const rect = bar.getBoundingClientRect();
    if (!rect.width) return false;
    const clamped = Math.max(0, Math.min(1, ratio));
    const x = rect.left + clamped * rect.width;
    const y = rect.top + rect.height / 2;

    const ptrInit = { bubbles: true, cancelable: true, clientX: x, clientY: y, pointerId: 1, pointerType: 'mouse', isPrimary: true, buttons: 1 };
    const mouseInit = { bubbles: true, cancelable: true, clientX: x, clientY: y, buttons: 1 };

    bar.dispatchEvent(new PointerEvent('pointerdown', ptrInit));
    bar.dispatchEvent(new MouseEvent('mousedown', mouseInit));
    bar.dispatchEvent(new PointerEvent('pointerup', { ...ptrInit, buttons: 0 }));
    bar.dispatchEvent(new MouseEvent('mouseup', { ...mouseInit, buttons: 0 }));
    return true;
  }

  function setReactRange(selector, ratio) {
    const input = document.querySelector(selector);
    if (!input) return false;
    const min = parseFloat(input.min || '0');
    const max = parseFloat(input.max || '1');
    const target = min + Math.max(0, Math.min(1, ratio)) * (max - min);
    const setter = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value')?.set;
    if (setter) setter.call(input, String(target));
    else input.value = String(target);
    input.dispatchEvent(new Event('input', { bubbles: true }));
    input.dispatchEvent(new Event('change', { bubbles: true }));
    return true;
  }

  function parseTime(str) {
    if (!str) return 0;
    const parts = str.trim().split(':').map(Number);
    if (parts.some(isNaN)) return 0;
    if (parts.length === 2) return parts[0] * 60 + parts[1];
    if (parts.length === 3) return parts[0] * 3600 + parts[1] * 60 + parts[2];
    return 0;
  }

  function handleCommand(cmd) {
    const app = getApp();
    trackExistingMedia();

    if (app === 'spotify') {
      if (cmd.action === 'playPause') {
        clickClean(findTarget(['button[data-testid="control-button-playpause"]']));
      } else if (cmd.action === 'next') {
        clickClean(findTarget(['button[data-testid="control-button-skip-forward"]']));
      } else if (cmd.action === 'prev') {
        clickClean(findTarget(['button[data-testid="control-button-skip-back"]']));
      } else if (cmd.action === 'toggleShuffle') {
        clickClean(findTarget([
          'button[data-testid="control-button-shuffle"]',
          '[data-testid="player-controls"] button[aria-label*="shuffle" i]'
        ]));
      } else if (cmd.action === 'toggleRepeat') {
        clickClean(findTarget([
          'button[data-testid="control-button-repeat"]',
          '[data-testid="player-controls"] button[aria-label*="repeat" i]'
        ]));
      } else if (cmd.action === 'setVolume') {
        const v = Math.max(0, Math.min(1, cmd.value));
        const okDom = setDomSlider('[data-testid="volume-bar"] [data-testid="progress-bar-background"], [data-testid="volume-bar"] [data-testid="progress-bar"]', v);
        const okRange = setReactRange('[data-testid="volume-bar"] input[type="range"]', v);
        if (!okDom && !okRange) mediaElements.forEach(el => { el.volume = v; });
      } else if (cmd.action === 'seek') {
        const totalEl = document.querySelector('[data-testid="playback-duration"]');
        const total = parseTime(totalEl ? totalEl.textContent : '');
        if (total > 0) {
          setDomSlider('[data-testid="playback-progressbar"] [data-testid="progress-bar-background"], [data-testid="playback-progressbar"] [data-testid="progress-bar"]', cmd.value / total);
        }
      }
      return;
    }

    if (app === 'ytmusic') {
      const mp = document.getElementById('movie_player');
      const vid = document.querySelector('video.html5-main-video') || [...mediaElements][0];
      if (cmd.action === 'playPause') {
        clickClean(findTarget(['#play-pause-button', 'ytmusic-player-bar #play-pause-button']));
      } else if (cmd.action === 'next') {
        clickClean(findTarget(['ytmusic-player-bar .next-button']));
      } else if (cmd.action === 'prev') {
        clickClean(findTarget(['ytmusic-player-bar .previous-button']));
      } else if (cmd.action === 'toggleShuffle') {
        clickClean(findTarget([
          'ytmusic-player-bar .shuffle',
          'ytmusic-player-bar tp-yt-paper-icon-button.shuffle',
          'ytmusic-player-bar button[aria-label*="shuffle" i]'
        ]));
      } else if (cmd.action === 'toggleRepeat') {
        clickClean(findTarget([
          'ytmusic-player-bar .repeat',
          'ytmusic-player-bar tp-yt-paper-icon-button.repeat'
        ]));
      } else if (cmd.action === 'setVolume') {
        const v = Math.max(0, Math.min(1, cmd.value));
        const pct = Math.round(v * 100);
        if (mp && typeof mp.setVolume === 'function') {
          if (v > 0 && typeof mp.isMuted === 'function' && mp.isMuted()) mp.unMute();
          mp.setVolume(pct);
        } else if (vid) {
          vid.volume = v;
        }
        const vs = document.querySelector('#volume-slider');
        if (vs) vs.value = pct;
      } else if (cmd.action === 'seek') {
        if (mp && typeof mp.seekTo === 'function') mp.seekTo(cmd.value, true);
        else if (vid && isFinite(vid.duration)) vid.currentTime = cmd.value;
      }
      return;
    }

    if (app === 'apple') {
      const mk = window.MusicKit && window.MusicKit.getInstance ? window.MusicKit.getInstance() : null;
      if (mk) {
        if (cmd.action === 'playPause') {
          if (mk.isPlaying) mk.pause();
          else mk.play();
        } else if (cmd.action === 'next') mk.skipToNextItem();
        else if (cmd.action === 'prev') mk.skipToPreviousItem();
        else if (cmd.action === 'seek') mk.seekToTime(cmd.value);
        else if (cmd.action === 'setVolume') mk.volume = Math.max(0, Math.min(1, cmd.value));
        else if (cmd.action === 'toggleShuffle') {
          const cur = typeof mk.shuffleMode === 'number' ? mk.shuffleMode : (mk.player?.shuffleMode || 0);
          const next = cur ? 0 : 1;
          if ('shuffleMode' in mk) mk.shuffleMode = next;
          if (mk.player && 'shuffleMode' in mk.player) mk.player.shuffleMode = next;
        } else if (cmd.action === 'toggleRepeat') {
          const cur = typeof mk.repeatMode === 'number' ? mk.repeatMode : (mk.player?.repeatMode || 0);
          const next = cur === 0 ? 2 : (cur === 2 ? 1 : 0);
          if ('repeatMode' in mk) mk.repeatMode = next;
          if (mk.player && 'repeatMode' in mk.player) mk.player.repeatMode = next;
        }
      } else {
        if (cmd.action === 'toggleShuffle') {
          const btn = queryDeep(document, el => el.tagName === 'BUTTON' && /shuffle/i.test(el.getAttribute('aria-label') || ''));
          if (btn) btn.click();
        } else if (cmd.action === 'toggleRepeat') {
          const btn = queryDeep(document, el => el.tagName === 'BUTTON' && /repeat/i.test(el.getAttribute('aria-label') || ''));
          if (btn) btn.click();
        } else if (cmd.action === 'setVolume') {
          mediaElements.forEach(el => { el.volume = Math.max(0, Math.min(1, cmd.value)); });
        } else if (cmd.action === 'seek') {
          mediaElements.forEach(el => { if (isFinite(el.duration)) el.currentTime = cmd.value; });
        }
      }
    }
  }

  function getBridgeState() {
    const app = getApp();
    trackExistingMedia();

    if (app === 'ytmusic') {
      const mp = document.getElementById('movie_player');
      const vid = document.querySelector('video.html5-main-video') || [...mediaElements][0];
      let vol = 1;
      if (mp && typeof mp.getVolume === 'function') {
        vol = (mp.isMuted && mp.isMuted()) ? 0 : mp.getVolume() / 100;
      } else if (vid) {
        vol = vid.muted ? 0 : vid.volume;
      }
      return {
        volume: vol,
        position: vid && isFinite(vid.currentTime) ? vid.currentTime : 0,
        duration: vid && isFinite(vid.duration) ? vid.duration : 0,
        isPlaying: vid ? !vid.paused : null
      };
    }

    if (app === 'apple') {
      const mk = window.MusicKit && window.MusicKit.getInstance ? window.MusicKit.getInstance() : null;
      if (mk) {
        const item = mk.nowPlayingItem;
        const sm = typeof mk.shuffleMode === 'number' ? mk.shuffleMode : (mk.player?.shuffleMode || 0);
        const rm = typeof mk.repeatMode === 'number' ? mk.repeatMode : (mk.player?.repeatMode || 0);
        return {
          title: item?.title || item?.attributes?.name || '',
          artist: item?.artistName || item?.attributes?.artistName || '',
          volume: typeof mk.volume === 'number' ? mk.volume : 1,
          position: mk.currentPlaybackTime || 0,
          duration: mk.currentPlaybackDuration || 0,
          isPlaying: !!mk.isPlaying,
          shuffle: sm ? 'on' : 'off',
          repeat: rm === 1 ? 'one' : (rm === 2 ? 'all' : 'off')
        };
      }
      const el = [...mediaElements][0];
      return {
        volume: el ? (el.muted ? 0 : el.volume) : 1,
        position: el && isFinite(el.currentTime) ? el.currentTime : 0,
        duration: el && isFinite(el.duration) ? el.duration : 0,
        isPlaying: el ? !el.paused : null
      };
    }

    if (app === 'spotify') {
      let vol = 1;
      const range = document.querySelector('[data-testid="volume-bar"] input[type="range"]');
      if (range && range.value !== '') {
        const min = parseFloat(range.min || '0');
        const max = parseFloat(range.max || '1');
        const val = parseFloat(range.value);
        if (max > min) vol = Math.max(0, Math.min(1, (val - min) / (max - min)));
      } else {
        const volBar = document.querySelector('[data-testid="volume-bar"] [data-testid="progress-bar"]');
        if (volBar) {
          const styleVal = volBar.style.getPropertyValue('--progress-bar-transform');
          const m = styleVal && styleVal.match(/([\d.]+)%/);
          if (m) vol = Math.max(0, Math.min(1, parseFloat(m[1]) / 100));
        } else {
          const el = [...mediaElements][0];
          if (el) vol = el.muted ? 0 : el.volume;
        }
      }
      return { volume: vol };
    }

    return {};
  }

  window.addEventListener('message', ev => {
    if (ev.source !== window || !ev.data) return;
    if (ev.data.type === 'EMB_CMD') {
      handleCommand(ev.data.payload);
      setTimeout(() => {
        window.postMessage({ type: 'EMB_BRIDGE_STATE', payload: getBridgeState() }, '*');
      }, 60);
      setTimeout(() => {
        window.postMessage({ type: 'EMB_BRIDGE_STATE', payload: getBridgeState() }, '*');
      }, 180);
    } else if (ev.data.type === 'EMB_POLL_BRIDGE') {
      window.postMessage({ type: 'EMB_BRIDGE_STATE', payload: getBridgeState() }, '*');
    }
  });
})();