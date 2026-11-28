// Achievement Manager: pick a game, view its achievements, unlock or re-lock them instantly.
import {
  $, $$, esc, I, api, store, subscribe, gameById, fmtMin, fmtDate, norm, frame, gameHeader,
  Library, loadAch, dropAchCache, achBody, achSkeleton, confirmBox, toast, empty, cardHead, nextFrame,
} from './core.js';

const S = { appid: null, data: null, loading: false, syncing: false, err: '', q: '', filter: 'all', sel: new Set() };
let root = null, unsub = null;

const lib = new Library('achievements', {
  onPick: appid => { location.hash = '#/achievements/' + appid; },
  activeId: () => S.appid,
  sub: 'Başarımlarını görmek istediğin oyunu seç',
});

const game = () => gameById(S.appid) || { appid: S.appid, name: 'App ' + S.appid, playtime: 0, achievements: -1 };

function mountGrid(body) {
  body.innerHTML = `<div></div>`;
  lib.mountGrid(body.firstElementChild);
}

function mountDetail(body) {
  body.innerHTML = `<div class="two-col"><aside></aside><div class="stack" data-main></div></div>`;
  lib.mountSide($('aside', body), { onBack: () => { location.hash = '#/achievements'; } });
  const inner = $('[data-main]', body);
  inner.innerHTML = `<div data-head></div>
    <div class="panel">
      ${cardHead(I.trophy, 'Başarımlar', 'Toplu işlem için satırları seç')}
      <div class="ach-toolbar">
        <span class="check" data-all title="Tümünü seç"></span>
        <label class="search">${I.search}<input type="search" data-aq placeholder="Başarım ara…"></label>
        <div class="chips" data-af>${[['all', 'Tümü'], ['locked', 'Kilitli'], ['done', 'Açık']].map(([k, l]) => `<button class="chip" data-v="${k}">${l}</button>`).join('')}</div>
        <span class="grow"></span>
        <span class="sync" data-sync hidden><span class="spinner"></span>Steam'den güncelleniyor…</span>
        <span class="muted" data-selinfo></span>
        <button class="btn" data-bulk="lock">${I.lock}Kilitle</button>
        <button class="btn primary" data-bulk="unlock">${I.unlock}Aç</button>
      </div>
      <div data-achlist></div>
    </div>`;
  $('[data-aq]', inner).value = S.q;
  bindDetail(inner);
  renderHead();
  renderList();
}

function renderHead() {
  const el = root && $('[data-head]', root);
  if (!el) return;
  const g = game();
  const a = S.data && S.data.achievements || [];
  const done = a.filter(x => x.achieved === true).length;
  const total = a.length || (g.achievements > 0 ? g.achievements : 0);
  el.innerHTML = gameHeader(g,
    `<span>${I.trophy}Başarımlar <b>${S.data && S.data.live ? `${done} / ${total}` : (total || '—')}</b></span>
     ${S.data && S.data.live && total ? `<span>Tamamlanma <b>%${Math.round(done / total * 100)}</b></span>` : ''}
     <span>${I.clock}Oynama süresi <b>${fmtMin(g.playtime)}</b></span>
     <span>AppID <b>${g.appid}</b></span>`,
    `<button class="btn sm" data-reload title="Steam'den yenile">${I.refresh}Yenile</button>`);
}

function visible() {
  const q = norm(S.q.trim());
  return (S.data && S.data.achievements || []).filter(a => {
    if (q && !norm(a.name).includes(q) && !norm(a.desc).includes(q) && !norm(a.id).includes(q)) return false;
    if (S.filter === 'locked') return a.achieved !== true;
    if (S.filter === 'done') return a.achieved === true;
    return true;
  });
}

