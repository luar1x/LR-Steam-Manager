// Manager Plan: playtime + timed achievements for one game, run automatically in the background.
import {
  $, $$, esc, I, api, store, subscribe, gameById, activeSim, isLive, simsOf, fmtMin, fmtClock, fmtTime, fmtDate, ago, norm, intOr, pad,
  frame, gameHeader, cover, Library, durationInput, stepHM, normalizeHM, loadAch, dropAchCache, achBody, achSkeleton,
  confirmBox, toast, loadSims, STATUS_LABEL, runActions, bindRunActions, cardHead, empty, setTabCount, morph, nextFrame,
} from './core.js';

const DEFAULT_CFG = () => ({ mode: 'total', h: '', m: '', online: true });
const S = { appid: null, data: null, loading: false, syncing: false, err: '', q: '', filter: 'all', cfg: DEFAULT_CFG(), plan: {} };
const open = new Set(); // expanded plan rows
let root = null, unsub = null, tab = 'new', dur = null;

const lib = new Library('plan', {
  onPick: appid => { location.hash = '#/plan/' + appid; },
  activeId: () => S.appid,
  flag: appid => { const s = activeSim(appid); return s && s.kind === 'plan' ? '<span class="badge running">Plan aktif</span>' : ''; },
  sub: 'Plan oluşturmak istediğin oyunu seç',
});

const game = () => gameById(S.appid) || { appid: S.appid, name: 'App ' + S.appid, playtime: 0, achievements: -1, lastPlayed: 0 };
const playtime = () => Math.max(game().playtime || 0, (S.data && S.data.playtime) || 0);

/* ---------------- drafts ---------------- */
let draftT = null;
function saveDraft() {
  clearTimeout(draftT);
  const k = 'lr.plan.' + S.appid, v = JSON.stringify({ cfg: S.cfg, plan: S.plan });
  draftT = setTimeout(() => { try { localStorage.setItem(k, v); } catch (e) { } }, 200);
}
function loadDraft(appid) {
  try {
    const d = JSON.parse(localStorage.getItem('lr.plan.' + appid) || 'null');
    S.cfg = Object.assign(DEFAULT_CFG(), d && d.cfg);
    S.plan = (d && d.plan) || {};
  } catch (e) { S.cfg = DEFAULT_CFG(); S.plan = {}; }
}

/* ---------------- plan logic ---------------- */
const inputMin = () => intOr(S.cfg.h) * 60 + intOr(S.cfg.m);
const durationMin = () => S.cfg.mode === 'total' ? inputMin() - playtime() : inputMin();
const runningPlan = () => { const s = activeSim(S.appid); return s && s.kind === 'plan' ? s : null; };

function items() {
  const byId = new Map((S.data && S.data.achievements || []).map(a => [a.id, a]));
  return Object.entries(S.plan)
    .filter(([id, p]) => p && (p.h !== '' || p.m !== '') && byId.has(id) && byId.get(id).achieved !== true)
    .map(([id, p]) => { const a = byId.get(id); return { id, at: intOr(p.h) * 60 + intOr(p.m), name: a.name || id, icon: a.icon }; })
    .sort((a, b) => a.at - b.at);
}

function validate() {
  const d = durationMin(), list = items(), errs = [], bad = new Set();
  const act = activeSim(S.appid);
  if (act) errs.push(act.kind === 'plan' ? 'Bu oyun için zaten aktif bir plan var.' : 'Bu oyun Game Time Manager’da çalışıyor.');
  if (S.cfg.online) {
    if (inputMin() <= 0) errs.push('Oynama süresini gir.');
    else if (d <= 0) errs.push(`Toplam süre, mevcut süreden (${fmtMin(playtime())}) fazla olmalı.`);
    if (d > 0) list.forEach(i => { if (i.at > d) bad.add(i.id); });
    if (bad.size) errs.push(`${bad.size} başarımın zamanı plan süresini aşıyor.`);
  } else if (!list.length) errs.push('Gizli modda en az bir başarım planlamalısın.');
  const eff = S.cfg.online ? d : Math.max(d > 0 ? d : 0, ...list.map(i => i.at), 0);
  return { d, eff, list, errs, bad };
}

