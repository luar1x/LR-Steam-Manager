// Game Time Manager: show one or more games as "playing" on Steam and add playtime.
import {
  $, $$, esc, I, api, store, subscribe, gameById, activeSim, isLive, simsOf, fmtMin, fmtClock, intOr,
  frame, setTabCount, setBackLabel, cardHead, empty, cover, Library, durationInput, confirmBox, toast, loadSims, loadGames,
  STATUS_LABEL, runActions, bindRunActions, morph,
} from './core.js';

const MAX_PARALLEL = 32; // Steam's limit for games running at the same time

const load = (k, d) => { try { return Object.assign(d, JSON.parse(localStorage.getItem(k) || 'null') || {}); } catch (e) { return d; } };
const S = {
  sel: new Set(load('lr.time.sel', { ids: [] }).ids || []),
  cfg: load('lr.time.cfg', { mode: 'add', h: '', m: '', perGame: false, per: {} }),
  view: 'grid', // grid | config (only meaningful when something is selected)
};
const save = () => {
  try {
    localStorage.setItem('lr.time.sel', JSON.stringify({ ids: [...S.sel] }));
    localStorage.setItem('lr.time.cfg', JSON.stringify(S.cfg));
  } catch (e) { }
};

let root = null, unsub = null, tab = 'select', dur = null;

const conflict = appid => {
  const s = activeSim(appid);
  return s ? (s.kind === 'time' ? 'Zaten çalışıyor' : 'Manager Plan’da aktif') : null;
};

const lib = new Library('time', {
  multi: true,
  isSelected: appid => S.sel.has(appid),
  showChecks: () => S.sel.size > 0, // check boxes appear once the first game is picked
  flag: appid => { const c = conflict(appid); return c ? `<span class="badge running">${c}</span>` : ''; },
  onPick: appid => toggle(appid),
  sub: 'Süresini artırmak istediğin oyunları seç',
});

function toggle(appid) {
  if (S.sel.has(appid)) S.sel.delete(appid);
  else {
    if (conflict(appid)) { toast('Bu oyun için zaten çalışan bir işlem var.', 'err'); return; }
    S.sel.add(appid);
  }
  save();
  // picking only updates the selection; the settings page opens with "Devam et"
  if (!S.sel.size && S.view === 'config') { S.view = 'grid'; renderSelect(); return; }
  lib.refresh();
  if (S.view === 'config') renderPicks(); else renderGridBar();
}

/* ---------------- select tab ---------------- */
function renderSelect() {
  const body = $('[data-body]', root);
  setBackLabel(root, S.sel.size && S.view === 'config' ? 'Kütüphane' : 'Ana Menü');
  if (!S.sel.size || S.view === 'grid') {
    body.innerHTML = `<div data-lib></div><div class="actionbar" data-gridbar hidden></div>`;
    lib.mountGrid($('[data-lib]', body));
    renderGridBar();
    return;
  }
  body.innerHTML = `<div class="two-col"><aside></aside><div class="stack" data-main></div></div>`;
  lib.mountSide($('aside', body), { backLabel: 'Tüm oyunlar', count: () => `${S.sel.size} seçili`, onBack: () => { S.view = 'grid'; renderSelect(); } });
  const inner = $('[data-main]', body);
  inner.innerHTML = `
    <div class="panel">
      ${cardHead(I.clock, 'Oturum ayarları')}
      <div class="form-row">
        <div class="lbl"><span class="card-icon">${I.list}</span><div><b>Süre türü</b><span>Sürenin nasıl ekleneceğini seç.</span></div></div>
        <div>
          <div class="seg" data-mode>
            <button data-v="add">Süre ekle</button>
            <button data-v="total">Toplam süreye tamamla</button>
            <button data-v="unlimited">Süresiz</button>
          </div>
          <div class="note" data-modenote></div>
        </div>
      </div>
      <div class="form-row" data-durrow>
        <div class="lbl"><span class="card-icon">${I.hourglass}</span><div><b data-durlbl></b><span>Saat ve dakika olarak gir.</span></div></div>
        <div>
          <div class="field-line"><div data-dur></div>
            <label class="toggle-line" data-pergame><span class="switch"></span><span>Her oyun için ayrı süre</span></label>
          </div>
        </div>
      </div>
    </div>
    <div class="panel">
      ${cardHead(I.grid, 'Seçilen oyunlar', '<span data-count></span>', `<button class="btn sm" data-clear>${I.x}Seçimi temizle</button>`)}
      <div data-picks></div>
    </div>
    <div class="card info-card" data-multinote hidden>
      <span class="card-icon blue">${I.info}</span>
      <span>Süre tüm oyunlara aynı anda işler, ama Steam profilinde yalnızca en son başlatılan oyun görünür.</span>
    </div>
    <div class="actionbar">
      <div class="summary" data-summary></div>
      <button class="btn primary lg" data-start>${I.play}Başlat</button>
    </div>`;
  dur = durationInput($('[data-dur]', inner), { h: S.cfg.h, m: S.cfg.m, onChange: v => { S.cfg.h = v.h; S.cfg.m = v.m; save(); renderPicks(); } });
  inner.addEventListener('click', onConfigClick);
  inner.addEventListener('input', onPerInput);
  renderConfig();
}