function renderList() {
  const el = root && $('[data-achlist]', root);
  if (!el) return;
  $$('[data-af] .chip', root).forEach(c => c.classList.toggle('active', c.dataset.v === S.filter));
  $('[data-sync]', root).hidden = !S.syncing || S.loading;
  if (S.loading) { el.innerHTML = achSkeleton(); updateBulk(); return; }
  if (S.err && !S.data) {
    el.innerHTML = `<div class="banner err">${I.alert}<span>${esc(S.err)}</span><button class="btn sm" data-reload>Tekrar dene</button></div><div style="height:12px"></div>`;
    updateBulk(); return;
  }
  const d = S.data;
  if (!d) { el.innerHTML = ''; return; }
  let banner = '';
  if (!d.live && d.error) banner = `<div class="banner warn">${I.alert}<span>Steam'den güncel bilgi alınamadı: ${esc(d.error).replace(/[\s.…]+$/, '')}.${d.achievements.length ? ' Gösterilen durumlar güncel olmayabilir.' : ''}</span><button class="btn sm" data-reload>Tekrar dene</button></div>`;
  if (!d.achievements.length) {
    el.innerHTML = banner + empty(I.trophy, 'Bu oyunda başarım yok');
    updateBulk(); return;
  }
  const list = visible();
  el.innerHTML = banner +
    `<div class="ach-head"><span></span><span></span><span>Başarım</span><span class="h-state" style="text-align:right">Durum</span><span></span></div>` +
    (list.map(a => {
      const picked = S.sel.has(a.id);
      const state = a.achieved === true
        ? `<div class="ach-state"><b>${I.check}Açık</b><small>${esc(fmtDate(a.unlockTime))}</small></div>`
        : a.achieved === false ? `<div class="ach-state locked"><b>${I.lock}Kilitli</b></div>`
          : `<div class="ach-state locked"><b>${S.syncing ? 'Kontrol ediliyor…' : 'Bilinmiyor'}</b></div>`;
      const act = a.achieved === true
        ? `<button class="icon-btn sm" data-one="lock" title="Kilitle">${I.lock}</button>`
        : `<button class="icon-btn sm" data-one="unlock" title="Aç">${I.unlock}</button>`;
      return `<div class="ach-row ${picked ? 'picked' : ''}" data-id="${esc(a.id)}">
        <span class="check ${picked ? 'on' : ''}">${I.check}</span>${achBody(a)}${state}${act}</div>`;
    }).join('') || empty(I.search, 'Bu filtrede başarım yok'));
  updateBulk();
}

function updateBulk() {
  if (!root) return;
  const all = S.data && S.data.achievements || [];
  const byId = new Map(all.map(a => [a.id, a]));
  const sel = [...S.sel].map(id => byId.get(id)).filter(Boolean);
  const toUnlock = sel.filter(a => a.achieved !== true).length;
  const toLock = sel.filter(a => a.achieved === true).length;
  $('[data-selinfo]', root).textContent = sel.length ? `${sel.length} seçili` : '';
  const bu = $('[data-bulk=unlock]', root), bl = $('[data-bulk=lock]', root);
  bu.disabled = !toUnlock || S.loading; bu.innerHTML = `${I.unlock}Aç${toUnlock ? ` (${toUnlock})` : ''}`;
  bl.disabled = !toLock || S.loading; bl.innerHTML = `${I.lock}Kilitle${toLock ? ` (${toLock})` : ''}`;
  const vis = visible();
  const n = vis.filter(a => S.sel.has(a.id)).length;
  const c = $('[data-all]', root);
  c.className = 'check' + (n && n === vis.length ? ' on' : n ? ' mixed' : '');
  c.innerHTML = I.check;
}

// Shows the local list instantly, then refreshes it with the live state from Steam.
async function load(force) {
  const appid = S.appid;
  S.loading = !S.data; S.syncing = true; S.err = '';
  renderList();
  try {
    await loadAch(appid, force, (d, syncing) => {
      if (appid !== S.appid) return;
      S.data = d; S.loading = false; S.syncing = syncing;
      const ids = new Set(d.achievements.map(a => a.id));
      S.sel.forEach(id => { if (!ids.has(id)) S.sel.delete(id); });
      renderHead(); renderList();
    });
  } catch (e) {
    if (appid !== S.appid) return;
    if (S.data) S.data = Object.assign({}, S.data, { live: false, error: e.message });
    else S.err = e.message;
  }
  S.loading = false; S.syncing = false;
  renderHead(); renderList();
}