/* ---------------- editor ---------------- */
function mountEditor(body) {
  body.innerHTML = `<div class="two-col"><aside></aside><div class="stack" data-main></div></div>`;
  lib.mountSide($('aside', body), { onBack: () => { location.hash = '#/plan'; } });
  const inner = $('[data-main]', body);
  inner.innerHTML = `<div data-head></div>
    <div class="panel">
      ${cardHead(I.plan, 'Plan ayarları')}
      <div class="form-row">
        <div class="lbl"><span class="card-icon">${I.hourglass}</span><div><b>Oynama süresi</b><span>Ulaşılacak toplam süreyi ya da eklenecek süreyi gir.</span></div></div>
        <div>
          <div class="field-line">
            <div class="seg" data-mode><button data-v="total">Toplam süre</button><button data-v="add">Süre ekle</button></div>
            <div data-dur></div>
          </div>
          <div class="note" data-calc></div>
        </div>
      </div>
      <div class="form-row">
        <div class="lbl"><span class="card-icon">${I.eye}</span><div><b>Steam görünürlüğü</b><span>Plan boyunca oyunu oynuyor görünüp görünmeyeceğini seç.</span></div></div>
        <div>
          <label class="toggle-line" data-vis><span class="switch"></span><span><b>Steam'de oynuyor görün</b><span data-vissub></span></span></label>
          <ul class="bullets" data-visinfo></ul>
        </div>
      </div>
    </div>
    <div class="panel">
      ${cardHead(I.trophy, 'Başarım zamanlaması', '<span data-prog></span> · Zamanlar planın başından itibaren sayılır',
        `<button class="btn sm" data-dist="order" title="Kilitli başarımları oyundaki sırayla süreye dağıt">${I.list}Sırayla dağıt</button>
         <button class="btn sm" data-dist="rare" title="Önce yaygın, sonra nadir başarımlar">${I.spark}Nadirliğe göre</button>
         <button class="btn sm" data-clearplan>${I.x}Temizle</button>
         <button class="icon-btn sm bordered" data-reload title="Steam'den yenile">${I.refresh}</button>`)}
      <div class="ach-toolbar">
        <label class="search">${I.search}<input type="search" data-aq placeholder="Başarım ara…"></label>
        <div class="chips" data-af>${[['all', 'Tümü'], ['locked', 'Kilitli'], ['done', 'Açık']].map(([k, l]) => `<button class="chip" data-v="${k}">${l}</button>`).join('')}</div>
        <span class="grow"></span><span class="sync" data-sync hidden><span class="spinner"></span>Steam'den güncelleniyor…</span>
      </div>
      <div data-achlist></div>
    </div>
    <div class="actionbar"><div class="summary" data-summary></div><button class="btn primary lg" data-start>${I.play}Planı başlat</button></div>`;
  $('[data-aq]', inner).value = S.q;
  dur = durationInput($('[data-dur]', inner), { h: S.cfg.h, m: S.cfg.m, onChange: v => { S.cfg.h = v.h; S.cfg.m = v.m; saveDraft(); update(); } });
  bindEditor(inner);
  renderHead(); renderSettings(); renderList();
}

function renderHead() {
  const el = root && $('[data-head]', root);
  if (!el) return;
  const g = game(), a = S.data && S.data.achievements || [];
  const done = a.filter(x => x.achieved === true).length;
  el.innerHTML = gameHeader(g,
    `<span>${I.clock}Mevcut süre <b>${fmtMin(playtime())}</b></span>
     <span>${I.trophy}Başarımlar <b>${S.data && S.data.live ? `${done} / ${a.length}` : (a.length || (g.achievements > 0 ? g.achievements : '—'))}</b></span>
     <span>${I.calendar}Son oynama <b>${ago(g.lastPlayed)}</b></span>
     <span>AppID <b>${g.appid}</b></span>`);
}

