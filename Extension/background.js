const WS_URL = 'ws://127.0.0.1:48234/';
const URL_PATTERNS = [
  'https://open.spotify.com/*',
  'https://music.youtube.com/*',
  'https://music.apple.com/*'
];

let ws = null;
let reconnectTimer = null;
const appTabs = { spotify: null, ytmusic: null, apple: null };
const appStates = { spotify: null, ytmusic: null, apple: null };

function classifyUrl(url) {
  if (!url) return null;
  if (url.includes('open.spotify.com')) return 'spotify';
  if (url.includes('music.youtube.com')) return 'ytmusic';
  if (url.includes('music.apple.com')) return 'apple';
  return null;
}

function pullTabState(app, tab) {
  if (!tab || !tab.id) return;
  chrome.tabs.sendMessage(tab.id, { type: 'EMB_GET_STATE' }, (resp) => {
    if (chrome.runtime.lastError) {
      injectIntoTab(tab.id);
      return;
    }
    if (resp && resp.app) {
      appStates[resp.app] = resp;
      sendAggregate();
    }
  });
}

async function injectIntoTab(tabId) {
  try {
    await chrome.scripting.executeScript({
      target: { tabId },
      files: ['page_bridge.js'],
      world: 'MAIN'
    });
    await chrome.scripting.executeScript({
      target: { tabId },
      files: ['content.js']
    });
  } catch (_) {}
}

async function refreshTabs(pullStates = false) {
  const tabs = await chrome.tabs.query({ url: URL_PATTERNS });

  const found = { spotify: null, ytmusic: null, apple: null };
  for (const t of tabs) {
    const app = classifyUrl(t.url);
    if (app && !found[app]) found[app] = t;
  }

  for (const app of ['spotify', 'ytmusic', 'apple']) {
    appTabs[app] = found[app];
    if (!found[app]) {
      appStates[app] = null;
    } else {
      if (!appStates[app]) {
        appStates[app] = {
          app,
          open: true,
          title: app === 'spotify' ? 'Spotify' : app === 'ytmusic' ? 'YouTube Music' : 'Apple Music',
          artist: 'Open in PWA',
          isPlaying: false,
          shuffle: 'off',
          repeat: 'off',
          position: 0,
          duration: 0,
          volume: 1
        };
      }
      if (pullStates) pullTabState(app, found[app]);
    }
  }
  sendAggregate();
}

function sendAggregate() {
  if (!ws || ws.readyState !== WebSocket.OPEN) return;
  ws.send(JSON.stringify({
    type: 'state',
    apps: {
      spotify: appStates.spotify,
      ytmusic: appStates.ytmusic,
      apple: appStates.apple
    }
  }));
}

function connectWs() {
  if (ws && (ws.readyState === WebSocket.OPEN || ws.readyState === WebSocket.CONNECTING)) return;
  try {
    ws = new WebSocket(WS_URL);
    ws.onopen = () => {
      refreshTabs(true);
    };
    ws.onmessage = async (ev) => {
      try {
        const msg = JSON.parse(ev.data);
        if (msg.type === 'command' && msg.app) {
          const tab = appTabs[msg.app];
          if (!tab) return;

          if (msg.action === 'focus') {
            await chrome.windows.update(tab.windowId, { focused: true });
            await chrome.tabs.update(tab.id, { active: true });
          } else {
            chrome.tabs.sendMessage(tab.id, { type: 'EMB_COMMAND', command: msg }, () => {
              if (chrome.runtime.lastError) {
                injectIntoTab(tab.id);
                return;
              }
              setTimeout(() => pullTabState(msg.app, tab), 180);
            });
          }
        }
      } catch (_) {}
    };
    ws.onclose = () => {
      ws = null;
      scheduleReconnect();
    };
    ws.onerror = () => {
      try { ws.close(); } catch (_) {}
    };
  } catch (_) {
    scheduleReconnect();
  }
}

function scheduleReconnect() {
  if (reconnectTimer) clearTimeout(reconnectTimer);
  reconnectTimer = setTimeout(connectWs, 2000);
}

chrome.runtime.onMessage.addListener((msg, sender) => {
  if (msg && msg.type === 'EMB_STATE' && msg.state && msg.state.app) {
    const app = msg.state.app;
    if (sender.tab) appTabs[app] = sender.tab;
    appStates[app] = msg.state;
    connectWs();
    sendAggregate();
  }
});

chrome.runtime.onInstalled.addListener(() => {
  refreshTabs(true);
});

chrome.tabs.onUpdated.addListener((_id, info, tab) => {
  if ((info.status === 'complete' || info.url) && classifyUrl(tab.url)) {
    refreshTabs(true);
  }
});

chrome.tabs.onRemoved.addListener(() => {
  refreshTabs(false);
});

setInterval(() => {
  connectWs();
  if (ws && ws.readyState === WebSocket.OPEN) {
    ws.send(JSON.stringify({ type: 'ping' }));
    refreshTabs(true);
  }
}, 5000);

connectWs();
refreshTabs(true);