async function setState(ids, verb) {
  const all = S.data.achievements;
  const items = ids.map(id => all.find(a => a.id === id)).filter(Boolean);
  if (!items.length) return;
  const one = items.length === 1;
  const name = one ? `“${items[0].name || items[0].id}”` : `${items.length} başarım`;
  const ok = await confirmBox(
    verb === 'unlock' ? (one ? 'Başarım açılsın mı?' : 'Başarımlar açılsın mı?') : (one ? 'Başarım kilitlensin mi?' : 'Başarımlar kilitlensin mi?'),
    verb === 'unlock'
      ? `${name} hesabına eklenecek. Kazanma tarihi şu an olarak görünür.`
      : `${name} tekrar kilitlenecek.`,
    verb === 'unlock' ? 'Aç' : 'Kilitle');
  if (!ok) return;
  S.loading = true; renderList();
  try {
    const r = await api(`/games/${S.appid}/achievements/${verb}`, 'POST', { ids: items.map(a => a.id) });
    const res = r.results || [];
    const good = res.filter(x => x.ok).length, bad = res.length - good;
    if (good) toast(verb === 'unlock' ? `${good} başarım açıldı` : `${good} başarım kilitlendi`, 'ok', one ? items[0].icon : null);
    if (bad) toast(`${bad} başarım işlenemedi: ${(res.find(x => !x.ok) || {}).error || 'bilinmeyen hata'}`, 'err');
    S.sel.clear();
  } catch (e) { toast(e.message, 'err'); }
  dropAchCache(S.appid);
  load(true);
}

function bindDetail(inner) {
  inner.addEventListener('input', e => {
    if (e.target.matches('[data-aq]')) { S.q = e.target.value; nextFrame(renderList); }
  });
  inner.addEventListener('click', e => {
    const t = e.target;
    if (t.closest('[data-reload]')) { dropAchCache(S.appid); load(true); return; }
    const chip = t.closest('[data-af] .chip');
    if (chip) { S.filter = chip.dataset.v; renderList(); return; }
    if (t.closest('[data-all]')) {
      const vis = visible();
      const allOn = vis.length && vis.every(a => S.sel.has(a.id));
      vis.forEach(a => allOn ? S.sel.delete(a.id) : S.sel.add(a.id));
      renderList(); return;
    }
    const bulk = t.closest('[data-bulk]');
    if (bulk) {
      const want = bulk.dataset.bulk === 'unlock';
      const ids = S.data.achievements.filter(a => S.sel.has(a.id) && (a.achieved === true) !== want).map(a => a.id);
      setState(ids, bulk.dataset.bulk); return;
    }
    const row = t.closest('.ach-row');
    if (!row) return;
    const one = t.closest('[data-one]');
    if (one) { setState([row.dataset.id], one.dataset.one); return; }
    const id = row.dataset.id;
    S.sel.has(id) ? S.sel.delete(id) : S.sel.add(id);
    row.classList.toggle('picked', S.sel.has(id));
    $('.check', row).classList.toggle('on', S.sel.has(id));
    updateBulk();
  });
}

export default {
  mount(el, params) {
    const appid = params[0] ? parseInt(params[0], 10) : null;
    const body = frame(el, {
      icon: I.trophy, title: 'Achievement Manager', sub: 'Başarımları tek tek veya toplu olarak aç ya da kilitle.',
      back: appid ? '#/achievements' : '#/', backLabel: appid ? 'Kütüphane' : 'Ana Menü',
    });
    root = body;
    if (!appid) {
      S.appid = null;
      mountGrid(body);
    } else {
      if (appid !== S.appid) { S.appid = appid; S.data = null; S.sel.clear(); S.q = ''; S.filter = 'all'; }
      mountDetail(body);
      load(false);
    }
    unsub = subscribe(what => {
      if (what !== 'games') return;
      lib.refresh();
      if (S.appid) renderHead();
    });
  },
  unmount() { if (unsub) unsub(); unsub = null; root = null; },
};