function renderSettings() {
  if (!root) return;
  $$('[data-mode] button', root).forEach(b => b.classList.toggle('active', b.dataset.v === S.cfg.mode));
  const on = S.cfg.online;
  $('[data-vis] .switch', root).classList.toggle('on', on);
  $('[data-vissub]', root).textContent = on
    ? 'Arkadaşların seni bu oyunu oynuyor görür.'
    : 'Gizli mod: oyun açılmaz, başarımlar zamanı gelince eklenir.';
  $('[data-visinfo]', root).innerHTML = on
    ? `<li>${I.check}<span>Oynama süresi gerçek zamanlı artar.</span></li>
       <li>${I.check}<span>Başarımlar belirlediğin zamanda açılır.</span></li>`
    : `<li class="off">${I.eyeOff}<span>Oynama süresi artmaz.</span></li>
       <li>${I.check}<span>Başarımlar belirlediğin zamanda açılır.</span></li>
       <li class="off">${I.info}<span>Her başarımda Steam'e birkaç saniyelik bağlantı kurulur. Steam bunu ~1 dk oynama olarak sayabilir.</span></li>`;
  update();
}

function visible() {
  const q = norm(S.q.trim());
  const sim = runningPlan();
  const inSim = new Set(sim ? sim.schedule.map(x => x.id) : []);
  return (S.data && S.data.achievements || []).filter(a => {
    if (q && !norm(a.name).includes(q) && !norm(a.desc).includes(q) && !norm(a.id).includes(q)) return false;
    const p = S.plan[a.id];
    const planned = (p && (p.h !== '' || p.m !== '')) || inSim.has(a.id);
    if (S.filter === 'locked') return a.achieved !== true;
    if (S.filter === 'done') return a.achieved === true;
    if (S.filter === 'planned') return planned && a.achieved !== true;
    return true;
  });
}

function renderList() {
  const el = root && $('[data-achlist]', root);
  if (!el) return;
  $$('[data-af] .chip', root).forEach(c => c.classList.toggle('active', c.dataset.v === S.filter));
  $('[data-sync]', root).hidden = !S.syncing || S.loading;
  if (S.loading) { el.innerHTML = achSkeleton(); update(); return; }
  if (S.err && !S.data) { el.innerHTML = `<div class="banner err">${I.alert}<span>${esc(S.err)}</span><button class="btn sm" data-reload>Tekrar dene</button></div><div style="height:12px"></div>`; update(); return; }
  const d = S.data;
  if (!d) { el.innerHTML = ''; return; }
  let banner = '';
  if (!d.live && d.error) banner = `<div class="banner warn">${I.alert}<span>Steam'den güncel bilgi alınamadı: ${esc(d.error).replace(/[\s.…]+$/, '')}.${d.achievements.length ? ' Gösterilen durumlar güncel olmayabilir.' : ''}</span><button class="btn sm" data-reload>Tekrar dene</button></div>`;
  if (!d.achievements.length) {
    el.innerHTML = banner + empty(I.trophy, 'Bu oyunda başarım yok', 'Yalnızca oynama süresi içeren bir plan başlatabilirsin.');
    update(); return;
  }
  const sim = runningPlan();
  const simMap = new Map(sim ? sim.schedule.map(x => [x.id, x]) : []);
  el.innerHTML = banner + (visible().map(a => {
    const p = S.plan[a.id] || { h: '', m: '' };
    const set = p.h !== '' || p.m !== '';
    const si = simMap.get(a.id);
    let right;
    if (a.achieved === true) right = `<div class="ach-state"><b>${I.check}Açık</b></div>`;
    else if (si && !si.done) right = `<div class="ach-state sched"><b>${I.clock}Planda</b><small>${fmtMin(si.at / 60)}</small></div>`;
    else right = `<div class="at ${set ? 'set' : ''}" data-id="${esc(a.id)}">${I.clock}<input class="th" inputmode="numeric" maxlength="6" placeholder="0" value="${esc(p.h)}" aria-label="Saat"><span class="u">sa</span><input class="tm" inputmode="numeric" maxlength="2" placeholder="00" value="${esc(p.m)}" aria-label="Dakika"><span class="u">dk</span><button class="x" tabindex="-1" title="Temizle">${I.x}</button></div>`;
    return `<div class="ach-row plan ${set && a.achieved !== true ? 'planned' : ''}" data-id="${esc(a.id)}">${achBody(a)}${right}</div>`;
  }).join('') || empty(I.search, 'Bu filtrede başarım yok'));
  update();
}