function renderGridBar() {
  const bar = root && $('[data-gridbar]', root);
  if (!bar) return;
  bar.hidden = !S.sel.size;
  bar.innerHTML = `<div class="summary"><span>${I.check}<b>${S.sel.size}</b>oyun seçildi</span></div>
    <div class="acts"><button class="btn" data-gclear>Seçimi temizle</button>
    <button class="btn primary lg" data-gnext>Devam et${I.chevR}</button></div>`;
  bar.onclick = e => {
    if (e.target.closest('[data-gclear]')) { S.sel.clear(); save(); lib.refresh(); renderGridBar(); }
    if (e.target.closest('[data-gnext]')) { S.view = 'config'; renderSelect(); }
  };
}

function renderConfig() {
  const m = S.cfg.mode;
  $$('[data-mode] button', root).forEach(b => b.classList.toggle('active', b.dataset.v === m));
  $('[data-modenote]', root).innerHTML = {
    add: `${I.info}<span>Yazdığın süre, oyunun mevcut süresinin üzerine eklenir.</span>`,
    total: `${I.info}<span>Oyun, toplam süresi yazdığın değere ulaşınca durur.</span>`,
    unlimited: `${I.info}<span>Oyun, sen durdurana kadar çalışır.</span>`,
  }[m];
  $('[data-durrow]', root).hidden = m === 'unlimited';
  $('[data-durlbl]', root).textContent = m === 'total' ? 'Hedef toplam süre' : 'Eklenecek süre';
  $('[data-pergame] .switch', root).classList.toggle('on', S.cfg.perGame);
  $('[data-dur]', root).style.opacity = S.cfg.perGame ? .4 : 1;
  $$('[data-dur] input', root).forEach(i => { i.disabled = S.cfg.perGame; });
  renderPicks();
}

// Minutes to run for one game, or an error string.
function plan(g) {
  const c = conflict(g.appid);
  if (c) return { err: c };
  if (S.cfg.mode === 'unlimited') return { minutes: 0 };
  const src = S.cfg.perGame ? (S.cfg.per[g.appid] || { h: '', m: '' }) : S.cfg;
  const v = intOr(src.h) * 60 + intOr(src.m);
  if (v <= 0) return { err: 'Süre girilmedi' };
  if (S.cfg.mode === 'add') return { minutes: v };
  const left = v - (g.playtime || 0);
  return left > 0 ? { minutes: left } : { err: 'Hedef, mevcut süreden az' };
}

function renderPicks() {
  const el = root && $('[data-picks]', root);
  if (!el) return;
  const games = [...S.sel].map(id => gameById(id) || { appid: id, name: 'App ' + id, playtime: 0 });
  $('[data-count]', root).textContent = `${games.length} oyun`;
  $('[data-multinote]', root).hidden = games.length < 2;
  const showPer = S.cfg.perGame && S.cfg.mode !== 'unlimited';
  el.innerHTML = games.map(g => {
      const p = plan(g);
      const per = S.cfg.per[g.appid] || { h: '', m: '' };
      const res = p.err ? `<div class="res err">${esc(p.err)}</div>`
        : S.cfg.mode === 'unlimited' ? `<div class="res">${I.infinity} Durdurana kadar</div>`
          : `<div class="res">+${fmtMin(p.minutes)} → <b>${fmtMin((g.playtime || 0) + p.minutes)}</b></div>`;
      return `<div class="pick-row" data-appid="${g.appid}">
        ${cover(g.appid, g.name)}
        <div class="nm" title="${esc(g.name)}">${esc(g.name)}</div>
        <div class="cur"><span class="muted">Mevcut</span> ${fmtMin(g.playtime)}</div>
        <div>${showPer ? `<div class="dur sm" data-per><div class="spin" data-u="h"><input inputmode="numeric" maxlength="6" placeholder="0" value="${esc(per.h)}"><span class="unit">sa</span></div><div class="spin" data-u="m"><input inputmode="numeric" maxlength="2" placeholder="00" value="${esc(per.m)}"><span class="unit">dk</span></div></div>` : ''}</div>
        ${res}
        <button class="icon-btn sm" data-remove title="Listeden çıkar">${I.x}</button>
      </div>`;
    }).join('');
  renderSummary(games);
}

