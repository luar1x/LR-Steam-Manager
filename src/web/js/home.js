// Main menu: the three sections plus a summary of everything currently running.
import { $, esc, I, store, subscribe, isLive, fmtClock, cover, STATUS_LABEL, cardHead, empty, morph } from './core.js';
import { openSettings } from './settings.js';

let unsub = null;

const MODULES = [
  {
    href: '#/achievements', icon: I.trophy, title: 'Achievement Manager', tr: 'Başarım Yönetimi',
    text: 'Oyunlarının başarımlarını tek tek veya toplu olarak aç ya da kilitle.',
    live: () => '',
  },
  {
    href: '#/time', icon: I.clock, title: 'Game Time Manager', tr: 'Oyun Süresi Yönetimi',
    text: 'Seçtiğin oyunları Steam\'de oynanıyor göster ve sürelerini artır.',
    live: () => { const n = store.sims.filter(s => s.kind === 'time' && s.status === 'running').length; return n ? `<span class="badge running">${n} oyun çalışıyor</span>` : ''; },
  },
  {
    href: '#/plan', icon: I.plan, title: 'Manager Plan', tr: 'Planlı Yönetim',
    text: 'Bir süre belirle ve her başarımın ne zaman açılacağını planla.',
    live: () => { const n = store.sims.filter(s => s.kind === 'plan' && s.status === 'running').length; return n ? `<span class="badge running">${n} plan çalışıyor</span>` : ''; },
  },
];

function render(el) {
  el.innerHTML = `<div class="page">
    <div class="pagehead">
      <div class="ph-main brand"><h1 class="ph-title"><span class="ph-icon logo"><img src="/img/logo.png" alt=""></span>LR Steam Manager</h1>
        <div class="ph-sub">Steam başarımlarını ve oynama sürelerini tek yerden yönet.</div></div>
      <div class="ph-actions home-actions">
        <button class="icon-btn home-settings" data-settings title="Ayarlar" aria-label="Ayarlar"><svg viewBox="0 0 24 24"><circle cx="12" cy="12" r="3"/><path d="M19.4 15a1.7 1.7 0 0 0 .3 1.8l.1.1a2 2 0 1 1-2.8 2.8l-.1-.1a1.7 1.7 0 0 0-1.8-.3 1.7 1.7 0 0 0-1 1.5V21a2 2 0 1 1-4 0v-.1a1.7 1.7 0 0 0-1.1-1.5 1.7 1.7 0 0 0-1.8.3l-.1.1a2 2 0 1 1-2.8-2.8l.1-.1a1.7 1.7 0 0 0 .3-1.8 1.7 1.7 0 0 0-1.5-1H3a2 2 0 1 1 0-4h.1a1.7 1.7 0 0 0 1.5-1.1 1.7 1.7 0 0 0-.3-1.8l-.1-.1a2 2 0 1 1 2.8-2.8l.1.1a1.7 1.7 0 0 0 1.8.3H9a1.7 1.7 0 0 0 1-1.5V3a2 2 0 1 1 4 0v.1a1.7 1.7 0 0 0 1 1.5 1.7 1.7 0 0 0 1.8-.3l.1-.1a2 2 0 1 1 2.8 2.8l-.1.1a1.7 1.7 0 0 0-.3 1.8V9a1.7 1.7 0 0 0 1.5 1H21a2 2 0 1 1 0 4h-.1a1.7 1.7 0 0 0-1.5 1Z"/></svg></button>
        <div class="acct" data-acct></div>
      </div>
    </div>
    <div class="modules">
      ${MODULES.map((m, i) => `<a class="module" href="${m.href}">
        <div class="card-head"><span class="card-icon">${m.icon}</span><span class="card-titles"><span class="card-title">${m.title}</span><span class="card-sub">${m.tr}</span></span><span class="go">${I.chevR}</span></div>
        <p>${m.text}</p>
        <div class="live" data-live="${i}"></div>
      </a>`).join('')}
    </div>
    <div class="panel">
      ${cardHead(I.hourglass, 'Aktif işlemler', 'Şu an çalışan oturumlar ve planlar')}
      <div data-active></div>
    </div>
  </div>`;
  $('[data-settings]', el).addEventListener('click', openSettings);
  update(el);
}

function update(el) {
  const acct = $('[data-acct]', el);
  if (!acct) return;
  const st = store.status;
  const html = st && st.persona
    ? `<img src="/steam/avatar" alt="" onerror="this.style.visibility='hidden'"><div><b>${esc(st.persona)}</b><span><i class="dot ${st.steamRunning ? '' : 'off'}"></i>${st.steamRunning ? 'Steam açık' : 'Steam kapalı'}</span></div>`
    : `<span class="ph"></span><div><b>Steam hesabı bulunamadı</b><span><i class="dot off"></i>Steam'i açıp giriş yap</span></div>`;
  if (acct.innerHTML !== html) acct.innerHTML = html;
  MODULES.forEach((m, i) => { const x = $(`[data-live="${i}"]`, el), h = m.live(); if (x) { if (x.innerHTML !== h) x.innerHTML = h; x.hidden = !h; } });

  const live = store.sims.filter(isLive);
  morph($('[data-active]', el), live.length
    ? live.map(s => `<a class="run-row" data-key="${s.id}" href="${s.kind === 'time' ? '#/time/sessions' : '#/plan/list'}">
        ${cover(s.appid, s.name)}
        <div class="run-title"><b>${esc(s.name)}</b><div class="badges"><span class="badge ${s.status}">${STATUS_LABEL[s.status]}</span><span class="badge">${s.kind === 'time' ? 'Game Time Manager' : 'Manager Plan'}</span></div></div>
        <div class="run-prog">${s.duration > 0
          ? `<div class="progress"><i style="width:${Math.min(100, s.elapsed / s.duration * 100)}%"></i></div><div class="nums"><span><b>${fmtClock(s.elapsed)}</b></span><span>${fmtClock(s.duration)}</span></div>`
          : `<div class="progress indet"><i></i></div><div class="nums"><span><b>${fmtClock(s.elapsed)}</b></span><span>Süresiz</span></div>`}</div>
        <span class="muted">${I.chevR}</span>
      </a>`).join('')
    : empty(I.hourglass, 'Şu an çalışan bir işlem yok'));
}

export default {
  mount(el) {
    render(el);
    unsub = subscribe(() => update(el));
  },
  unmount() { if (unsub) unsub(); unsub = null; },
};