// Recalculates totals, validation, summary and the start button without redrawing inputs.
function update() {
  if (!root || !$('[data-calc]', root)) return;
  const v = validate(), pt = playtime(), im = inputMin();
  const calc = $('[data-calc]', root);
  let html, err = false;
  if (S.cfg.online && im <= 0) {
    html = `${I.info}<span>${S.cfg.mode === 'total' ? `Steam'de görünecek toplam süreyi yaz. Şu an: <b>${fmtMin(pt)}</b>` : 'Mevcut süreye eklenecek süreyi yaz.'}</span>`;
  } else if (S.cfg.online) {
    if (v.d <= 0) { err = true; html = `${I.alert}<span>Toplam süre (${fmtMin(im)}), mevcut süreden (${fmtMin(pt)}) fazla olmalı.</span>`; }
    else html = `${I.clock}<span>Mevcut <b>${fmtMin(pt)}</b> + plan <span class="hl">${fmtMin(v.d)}</span> = toplam <b>${fmtMin(pt + v.d)}</b></span>`;
  } else {
    html = v.eff > 0
      ? `${I.clock}<span>Plan <span class="hl">${fmtMin(v.eff)}</span> sürer. Oynama süresi artmaz.</span>`
      : `${I.info}<span>Süre isteğe bağlı. Boş bırakırsan plan son başarımla biter.</span>`;
  }
  calc.className = 'note' + (err ? ' err' : '');
  calc.innerHTML = html;
  if (dur) dur.invalid(err);
  $$('[data-achlist] .at', root).forEach(x => x.classList.toggle('invalid', v.bad.has(x.dataset.id)));
  const a = S.data && S.data.achievements || [];
  $('[data-prog]', root).textContent = a.length ? `${a.filter(x => x.achieved === true).length}/${a.length} açık · ${v.list.length} planlandı` : '';
  const durText = S.cfg.online ? (v.d > 0 ? fmtMin(v.d) : '—') : (v.eff > 0 ? fmtMin(v.eff) : '—');
  const showErr = v.errs.length && (im > 0 || v.list.length || activeSim(S.appid));
  $('[data-summary]', root).innerHTML = `
    <span>${I.hourglass}<b>${durText}</b>plan süresi</span>
    <span>${I.trophy}<b>${v.list.length}</b>başarım planlandı</span>
    ${showErr ? `<div class="err">${I.alert}${esc(v.errs[0])}</div>` : ''}`;
  const b = $('[data-start]', root);
  b.disabled = v.errs.length > 0 || S.loading;
  b.title = v.errs.join('\n');
}