function renderSummary(games) {
  const ok = games.filter(g => !plan(g).err);
  const errs = games.length - ok.length;
  const running = store.sims.filter(s => s.kind === 'time' && s.status === 'running').length;
  const total = ok.reduce((a, g) => a + (plan(g).minutes || 0), 0);
  let err = '';
  if (!ok.length) err = S.cfg.mode !== 'unlimited' && !S.cfg.perGame && intOr(S.cfg.h) * 60 + intOr(S.cfg.m) <= 0 ? 'Süreyi gir.' : 'Başlatılabilecek oyun yok.';
  else if (running + ok.length > MAX_PARALLEL) err = `Steam aynı anda en fazla ${MAX_PARALLEL} oyunu çalıştırabilir.`;
  $('[data-summary]', root).innerHTML = `
    <span>${I.check}<b>${ok.length}</b>oyun başlatılacak</span>
    <span>${I.clock}${S.cfg.mode === 'unlimited' ? '<b>Süresiz</b>' : `<b>${fmtMin(total)}</b>toplam süre`}</span>
    ${errs && ok.length ? `<span class="warn">${I.alert}${errs} oyun atlanacak</span>` : ''}
    ${err ? `<div class="err">${I.alert}${esc(err)}</div>` : ''}`;
  const b = $('[data-start]', root);
  b.disabled = !!err;
  b.innerHTML = `${I.play}${ok.length > 1 ? ok.length + ' oyunu başlat' : 'Başlat'}`;
}

function onConfigClick(e) {
  const t = e.target;
  const mode = t.closest('[data-mode] button');
  if (mode) { S.cfg.mode = mode.dataset.v; save(); renderConfig(); return; }
  if (t.closest('[data-pergame]')) { S.cfg.perGame = !S.cfg.perGame; save(); renderConfig(); return; }
  if (t.closest('[data-clear]')) { S.sel.clear(); save(); S.view = 'grid'; renderSelect(); return; }
  const rm = t.closest('[data-remove]');
  if (rm) { toggle(+rm.closest('.pick-row').dataset.appid); return; }
  if (t.closest('[data-start]')) start();
}

function onPerInput(e) {
  const box = e.target.closest('[data-per]');
  if (!box) return;
  e.target.value = e.target.value.replace(/\D/g, '');
  const id = +box.closest('.pick-row').dataset.appid;
  S.cfg.per[id] = { h: $('[data-u=h] input', box).value, m: $('[data-u=m] input', box).value };
  save();
  // update only the result cell and summary to keep focus
  const g = gameById(id) || { appid: id, playtime: 0 };
  const p = plan(g);
  const row = box.closest('.pick-row');
  const res = row.querySelector('.res');
  res.className = 'res' + (p.err ? ' err' : '');
  res.innerHTML = p.err ? esc(p.err) : `+${fmtMin(p.minutes)} → <b>${fmtMin((g.playtime || 0) + p.minutes)}</b>`;
  renderSummary([...S.sel].map(x => gameById(x) || { appid: x, name: 'App ' + x, playtime: 0 }));
}

async function start() {
  const games = [...S.sel].map(id => gameById(id) || { appid: id, name: 'App ' + id, playtime: 0 });
  const jobs = games.map(g => ({ g, p: plan(g) })).filter(x => !x.p.err);
  if (!jobs.length) return;
  const what = S.cfg.mode === 'unlimited' ? 'sen durdurana kadar' : 'süre dolana kadar';
  const ok = await confirmBox(`${jobs.length} oyun başlatılsın mı?`, `Oyunlar ${what} Steam'de oynanıyor görünecek. Süre gerçek zamanlı işler.`, 'Başlat');
  if (!ok) return;
  let done = 0; const fails = [];
  for (const { g, p } of jobs) {
    try { await api('/sims', 'POST', { kind: 'time', appid: g.appid, name: g.name, duration: p.minutes }); done++; S.sel.delete(g.appid); }
    catch (e) { fails.push(`${g.name}: ${e.message}`); }
  }
  save();
  if (done) toast(`${done} oyun başlatıldı.`, 'ok');
  if (fails.length) toast(fails[0] + (fails.length > 1 ? ` (+${fails.length - 1})` : ''), 'err');
  await loadSims();
  S.view = 'grid';
  location.hash = '#/time/sessions';
}

