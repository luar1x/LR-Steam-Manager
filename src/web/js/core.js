// Shared building blocks for every section: helpers, API, store, library views, duration input, dialogs.

/* ---------------- helpers ---------------- */
export const $ = (s, r = document) => r.querySelector(s);
export const $$ = (s, r = document) => Array.from(r.querySelectorAll(s));
export const esc = s => String(s == null ? '' : s).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
export const pad = n => String(n).padStart(2, '0');
export const norm = s => String(s || '').toLocaleLowerCase('tr');
export const intOr = (v, d = 0) => { const n = parseInt(v, 10); return isNaN(n) ? d : n; };

export function fmtMin(m) {
  m = Math.max(0, Math.round(m || 0));
  const h = Math.floor(m / 60), mm = m % 60;
  if (!h) return mm + ' dk';
  return mm ? `${h.toLocaleString('tr-TR')} sa ${pad(mm)} dk` : `${h.toLocaleString('tr-TR')} sa`;
}
export function fmtClock(sec) {
  sec = Math.max(0, Math.floor(sec || 0));
  const h = Math.floor(sec / 3600), m = Math.floor((sec % 3600) / 60), s = sec % 60;
  return `${h}:${pad(m)}:${pad(s)}`;
}
export const fmtDate = unix => unix ? new Date(unix * 1000).toLocaleString('tr-TR', { day: '2-digit', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit' }) : '';
export const fmtTime = unix => new Date(unix * 1000).toLocaleTimeString('tr-TR', { hour: '2-digit', minute: '2-digit' });
export function ago(unix) {
  if (!unix) return 'hiç oynanmadı';
  const d = Date.now() / 1000 - unix;
  if (d < 3600) return 'az önce';
  if (d < 86400) return Math.floor(d / 3600) + ' saat önce';
  if (d < 86400 * 30) return Math.floor(d / 86400) + ' gün önce';
  return new Date(unix * 1000).toLocaleDateString('tr-TR', { day: '2-digit', month: 'short', year: 'numeric' });
}

/* ---------------- icons ---------------- */
const svg = p => `<svg viewBox="0 0 24 24">${p}</svg>`;
export const I = {
  clock: svg('<circle cx="12" cy="12" r="9"/><path d="M12 7v5l3 2"/>'),
  trophy: svg('<path d="M8 21h8M12 17v4M7 4h10v5a5 5 0 0 1-10 0V4Z"/><path d="M17 5h3v2a3 3 0 0 1-3 3M7 5H4v2a3 3 0 0 0 3 3"/>'),
  plan: svg('<rect x="3" y="5" width="18" height="16" rx="2"/><path d="M3 10h18M8 3v4M16 3v4M8 14h3M8 17h6"/>'),
  check: svg('<path d="m5 12 5 5 9-10"/>'),
  lock: svg('<rect x="5" y="11" width="14" height="10" rx="2"/><path d="M8 11V7a4 4 0 0 1 8 0v4"/>'),
  unlock: svg('<rect x="5" y="11" width="14" height="10" rx="2"/><path d="M8 11V7a4 4 0 0 1 7.6-1.8"/>'),
  play: svg('<path d="M7 5v14l12-7z" fill="currentColor" stroke="none"/>'),
  pause: svg('<path d="M8 5v14M16 5v14"/>'),
  stop: svg('<rect x="6" y="6" width="12" height="12" rx="1.5"/>'),
  trash: svg('<path d="M4 7h16M10 11v6M14 11v6M6 7l1 13h10l1-13M9 7V4h6v3"/>'),
  eye: svg('<path d="M2 12s3.5-7 10-7 10 7 10 7-3.5 7-10 7S2 12 2 12Z"/><circle cx="12" cy="12" r="3"/>'),
  eyeOff: svg('<path d="M3 3l18 18M10.6 5.1A10 10 0 0 1 12 5c6.5 0 10 7 10 7a17 17 0 0 1-3.2 4.1M6.6 6.6A17 17 0 0 0 2 12s3.5 7 10 7a9.7 9.7 0 0 0 5.4-1.6"/><path d="M9.9 9.9a3 3 0 0 0 4.2 4.2"/>'),
  x: svg('<path d="M6 6l12 12M18 6 6 18"/>'),
  alert: svg('<path d="M12 9v4M12 17h.01"/><path d="M10.3 3.9 1.8 18a2 2 0 0 0 1.7 3h17a2 2 0 0 0 1.7-3L13.7 3.9a2 2 0 0 0-3.4 0Z"/>'),
  info: svg('<circle cx="12" cy="12" r="9"/><path d="M12 16v-4M12 8h.01"/>'),
  chevR: svg('<path d="m9 6 6 6-6 6"/>'),
  chevL: svg('<path d="m15 6-6 6 6 6"/>'),
  chevD: svg('<path d="m6 9 6 6 6-6"/>'),
  up: svg('<path d="m6 15 6-6 6 6"/>'),
  down: svg('<path d="m6 9 6 6 6-6"/>'),
  calendar: svg('<rect x="3" y="5" width="18" height="16" rx="2"/><path d="M3 10h18M8 3v4M16 3v4"/>'),
  list: svg('<path d="M8 6h13M8 12h13M8 18h13M3 6h.01M3 12h.01M3 18h.01"/>'),
  spark: svg('<path d="M12 3v4M12 17v4M3 12h4M17 12h4M5.6 5.6l2.8 2.8M15.6 15.6l2.8 2.8M5.6 18.4l2.8-2.8M15.6 8.4l2.8-2.8"/>'),
  search: svg('<circle cx="11" cy="11" r="7"/><path d="m20 20-3.5-3.5"/>'),
  hourglass: svg('<path d="M6 2h12M6 22h12M7 2v4a5 5 0 0 0 10 0V2M7 22v-4a5 5 0 0 1 10 0v4"/>'),
  refresh: svg('<path d="M21 12a9 9 0 1 1-2.6-6.4M21 4v5h-5"/>'),
  grid: svg('<rect x="3" y="3" width="7" height="7" rx="1"/><rect x="14" y="3" width="7" height="7" rx="1"/><rect x="3" y="14" width="7" height="7" rx="1"/><rect x="14" y="14" width="7" height="7" rx="1"/>'),
  infinity: svg('<path d="M18.2 8.2a5 5 0 1 1 0 7.6L12 12l-6.2-3.8a5 5 0 1 0 0 7.6L12 12"/>'),
  plus: svg('<path d="M12 5v14M5 12h14"/>'),
  download: svg('<path d="M12 4v11M7 10l5 5 5-5M5 20h14"/>'),
  upload: svg('<path d="M12 16V5M7 10l5-5 5 5M5 20h14"/>'),
};

/* ---------------- API ---------------- */
export async function api(path, method = 'GET', body) {
  const r = await fetch('/api' + path, {
    method,
    headers: { 'X-LR': '1', 'Content-Type': 'application/json' },
    body: body ? JSON.stringify(body) : undefined,
  });
  let j = {};
  try { j = await r.json(); } catch (e) { /* empty body */ }
  if (!r.ok) throw new Error((j && j.error) || ('HTTP ' + r.status));
  return j;
}

// Same as api() but returns the raw text, so an unchanged answer can be recognised without parsing it.
async function apiText(path) {
  const r = await fetch('/api' + path, { headers: { 'X-LR': '1' } });
  const t = await r.text();
  if (!r.ok) { let j = {}; try { j = JSON.parse(t); } catch (e) { } throw new Error((j && j.error) || ('HTTP ' + r.status)); }
  return t;
}

/* ---------------- store (polled, shared by all sections) ---------------- */
export const store = { status: null, games: [], gamesLoaded: false, sims: [] };
const listeners = new Set();
export const subscribe = fn => { listeners.add(fn); return () => listeners.delete(fn); };
const emit = what => listeners.forEach(fn => { try { fn(what); } catch (e) { console.error(e); } });

// Last raw answers: when nothing changed, the pages are not redrawn.
const last = { status: undefined, games: undefined, sims: undefined };
let simsBusy = false;

export async function loadStatus() {
  let t = null;
  try { t = await apiText('/status'); } catch (e) { }
  if (t === last.status) return;
  last.status = t;
  store.status = t === null ? null : JSON.parse(t);
  emit('status');
}
export async function loadGames(refresh) {
  try {
    const t = await apiText('/games' + (refresh ? '?refresh=1' : ''));
    if (t === last.games && store.gamesLoaded) return;
    last.games = t;
    store.games = JSON.parse(t);
    store.gamesLoaded = true;
  } catch (e) { toast('Oyun listesi alınamadı: ' + e.message, 'err'); }
  emit('games');
}
export async function loadSims() {
  if (simsBusy) return;
  simsBusy = true;
  try {
    const t = await apiText('/sims');
    if (t === last.sims) return;
    last.sims = t;
    store.sims = JSON.parse(t);
  } catch (e) { return; } finally { simsBusy = false; }
  emit('sims');
}
export function startPolling() {
  loadStatus(); loadGames(false); loadSims();
  let tick = 0;
  setInterval(() => {
    if (document.hidden) return; // window hidden in the tray or minimised: nothing to show
    tick++;
    // every second while something runs (its time moves), otherwise every 4 seconds
    if (tick % 4 === 0 || store.sims.some(s => s.status === 'running')) loadSims();
    if (tick % 5 === 0) loadStatus();
    if (tick % 60 === 0) loadGames(false);
  }, 1000);
  document.addEventListener('visibilitychange', () => { if (!document.hidden) { loadSims(); loadStatus(); } });
}

/* ---------------- updating lists in place ---------------- */
// Lists that refresh every second are patched instead of rebuilt: unchanged rows keep their images,
// hover state and scroll position, and only the changed text/attributes are touched.
const keyOf = n => n.nodeType === 1 ? (n.getAttribute('data-sim') || n.getAttribute('data-key')) : null;
const sameKind = (a, b) => a.nodeType === b.nodeType && a.nodeName === b.nodeName && keyOf(a) === keyOf(b);

export function morph(el, html) {
  const t = document.createElement('template');
  t.innerHTML = html;
  patchChildren(el, t.content);
}
function patchChildren(a, b) {
  const next = [...b.childNodes];
  next.forEach((nb, i) => {
    let na = a.childNodes[i];
    const k = keyOf(nb);
    if (na && k && keyOf(na) !== k) { // a row moved: bring the existing one here
      const found = [...a.childNodes].slice(i + 1).find(n => keyOf(n) === k);
      if (found) { a.insertBefore(found, na); na = found; } else { a.insertBefore(nb, na); return; }
    }
    if (!na) a.appendChild(nb);
    else if (!sameKind(na, nb)) a.replaceChild(nb, na);
    else patchNode(na, nb);
  });
  while (a.childNodes.length > next.length) a.removeChild(a.lastChild);
}
function patchNode(a, b) {
  if (a.nodeType !== 1) { if (a.nodeValue !== b.nodeValue) a.nodeValue = b.nodeValue; return; }
  for (const { name, value } of b.attributes) if (a.getAttribute(name) !== value) a.setAttribute(name, value);
  // an <img> hidden by its onerror handler keeps that style
  for (const { name } of [...a.attributes]) if (!b.hasAttribute(name) && !(name === 'style' && a.tagName === 'IMG')) a.removeAttribute(name);
  patchChildren(a, b);
}

// Runs a redraw once on the next frame however often it is asked for before then (typing in a search box).
export function nextFrame(fn) {
  if (fn._raf) return;
  fn._raf = requestAnimationFrame(() => { fn._raf = 0; fn(); });
}
export const gameById = appid => store.games.find(g => g.appid === appid);
export const isLive = s => s.status === 'running' || s.status === 'paused';
export const activeSim = appid => store.sims.find(s => s.appid === appid && isLive(s));
export const simsOf = kind => store.sims.filter(s => s.kind === kind);

export async function simAction(s, action) {
  if (action === 'stop') {
    const ok = await confirmBox('Durdurulsun mu?', s.kind === 'plan'
      ? `${s.name} planı durdurulacak, kalan başarımlar açılmayacak. Sonradan devam ettiremezsin.`
      : `${s.name} oturumu durdurulacak. Sonradan devam ettiremezsin.`, 'Durdur');
    if (!ok) return;
  }
  try { await api(`/sims/${s.id}/${action}`, 'POST', {}); } catch (e) { toast(e.message, 'err'); }
  loadSims();
}

/* ---------------- images ---------------- */
export const cover = (appid, name, cls = '') =>
  `<img class="${cls}" src="/steam/${appid}/capsule" alt="${esc(name)}" loading="lazy" onerror="this.onerror=null;this.style.visibility='hidden'">`;

export function gameHeader(g, stats, actions = '') {
  return `<section class="gh">
    <div class="gh-bg" style="background-image:url('/steam/${g.appid}/hero')"></div>
    ${cover(g.appid, g.name, 'gh-cover')}
    <div class="gh-main"><h2>${esc(g.name)}</h2><div class="gh-stats">${stats}</div></div>
    ${actions ? `<div class="gh-actions">${actions}</div>` : ''}
  </section>`;
}

/* ---------------- page frame ---------------- */
// Renders the page heading (back button, icon, title, subtitle, sub tabs, actions) and returns the body element.
// back: a hash to go to, or a function to call.
export function frame(el, { icon, title, sub = '', tabs = [], right = '', back = '#/', backLabel = 'Geri' }) {
  el.innerHTML = `<div class="page">
      <div class="pagehead">
        <button class="btn back-btn" data-back-btn title="Geri (Alt + ←)">${I.chevL}<span data-back-label>${esc(backLabel)}</span></button>
        <div class="ph-main"><h1 class="ph-title"><span class="ph-icon">${icon}</span>${esc(title)}</h1>${sub ? `<div class="ph-sub">${sub}</div>` : ''}</div>
        <div class="ph-actions" data-actions>${right}${tabs.length ? `<nav class="seg" data-tabs>${tabs.map(t => `<a href="${t.href}" class="${t.active ? 'active' : ''}">${esc(t.label)}<span class="n" ${t.n ? '' : 'hidden'}>${t.n || ''}</span></a>`).join('')}</nav>` : ''}</div>
      </div>
      <div class="stack" data-body></div>
    </div>`;
  $('[data-back-btn]', el).addEventListener('click', () => {
    const target = typeof back === 'function' ? back() : back;
    if (typeof target === 'string') location.hash = target;
  });
  return $('[data-body]', el);
}

// Changes the back button's label (e.g. "Kütüphane" inside a detail view, "Ana Menü" at section level).
export function setBackLabel(el, text) {
  const l = $('[data-back-label]', el);
  if (l) l.textContent = text;
}

// Updates the counter shown on a sub tab (index into the tabs array).
export function setTabCount(el, index, n) {
  const a = $$('[data-tabs] a', el)[index];
  const c = a && $('.n', a);
  if (c) { c.textContent = n || ''; c.hidden = !n; }
}

export const empty = (icon, title, text = '', extra = '') =>
  `<div class="empty"><span class="card-icon">${icon}</span><b>${esc(title)}</b>${text}${extra ? `<div style="margin-top:14px">${extra}</div>` : ''}</div>`;

export const cardHead = (icon, title, sub = '', right = '', cls = 'panel-head') =>
  `<div class="${cls}"><span class="card-icon blue">${icon}</span><span class="card-titles"><span class="card-title">${esc(title)}</span>${sub ? `<span class="card-sub">${sub}</span>` : ''}</span>${right}</div>`;

/* ---------------- library (grid + sidebar) ---------------- */
const FILTERS = [['all', 'Tümü'], ['installed', 'Yüklü']];
const SORTS = [['recent', 'Son oynanan'], ['name', 'İsim (A–Z)'], ['playtime', 'Oynama süresi'], ['ach', 'Başarım sayısı']];

export class Library {
  /**
   * key: storage key for search/filter/sort state
   * opts: { multi, isSelected(appid), onPick(appid), activeId(), flag(appid) -> html, filters, emptyHint }
   */
  constructor(key, opts) {
    this.key = 'lr.lib.' + key;
    this.o = Object.assign({ multi: false, filters: FILTERS, isSelected: () => false, showChecks: () => true, activeId: () => null, flag: () => '' }, opts);
    let st = null;
    try { st = JSON.parse(sessionStorage.getItem(this.key)); } catch (e) { }
    this.st = Object.assign({ q: '', filter: 'all', sort: 'recent' }, st || {});
    if (!this.o.filters.some(f => f[0] === this.st.filter)) this.st.filter = 'all';
    this.gridEl = this.sideEl = null;
  }
  save() { try { sessionStorage.setItem(this.key, JSON.stringify(this.st)); } catch (e) { } }

  list() {
    const q = norm(this.st.q.trim());
    let l = store.games.filter(g => !q || norm(g.name).includes(q) || String(g.appid) === q);
    if (this.st.filter === 'ach') l = l.filter(g => g.achievements > 0);
    if (this.st.filter === 'installed') l = l.filter(g => g.installed);
    const by = {
      name: (a, b) => a.name.localeCompare(b.name, 'tr'),
      playtime: (a, b) => b.playtime - a.playtime,
      ach: (a, b) => b.achievements - a.achievements,
      recent: (a, b) => b.lastPlayed - a.lastPlayed || a.name.localeCompare(b.name, 'tr'),
    }[this.st.sort] || null;
    return by ? l.slice().sort(by) : l;
  }

  mountGrid(el) {
    this.sideEl = null;
    el.classList.add('panel');
    el.innerHTML = `${cardHead(I.grid, this.o.title || 'Kütüphane', this.o.sub || 'Steam kütüphanendeki oyunlar')}
      <div class="panel-body">
        <div class="lib-toolbar">
          <label class="search">${I.search}<input type="search" data-q placeholder="Oyun adı veya AppID ara…" value="${esc(this.st.q)}"></label>
          <div class="chips">${this.o.filters.map(([k, l]) => `<button class="chip ${this.st.filter === k ? 'active' : ''}" data-f="${k}">${l}</button>`).join('')}</div>
          <select class="select" data-sort title="Sıralama">${SORTS.map(([k, l]) => `<option value="${k}" ${this.st.sort === k ? 'selected' : ''}>${l}</option>`).join('')}</select>
          <span class="count" data-count></span>
        </div><div class="grid" data-grid></div>
      </div>`;
    this.gridEl = el;
    this.bindCommon(el);
    el.addEventListener('click', e => {
      const t = e.target.closest('.tile');
      if (t && !t.classList.contains('disabled')) this.o.onPick(+t.dataset.appid);
    });
    this.renderGrid();
  }

  renderGrid() {
    const el = this.gridEl;
    if (!el || !el.isConnected) return;
    const list = this.list();
    $('[data-count]', el).textContent = `${list.length} oyun`;
    const g = $('[data-grid]', el);
    if (!store.gamesLoaded) { g.innerHTML = `<div class="loading-line"><span class="spinner"></span>Kütüphane okunuyor…</div>`; return; }
    if (!list.length) { g.innerHTML = `<div style="grid-column:1/-1">${empty(I.search, 'Oyun bulunamadı', 'Farklı bir arama dene ya da Ayarlar’dan AppID ile oyunu ekle.')}</div>`; return; }
    const checks = this.o.multi && this.o.showChecks();
    g.innerHTML = list.map(x => {
      const sel = this.o.isSelected(x.appid);
      const flag = this.o.flag(x.appid);
      return `<button class="tile ${sel ? 'selected' : ''}" data-appid="${x.appid}" title="${esc(x.name)}">
        <div class="tile-cover">
          <img src="/steam/${x.appid}/capsule" alt="${esc(x.name)}" loading="lazy" onerror="this.onerror=null;this.replaceWith(Object.assign(document.createElement('div'),{className:'ph',textContent:this.alt}))">
          ${checks ? `<span class="check tile-check ${sel ? 'on' : ''}">${I.check}</span>` : ''}
          ${flag ? `<div class="tile-flag">${flag}</div>` : ''}
        </div>
        <div class="tile-name">${esc(x.name)}</div>
        <div class="tile-meta"><span>${I.clock}${fmtMin(x.playtime)}</span>${x.achievements > 0 ? `<span>${I.trophy}${x.achievements}</span>` : ''}</div>
      </button>`;
    }).join('');
  }

  // count: optional function returning the text shown next to the back button (defaults to the game count)
  mountSide(el, { backLabel = 'Tüm oyunlar', onBack, count } = {}) {
    this.gridEl = null;
    el.classList.add('card', 'side');
    this.countFn = count || (list => list.length ? `${list.length} oyun` : '');
    el.innerHTML = `<div class="side-head">
        <button class="side-back" data-back>${I.grid}${esc(backLabel)}<span class="n" data-sidecount></span></button>
        <label class="search">${I.search}<input type="search" data-q placeholder="Kütüphanede ara…" value="${esc(this.st.q)}"></label>
      </div><div class="side-list" data-sidelist></div>`;
    this.sideEl = el;
    this.bindCommon(el);
    $('[data-back]', el).addEventListener('click', () => onBack && onBack());
    $('[data-sidelist]', el).addEventListener('click', e => {
      const b = e.target.closest('.side-item');
      if (b) this.o.onPick(+b.dataset.appid);
    });
    this.renderSide();
    const act = $('.side-item.active', el);
    if (act) act.scrollIntoView({ block: 'center' });
  }

  renderSide() {
    const el = this.sideEl;
    if (!el || !el.isConnected) return;
    const list = this.list();
    const active = this.o.activeId();
    $('[data-sidecount]', el).textContent = this.countFn(list);
    $('[data-sidelist]', el).innerHTML = list.map(x => {
      const sel = this.o.isSelected(x.appid);
      const live = activeSim(x.appid);
      return `<button class="side-item ${x.appid === active ? 'active' : ''}" data-appid="${x.appid}">
        ${this.o.multi ? `<span class="check ${sel ? 'on' : ''}">${I.check}</span>` : ''}
        ${cover(x.appid, '')}
        <span class="t"><b title="${esc(x.name)}">${esc(x.name)}</b><span>${fmtMin(x.playtime)}${x.achievements > 0 ? ' · ' + x.achievements + ' başarım' : ''}</span></span>
        ${live ? '<span class="live" title="Aktif işlem var"></span>' : ''}
      </button>`;
    }).join('') || `<div class="empty">Eşleşen oyun yok</div>`;
  }

  bindCommon(el) {
    const q = $('[data-q]', el);
    if (!this.refreshSoon) this.refreshSoon = () => this.refresh();
    q.addEventListener('input', () => { this.st.q = q.value; this.save(); nextFrame(this.refreshSoon); });
    el.addEventListener('click', e => {
      const c = e.target.closest('.chip[data-f]');
      if (!c) return;
      this.st.filter = c.dataset.f; this.save();
      $$('.chip[data-f]', el).forEach(x => x.classList.toggle('active', x === c));
      this.refresh();
    });
    const s = $('[data-sort]', el);
    if (s) s.addEventListener('change', () => { this.st.sort = s.value; this.save(); this.refresh(); });
  }

  refresh() { this.renderGrid(); this.renderSide(); }

  // True when the set of games with an active session changed since the last call (avoids redrawing every poll).
  liveChanged() {
    const sig = store.sims.filter(isLive).map(s => s.appid + s.kind).sort().join(',');
    const changed = sig !== this.liveSig;
    this.liveSig = sig;
    return changed;
  }
}

/* ---------------- duration input (hours + minutes spin boxes) ---------------- */
export function stepHM(h, m, unit, delta) {
  let total = intOr(h) * 60 + intOr(m) + (unit === 'h' ? 60 : 1) * delta;
  total = Math.max(0, Math.min(total, 999999 * 60));
  return { h: String(Math.floor(total / 60)), m: pad(total % 60) };
}
export function normalizeHM(h, m) {
  if (h === '' && m === '') return { h: '', m: '' };
  const total = intOr(h) * 60 + intOr(m);
  return { h: String(Math.floor(total / 60)), m: pad(total % 60) };
}

/**
 * Turns `el` into an hours/minutes field. Any value is allowed; minutes over 59 carry into hours.
 * Arrow keys step (Shift = x10), mouse wheel steps while focused.
 * Returns { get() -> {h, m, total}, set(h, m), invalid(bool) }.
 */
export function durationInput(el, { h = '', m = '', small = false, onChange = () => { } } = {}) {
  el.className = 'dur' + (small ? ' sm' : '');
  const box = (u, label, max) => `<div class="spin" data-u="${u}">
      <input inputmode="numeric" maxlength="${max}" placeholder="${u === 'h' ? '0' : '00'}" aria-label="${label}">
      <span class="unit">${label}</span>
      <div class="arrows"><button type="button" tabindex="-1" data-d="1" aria-label="Artır">${I.up}</button><button type="button" tabindex="-1" data-d="-1" aria-label="Azalt">${I.down}</button></div>
    </div>`;
  el.innerHTML = box('h', 'sa', 6) + box('m', 'dk', 2);
  const ih = $('[data-u=h] input', el), im = $('[data-u=m] input', el);
  ih.value = h; im.value = m;
  const fire = () => onChange(api_.get());
  const step = (unit, d) => { const r = stepHM(ih.value, im.value, unit, d); ih.value = r.h; im.value = r.m; fire(); };
  el.addEventListener('click', e => {
    const b = e.target.closest('button[data-d]');
    if (b) step(b.closest('.spin').dataset.u, +b.dataset.d);
  });
  el.addEventListener('input', e => { e.target.value = e.target.value.replace(/\D/g, ''); fire(); });
  el.addEventListener('keydown', e => {
    if (e.key !== 'ArrowUp' && e.key !== 'ArrowDown') return;
    e.preventDefault();
    step(e.target.closest('.spin').dataset.u, (e.key === 'ArrowUp' ? 1 : -1) * (e.shiftKey ? 10 : 1));
  });
  el.addEventListener('wheel', e => {
    if (!el.contains(document.activeElement)) return;
    e.preventDefault();
    step(e.target.closest('.spin') ? e.target.closest('.spin').dataset.u : 'h', e.deltaY < 0 ? 1 : -1);
  }, { passive: false });
  el.addEventListener('focusout', () => {
    if (im.value === '' && ih.value === '') return;
    const r = normalizeHM(ih.value, im.value);
    if (r.h !== ih.value || r.m !== im.value) { ih.value = r.h; im.value = r.m; fire(); }
  });
  const api_ = {
    get: () => ({ h: ih.value, m: im.value, total: intOr(ih.value) * 60 + intOr(im.value) }),
    set: (hh, mm) => { ih.value = hh; im.value = mm; },
    invalid: v => $$('.spin', el).forEach(s => s.classList.toggle('invalid', !!v)),
  };
  return api_;
}

/* ---------------- dialogs & toasts ---------------- */
export function confirmBox(title, text, yesLabel) {
  return new Promise(res => {
    $('#confirmTitle').textContent = title;
    $('#confirmText').textContent = text;
    $('#confirmYes').textContent = yesLabel || 'Onayla';
    const m = $('#confirmModal');
    m.hidden = false;
    const done = v => {
      m.hidden = true;
      $('#confirmYes').onclick = $('#confirmNo').onclick = m.onclick = null;
      document.removeEventListener('keydown', key);
      res(v);
    };
    const key = e => { if (e.key === 'Escape') done(false); if (e.key === 'Enter') done(true); };
    $('#confirmYes').onclick = () => done(true);
    $('#confirmNo').onclick = () => done(false);
    m.onclick = e => { if (e.target === m) done(false); };
    document.addEventListener('keydown', key);
    setTimeout(() => $('#confirmYes').focus(), 0);
  });
}

export function toast(msg, kind, img) {
  const t = document.createElement('div');
  t.className = 'toast ' + (kind || '');
  t.innerHTML = (img ? `<img src="${esc(img)}" alt="">` : (kind === 'err' ? I.alert : I.check)) + `<span>${esc(msg)}</span>`;
  $('#toasts').appendChild(t);
  setTimeout(() => { t.style.transition = 'opacity .3s'; t.style.opacity = '0'; setTimeout(() => t.remove(), 300); }, kind === 'err' ? 5500 : 3200);
}

/* ---------------- achievements (shared by Achievement Manager and Manager Plan) ---------------- */
const achCache = new Map(); // appid -> { at, promise }

// Reads the achievement list from Steam (brief connection). Results are reused for 60 s unless force is set.
export function fetchAch(appid, force) {
  const c = achCache.get(appid);
  if (!force && c && Date.now() - c.at < 60000) return c.promise;
  const promise = api(`/games/${appid}/achievements`).catch(e => { achCache.delete(appid); throw e; });
  achCache.set(appid, { at: Date.now(), promise });
  return promise;
}
export const dropAchCache = appid => achCache.delete(appid);

/**
 * Progressive load: onUpdate(data, syncing) is called first with the instant local list
 * (schema + last known state), then again with the live Steam result.
 */
export function loadAch(appid, force, onUpdate) {
  let liveDone = false;
  const cached = achCache.get(appid);
  if (force || !cached || Date.now() - cached.at >= 60000) {
    api(`/games/${appid}/achievements?quick=1`)
      .then(d => { if (!liveDone && d.achievements && d.achievements.length) onUpdate(d, true); })
      .catch(() => { });
  }
  return fetchAch(appid, force)
    .then(d => { liveDone = true; onUpdate(d, false); return d; })
    .catch(e => { liveDone = true; throw e; });
}

export function achBody(a) {
  const icon = a.achieved === true ? a.icon : (a.iconGray || a.icon);
  const rare = a.percent != null && a.percent < 10;
  return `<img class="ach-icon" src="${esc(icon || '')}" alt="" loading="lazy" onerror="this.style.visibility='hidden'">
    <div class="ach-body">
      <div class="ach-name">${esc(a.name || a.id)}${a.hidden ? '<span class="badge tag">Gizli</span>' : ''}${rare ? '<span class="badge tag rare">Nadir</span>' : ''}</div>
      <div class="ach-desc" title="${esc(a.desc || '')}">${esc(a.desc || '—')}</div>
      ${a.percent != null ? `<div class="rarity"><i style="--p:${Math.min(100, a.percent).toFixed(1)}%"></i><span>Açma oranı %${a.percent.toFixed(1)}</span></div>` : ''}
    </div>`;
}

export const achSkeleton = (n = 6) =>
  `<div class="loading-line"><span class="spinner"></span>Başarımlar Steam'den alınıyor…</div>` +
  '<div class="sk-row"><div class="sk i"></div><div><div class="sk l1"></div><div class="sk l2"></div></div><div class="sk r"></div></div>'.repeat(n);

/* ---------------- shared bits for running items ---------------- */
export const STATUS_LABEL = { running: 'Çalışıyor', paused: 'Duraklatıldı', completed: 'Tamamlandı', stopped: 'Durduruldu' };

export function runActions(s, lead = '') {
  const live = isLive(s);
  return `<div class="run-actions">${lead}
    ${s.status === 'running' ? `<button class="icon-btn sm" data-run="pause" title="Duraklat">${I.pause}</button>` : ''}
    ${s.status === 'paused' ? `<button class="icon-btn sm" data-run="resume" title="Devam et">${I.play}</button>` : ''}
    ${!live && lead ? '<span class="slot"></span>' : ''}
    ${live ? `<button class="icon-btn sm danger" data-run="stop" title="Durdur">${I.stop}</button>` : `<button class="icon-btn sm danger" data-run="remove" title="Listeden kaldır">${I.trash}</button>`}
  </div>`;
}

// Delegated click handler for [data-run] buttons inside rows carrying data-sim="<id>".
export function bindRunActions(el) {
  el.addEventListener('click', e => {
    const b = e.target.closest('[data-run]');
    if (!b) return;
    const s = store.sims.find(x => x.id === b.closest('[data-sim]').dataset.sim);
    if (s) simAction(s, b.dataset.run);
  });
}