function distribute(byRarity) {
  const v = validate();
  const D = v.d > 0 ? v.d : 0;
  if (!D) { toast(S.cfg.online ? 'Önce oynama süresini gir.' : 'Önce bir plan süresi gir.', 'err'); return; }
  const sim = runningPlan();
  const inSim = new Set(sim ? sim.schedule.map(x => x.id) : []);
  let targets = visible().filter(a => a.achieved !== true && !inSim.has(a.id));
  if (!targets.length) { toast('Dağıtılacak kilitli başarım yok.', 'err'); return; }
  if (byRarity) targets = targets.slice().sort((a, b) => (b.percent == null ? -1 : b.percent) - (a.percent == null ? -1 : a.percent));
  const n = targets.length, start = Math.min(10, D * 0.03), span = Math.max(1, D * 0.97 - start), slot = span / n;
  let prev = -1;
  targets.forEach((a, i) => {
    let t = Math.round(start + slot * i + slot * (0.2 + Math.random() * 0.6));
    t = Math.max(1, Math.min(Math.floor(D), t));
    if (t <= prev) t = Math.min(Math.floor(D), prev + 1);
    prev = t;
    S.plan[a.id] = { h: String(Math.floor(t / 60)), m: pad(t % 60) };
  });
  saveDraft(); renderList();
  toast(`${n} başarım ${fmtMin(D)} boyunca dağıtıldı.`, 'ok');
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
      if (!syncing) {
        const open_ = new Set(d.achievements.filter(a => a.achieved !== true).map(a => a.id));
        Object.keys(S.plan).forEach(k => { if (!open_.has(k)) delete S.plan[k]; });
      }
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

async function start() {
  const v = validate();
  if (v.errs.length) { toast(v.errs[0], 'err'); return; }
  const g = game();
  const d = S.cfg.online ? v.d : v.eff;
  const ok = await confirmBox('Plan başlatılsın mı?',
    `${g.name} · ${fmtMin(d)} · ${v.list.length} başarım. ${S.cfg.online ? 'Plan boyunca oyunu oynuyor görüneceksin.' : 'Gizli modda çalışacak.'}`, 'Başlat');
  if (!ok) return;
  try {
    await api('/sims', 'POST', {
      kind: 'plan', appid: g.appid, name: g.name, mode: S.cfg.online ? 'online' : 'silent', duration: d,
      schedule: v.list.map(i => ({ id: i.id, name: i.name, icon: i.icon, at: i.at })),
    });
    toast('Plan başlatıldı.', 'ok');
    S.plan = {}; saveDraft();
    await loadSims();
    location.hash = '#/plan/list';
  } catch (e) { toast(e.message, 'err'); }
}

function bindEditor(inner) {
  inner.addEventListener('click', e => {
    const t = e.target;
    const mode = t.closest('[data-mode] button');
    if (mode) { S.cfg.mode = mode.dataset.v; saveDraft(); renderSettings(); return; }
    if (t.closest('[data-vis]')) { e.preventDefault(); S.cfg.online = !S.cfg.online; saveDraft(); renderSettings(); return; }
    const chip = t.closest('[data-af] .chip');
    if (chip) { S.filter = chip.dataset.v; renderList(); return; }
    const dist = t.closest('[data-dist]');
    if (dist) { distribute(dist.dataset.dist === 'rare'); return; }
    if (t.closest('[data-clearplan]')) { S.plan = {}; saveDraft(); renderList(); return; }
    if (t.closest('[data-reload]')) { dropAchCache(S.appid); load(true); return; }
    if (t.closest('[data-start]')) { start(); return; }
    const x = t.closest('.at .x');
    if (x) {
      const box = x.closest('.at');
      delete S.plan[box.dataset.id];
      $$('input', box).forEach(i => { i.value = ''; });
      box.classList.remove('set'); box.closest('.ach-row').classList.remove('planned');
      saveDraft(); update(); return;
    }
    const at = t.closest('.at');
    if (at && t.tagName !== 'INPUT') $('.th', at).focus();
  });
  const sync = box => {
    const h = $('.th', box).value, m = $('.tm', box).value, id = box.dataset.id, set = h !== '' || m !== '';
    if (set) S.plan[id] = { h, m }; else delete S.plan[id];
    box.classList.toggle('set', set); box.closest('.ach-row').classList.toggle('planned', set);
    saveDraft(); update();
  };
  inner.addEventListener('input', e => {
    const t = e.target;
    if (t.matches('[data-aq]')) { S.q = t.value; nextFrame(renderList); return; }
    if (t.matches('.at input')) { t.value = t.value.replace(/\D/g, ''); sync(t.closest('.at')); }
  });
  inner.addEventListener('keydown', e => {
    const t = e.target;
    if (!t.matches('.at input') || (e.key !== 'ArrowUp' && e.key !== 'ArrowDown')) return;
    e.preventDefault();
    const box = t.closest('.at');
    const r = stepHM($('.th', box).value, $('.tm', box).value, t.classList.contains('th') ? 'h' : 'm', (e.key === 'ArrowUp' ? 1 : -1) * (e.shiftKey ? 10 : 1));
    $('.th', box).value = r.h; $('.tm', box).value = r.m;
    sync(box);
  });
  inner.addEventListener('focusout', e => {
    const t = e.target;
    if (!t.matches || !t.matches('.at input')) return;
    const box = t.closest('.at');
    if (box.contains(e.relatedTarget)) return;
    const r = normalizeHM($('.th', box).value, $('.tm', box).value);
    if (r.h !== $('.th', box).value || r.m !== $('.tm', box).value) { $('.th', box).value = r.h; $('.tm', box).value = r.m; sync(box); }
  });
}

/* ---------------- plans tab ---------------- */
function renderPlans() {
  const body = $('[data-body]', root);
  if (!$('[data-plans]', body)) {
    body.innerHTML = `<div class="panel">${cardHead(I.plan, 'Planlar', 'Çalışan ve biten planlar')}<div data-plans></div></div>`;
    const el = $('[data-plans]', body);
    bindRunActions(el);
    bindTip(el);
    el.addEventListener('click', e => {
      const b = e.target.closest('[data-toggle]');
      if (!b) return;
      const id = b.closest('[data-sim]').dataset.sim;
      open.has(id) ? open.delete(id) : open.add(id);
      renderPlans();
    });
  }
  const el = $('[data-plans]', body);
  const list = simsOf('plan').sort((a, b) => (isLive(b) - isLive(a)) || b.createdAt - a.createdAt);
  if (!list.length) {
    el.innerHTML = empty(I.plan, 'Henüz plan yok', '', `<a class="btn primary" href="#/plan">${I.plus}Yeni plan</a>`);
    hideTip();
    return;
  }
  const scrollKey = l => l.closest('[data-sim]').dataset.sim + ':' + l.dataset.scroll;
  const scroll = {};
  $$('[data-scroll]', el).forEach(l => { scroll[scrollKey(l)] = l.scrollTop; });
  // patched in place every second: icons, open details, hover and scroll positions stay as they are
  morph(el, list.map(s => {
    const pct = s.duration ? Math.min(100, s.elapsed / s.duration * 100) : 0;
    const next = nextAch(s);
    const done = s.schedule.filter(a => a.done).length;
    const marks = s.duration ? s.schedule.map((a, i) =>
      `<span class="mark ${a.done ? 'done' : a.failed ? 'failed' : ''}" data-i="${i}" style="left:${Math.min(100, a.at / s.duration * 100)}%"></span>`).join('') : '';
    const isOpen = open.has(s.id);
    return `<div class="run-row" data-sim="${s.id}">
      ${cover(s.appid, s.name)}
      <div class="run-title"><b title="${esc(s.name)}">${esc(s.name)}</b>
        <div class="badges"><span class="badge ${s.status}">${STATUS_LABEL[s.status] || s.status}</span><span class="badge">${done}/${s.schedule.length} başarım</span></div></div>
      <div class="run-prog">
        <div class="plan-bar"><div class="progress"><i style="width:${pct}%"></i></div>${marks ? `<div class="marks">${marks}</div>` : ''}</div>
        <div class="nums"><span><b>${fmtClock(s.elapsed)}</b></span><span>${fmtClock(s.duration)}</span></div>
        ${next && isLive(s) ? `<div class="sub">Sıradaki Başarım: <b>${esc(next.name || next.id)}</b> · <span class="cd">${fmtClock(Math.max(0, next.at - s.elapsed))}</span> sonra</div>` : ''}
        ${s.note ? `<div class="warn">${I.alert}<span>${esc(s.note)}</span></div>` : ''}
      </div>
      ${runActions(s, `<button class="icon-btn sm" data-toggle title="Ayrıntılar">${isOpen ? I.chevD : I.chevR}</button>`)}
      ${isOpen ? details(s) : ''}
    </div>`;
  }).join(''));
  $$('[data-scroll]', el).forEach(l => {
    const k = scrollKey(l);
    if (k in scroll) { l.scrollTop = scroll[k]; return; }
    // just opened: bring the next achievement into view, with the previous one above it
    const n = l.dataset.scroll === 'tl' && $('.tl-item.next, .tl-item.wait', l);
    if (n && n.previousElementSibling) l.scrollTop = n.previousElementSibling.offsetTop - 6;
  });
  syncTip(el);
}

/* ---------------- plan details: timeline + logs ---------------- */
function details(s) {
  const nextA = nextAch(s);
  const done = s.schedule.filter(a => a.done).length;
  const logs = s.log.slice().reverse();
  return `<div class="run-details">
    <section class="rd">
      <header><span class="rd-title">${I.calendar}Zaman çizelgesi</span><span class="rd-meta">${s.schedule.length ? `${done}/${s.schedule.length} açıldı` : ''}</span></header>
      ${s.schedule.length
        ? `<ol class="rd-scroll" data-scroll="tl">${s.schedule.map(a => timelineItem(s, a, nextA)).join('')}</ol>`
        : '<div class="rd-empty">Başarım planlanmadı.</div>'}
    </section>
    <section class="rd">
      <header><span class="rd-title">${I.list}Kayıtlar</span><span class="rd-meta">${logs.length} kayıt</span></header>
      ${logs.length
        ? `<ol class="rd-scroll" data-scroll="lg">${logs.map(l => { const [k, ic] = logKind(l.msg); return `<li class="lg ${k}"><span class="lg-ic">${ic}</span><span class="lg-msg">${esc(l.msg)}</span><time>${esc(logDate(l.t))}</time></li>`; }).join('')}</ol>`
        : '<div class="rd-empty">Kayıt yok.</div>'}
    </section>
  </div>`;
}

function timelineItem(s, a, nextA) {
  const live = isLive(s);
  const st = a.done ? 'done' : a.failed ? 'failed' : live && a === nextA ? 'next' : 'wait';
  const sub = a.done ? esc(`Açıldı · ${logDate(a.doneAt)}`)
    : a.failed ? `<span title="${esc(a.error || '')}">${esc(`Açılamadı · ${a.error || 'bilinmeyen hata'}`)}</span>`
      : live ? `${st === 'next' ? 'Sıradaki · ' : ''}${fmtClock(Math.max(0, a.at - s.elapsed))} sonra`
        : 'Açılmadı';
  return `<li class="tl-item ${st}">
      <span class="tl-node">${a.done ? I.check : a.failed ? I.x : ''}</span>
      <img src="${esc(a.icon || '')}" alt="" onerror="this.style.visibility='hidden'">
      <div class="tl-text"><b>${esc(a.name || a.id)}</b><span>${sub}</span></div>
      <span class="tl-at">${fmtMin(a.at / 60)}</span>
    </li>`;
}

// Colour and icon of a log line, from the wording the engine uses (older wordings included).
function logKind(msg) {
  if (/^Başarım kazanıldı/.test(msg)) return ['ok', I.trophy];
  if (/tamamlandı/i.test(msg)) return ['ok', I.check];
  if (/açılamadı|bağlanılamadı/.test(msg)) return ['err', I.alert];
  if (/^Steam (kapandı|oturumu kapandı)/.test(msg)) return ['warn', I.alert];
  if (/duraklatıldı$|^Duraklatıldı/i.test(msg)) return ['warn', I.pause];
  if (/durduruldu/i.test(msg)) return ['', I.stop];
  if (/başlatıldı|Devam ettiri|devam ediyor|oturumu açıldı/.test(msg)) return ['info', I.play];
  return ['', I.info];
}

// "22 Kas · 10:13" (year added when it is not this year)
function logDate(unix) {
  if (!unix) return '';
  const d = new Date(unix * 1000), o = { day: 'numeric', month: 'short' };
  if (d.getFullYear() !== new Date().getFullYear()) o.year = 'numeric';
  return d.toLocaleDateString('tr-TR', o) + ' · ' + fmtTime(unix);
}

/* ---------------- timeline tooltip ---------------- */
// The list is redrawn every second, so the hovered mark is remembered by plan id + index and found again after each redraw.
let tip = null, hover = null;

const nextAch = s => s.schedule.filter(a => !a.done && !a.failed).sort((a, b) => a.at - b.at)[0];

function tipHtml(s, i) {
  const a = s.schedule[i];
  const prevAt = i > 0 ? s.schedule[i - 1].at : 0;
  const live = isLive(s);
  const isNext = live && nextAch(s) === a;
  const [cls, label] = a.done ? ['completed', 'Açıldı'] : a.failed ? ['failed', 'Açılamadı']
    : isNext ? ['running', 'Sıradaki'] : live ? ['', 'Bekliyor'] : ['stopped', 'Açılmadı'];
  const rows = [['Plan zamanı', fmtMin(a.at / 60)]];
  if (a.done) rows.push(['Açıldığı an', fmtDate(a.doneAt)]);
  else if (a.failed) rows.push(['Hata', a.error || 'bilinmeyen hata', 'err']);
  else if (live) rows.push(['Kalan süre', fmtClock(Math.max(0, a.at - s.elapsed))]);
  rows.push([i > 0 ? 'Önceki başarımdan' : 'Plan başından', fmtMin((a.at - prevAt) / 60) + ' sonra']);
  return `<div class="tt-head">
      <img src="${esc(a.icon || '')}" alt="" onerror="this.style.visibility='hidden'">
      <div class="tt-main"><div class="tt-name">${esc(a.name || a.id)}</div><span class="badge ${cls}">${label}</span></div>
    </div>
    <dl>${rows.map(([k, v, c]) => `<dt>${k}</dt><dd class="${c || ''}">${esc(v)}</dd>`).join('')}</dl>`;
}

function showTip(mark) {
  const s = store.sims.find(x => x.id === mark.closest('[data-sim]').dataset.sim);
  const i = +mark.dataset.i;
  if (!s || !s.schedule[i]) { hideTip(); return; }
  if (!tip) { tip = document.createElement('div'); tip.className = 'tl-tip'; tip.hidden = true; document.body.appendChild(tip); }
  const key = s.id + ':' + i;
  const html = tipHtml(s, i);
  if (tip.dataset.html !== html) { tip.innerHTML = html; tip.dataset.html = html; }
  if (!hover || hover.key !== key) $$('.mark.hot').forEach(m => m.classList.remove('hot'));
  hover = { sim: s.id, i, key };
  mark.classList.add('hot');
  tip.hidden = false;
  const r = mark.getBoundingClientRect(), w = tip.offsetWidth, h = tip.offsetHeight, cx = r.left + r.width / 2;
  const left = Math.max(8, Math.min(innerWidth - w - 8, cx - w / 2));
  const below = r.top - h - 4 < 8;
  tip.classList.toggle('below', below);
  tip.style.left = left + 'px';
  tip.style.top = (below ? r.bottom + 4 : r.top - h - 4) + 'px';
  tip.style.setProperty('--ax', Math.max(14, Math.min(w - 14, cx - left)) + 'px');
}

function hideTip() {
  hover = null;
  if (tip) tip.hidden = true;
  $$('.mark.hot').forEach(m => m.classList.remove('hot'));
}

function syncTip(el) {
  if (!hover) return;
  const m = $(`[data-sim="${hover.sim}"] .mark[data-i="${hover.i}"]`, el);
  if (m) showTip(m); else hideTip();
}

function bindTip(el) {
  el.addEventListener('pointermove', e => {
    const m = e.target.closest('.mark');
    if (m) showTip(m); else if (hover) hideTip();
  });
  el.addEventListener('pointerleave', hideTip);
}

/* ---------------- section ---------------- */
export default {
  mount(el, params) {
    const p = params[0];
    tab = p === 'list' ? 'list' : 'new';
    const appid = tab === 'new' && p ? parseInt(p, 10) : null;
    root = el;
    const live = simsOf('plan').filter(isLive).length;
    const body = frame(el, {
      icon: I.plan, title: 'Manager Plan',
      sub: 'Bir süre belirle ve her başarımın ne zaman açılacağını planla.',
      back: appid ? '#/plan' : '#/', backLabel: appid ? 'Kütüphane' : 'Ana Menü',
      tabs: [
        { href: S.appid && tab === 'list' ? '#/plan/' + S.appid : '#/plan', label: 'Yeni plan', active: tab === 'new' },
        { href: '#/plan/list', label: 'Planlar', n: live || null, active: tab === 'list' },
      ],
    });
    if (tab === 'list') renderPlans();
    else if (!appid) { body.innerHTML = `<div></div>`; lib.mountGrid(body.firstElementChild); }
    else {
      if (appid !== S.appid) { S.appid = appid; S.data = null; S.q = ''; S.filter = 'all'; loadDraft(appid); }
      mountEditor(body);
      load(false);
    }
    window.addEventListener('scroll', hideTip, { passive: true });
    let lastLive = live;
    unsub = subscribe(what => {
      if (what === 'games') { lib.refresh(); if (S.appid && tab === 'new') { renderHead(); update(); } }
      if (what !== 'sims') return;
      const n = simsOf('plan').filter(isLive).length;
      if (n !== lastLive) { lastLive = n; setTabCount(el, 1, n); }
      if (tab === 'list') renderPlans();
      else if (lib.liveChanged()) { lib.refresh(); if (S.appid && S.data) renderList(); }
    });
  },
  unmount() { if (unsub) unsub(); unsub = null; root = null; dur = null; hideTip(); window.removeEventListener('scroll', hideTip); },
};