/* ---------------- sessions tab ---------------- */
function renderSessions() {
  const body = $('[data-body]', root);
  if (!$('[data-sessions]', body)) {
    body.innerHTML = `<div class="panel">${cardHead(I.clock, 'Oturumlar', 'Çalışan ve biten oturumlar')}<div data-sessions></div></div>`;
    bindRunActions($('[data-sessions]', body));
  }
  const list = simsOf('time').sort((a, b) => (isLive(b) - isLive(a)) || b.createdAt - a.createdAt);
  const el = $('[data-sessions]', body);
  if (!list.length) {
    el.innerHTML = empty(I.clock, 'Henüz oturum yok', '', `<a class="btn primary" href="#/time">${I.plus}Oyun seç</a>`);
    return;
  }
  const running = list.filter(s => s.status === 'running').length;
  morph(el, (running > 1
    ? `<div class="banner info">${I.info}<span>Profilinde yalnızca en son başlatılan oyun görünür, ama süre çalışan tüm oyunlara işler.</span></div><div style="height:14px"></div>`
    : '') + list.map(s => {
    const total = s.startPlaytime + s.elapsed / 60;
    const prog = s.duration > 0
      ? `<div class="progress"><i style="width:${Math.min(100, s.elapsed / s.duration * 100)}%"></i></div>
         <div class="nums"><span><b>${fmtClock(s.elapsed)}</b> eklendi</span><span>${fmtClock(Math.max(0, s.duration - s.elapsed))} kaldı</span></div>`
      : `<div class="progress ${s.status === 'running' ? 'indet' : ''}"><i style="width:0"></i></div>
         <div class="nums"><span><b>${fmtClock(s.elapsed)}</b> eklendi</span><span>Süresiz</span></div>`;
    return `<div class="run-row" data-sim="${s.id}">
      ${cover(s.appid, s.name)}
      <div class="run-title"><b title="${esc(s.name)}">${esc(s.name)}</b><div class="badges"><span class="badge ${s.status}">${STATUS_LABEL[s.status] || s.status}</span>${s.status !== 'running' ? ''
        : s.steamSeen ? '' : `<span class="badge paused" title="Steam oyunu henüz algılamadı">Steam'e bağlanıyor…</span>`}</div></div>
      <div class="run-prog">${prog}
        <div class="sub">Steam'deki toplam ≈ <b>${fmtMin(total)}</b></div>
        ${s.note ? `<div class="warn">${I.alert}<span>${esc(s.note)}</span></div>` : ''}</div>
      ${runActions(s)}
    </div>`;
  }).join(''));
}

async function bulk(action) {
  const list = simsOf('time');
  if (action === 'clear') {
    for (const s of list.filter(x => !isLive(x))) { try { await api(`/sims/${s.id}/remove`, 'POST', {}); } catch (e) { } }
  } else {
    const targets = list.filter(s => action === 'pause' ? s.status === 'running' : isLive(s));
    if (!targets.length) return;
    if (action === 'stop' && !await confirmBox('Tüm oturumlar durdurulsun mu?', `${targets.length} oturum durdurulacak. Sonradan devam ettiremezsin.`, 'Tümünü durdur')) return;
    for (const s of targets) { try { await api(`/sims/${s.id}/${action}`, 'POST', {}); } catch (e) { } }
  }
  loadSims();
  loadGames(false);
}

/* ---------------- section ---------------- */
function renderFrame(el) {
  const live = simsOf('time').filter(isLive).length;
  frame(el, {
    icon: I.clock, title: 'Game Time Manager',
    sub: 'Seçtiğin oyunları Steam’de oynanıyor göster ve sürelerini artır.',
    back: () => {
      if (tab === 'select' && S.view === 'config' && S.sel.size) { S.view = 'grid'; renderSelect(); return null; }
      return '#/';
    },
    backLabel: 'Ana Menü',
    tabs: [
      { href: '#/time', label: 'Oyun seç', active: tab === 'select' },
      { href: '#/time/sessions', label: 'Oturumlar', n: live || null, active: tab === 'sessions' },
    ],
    right: tab === 'sessions' ? `<button class="btn" data-bulk="clear">${I.trash}Bitenleri temizle</button><button class="btn" data-bulk="pause">${I.pause}Tümünü duraklat</button><button class="btn danger" data-bulk="stop">${I.stop}Tümünü durdur</button>` : '',
  });
  $('[data-actions]', el).addEventListener('click', e => { const b = e.target.closest('[data-bulk]'); if (b) bulk(b.dataset.bulk); });
}

export default {
  mount(el, params) {
    tab = params[0] === 'sessions' ? 'sessions' : 'select';
    root = el;
    renderFrame(el);
    if (tab === 'sessions') renderSessions(); else { S.view = 'grid'; renderSelect(); }
    let lastLive = simsOf('time').filter(isLive).length;
    unsub = subscribe(what => {
      if (what === 'sims') {
        const n = simsOf('time').filter(isLive).length;
        if (n !== lastLive) { lastLive = n; setTabCount(el, 1, n); }
        if (tab === 'sessions') renderSessions();
        else if (lib.liveChanged()) { lib.refresh(); if (S.view === 'config') renderPicks(); }
      }
      if (what === 'games') { lib.refresh(); if (tab === 'select' && S.view === 'config') renderPicks(); }
    });
  },
  unmount() { if (unsub) unsub(); unsub = null; root = null; dur = null; },
};
