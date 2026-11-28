// Settings dialog (opened from the title bar).
import { $, esc, I, api, store, loadStatus, loadGames, loadSims, toast, confirmBox } from './core.js';

const DRAFT_KEY = /^lr\.(plan|time)\./; // panel drafts kept in localStorage, carried in backups

let settings = null;

export async function openSettings() {
  try { settings = await api('/settings'); } catch (e) { toast(e.message, 'err'); return; }
  await loadStatus();
  render();
  $('#settingsModal').hidden = false;
}

function render() {
  const s = settings, st = store.status || {};
  const row = (k, t, d) => `<div class="set-row" data-key="${k}"><div class="tx"><b>${t}</b><span>${d}</span></div><span class="switch ${s[k] ? 'on' : ''}"></span></div>`;
  $('#settingsBody').innerHTML =
    row('autoResume', 'Kaldığı yerden devam et', 'Uygulama açılınca yarım kalan işlemler devam eder.') +
    row('startWithWindows', 'Windows ile başlat', 'Bilgisayar açılınca uygulama arka planda başlar.') +
    row('notifications', 'Bildirimler', 'Başarım açılınca ve bir işlem bitince bildirim göster.') +
    `<div class="set-info">
      <b>Oyun ekle</b>
      <div class="row"><input class="input" id="addAppId" inputmode="numeric" placeholder="AppID (mağaza adresindeki sayı)" style="flex:1"><button class="btn" id="addApp">${I.plus}Ekle</button></div>
      <div class="row"><button class="btn sm ghost" id="refreshLib">${I.refresh}Kütüphaneyi yenile</button></div>
    </div>
    <div class="set-info">
      <b>Yedekleme</b>
      <span class="set-desc">Planlarını, oturumlarını ve ayarlarını bir dosyaya kaydet ya da başka bir kurulumdan aktar.</span>
      <div class="row"><button class="btn sm" id="exportData">${I.download}Dışa aktar</button><button class="btn sm" id="importData">${I.upload}İçe aktar</button></div>
    </div>
    <div class="set-info">
      <div><b>Steam API:</b> ${esc(st.dllStatus || '—')}</div>
      ${st.dllSource ? `<div class="muted" style="margin-top:4px">Kaynak: ${esc(st.dllSource)}</div>` : ''}
      <div style="margin-top:8px"><b>Steam:</b> ${esc(st.steamPath || 'bulunamadı')}</div>
      <div style="margin-top:4px"><b>Veri klasörü:</b> ${esc(st.dataDir || '')}</div>
      <div class="row"><button class="btn sm" id="rescanDll">${I.refresh}Steam API'yi yeniden tara</button><button class="btn sm ghost" id="openData">Veri klasörünü aç</button></div>
    </div>
    <p class="muted" style="margin:14px 0 0;font-size:12px">LR Steam Manager ${esc(st.version || '')}</p>`;
}

$('#settingsModal').addEventListener('click', async e => {
  const m = $('#settingsModal');
  if (e.target === m || e.target.closest('[data-close]')) { m.hidden = true; return; }
  const row = e.target.closest('.set-row');
  if (row) {
    const k = row.dataset.key;
    try { settings = await api('/settings', 'POST', { [k]: !settings[k] }); render(); } catch (err) { toast(err.message, 'err'); }
    return;
  }
  if (e.target.closest('#addApp')) {
    const id = parseInt($('#addAppId').value, 10);
    if (!id) { toast('Geçerli bir AppID gir', 'err'); return; }
    try { await api('/games/add', 'POST', { appid: id }); await loadGames(false); toast('Oyun eklendi', 'ok'); $('#addAppId').value = ''; }
    catch (err) { toast(err.message, 'err'); }
    return;
  }
  if (e.target.closest('#refreshLib')) { await loadGames(true); toast('Kütüphane yenilendi', 'ok'); return; }
  if (e.target.closest('#rescanDll')) {
    const b = e.target.closest('#rescanDll');
    b.disabled = true; b.textContent = 'Taranıyor…';
    try {
      store.status = await api('/dll/rescan', 'POST', {});
      toast(store.status.dllReady ? 'Steam API hazır' : store.status.dllStatus, store.status.dllReady ? 'ok' : 'err');
    } catch (err) { toast(err.message, 'err'); }
    await loadStatus();
    render();
    return;
  }
  if (e.target.closest('#openData')) api('/open-data', 'POST', {});
  if (e.target.closest('#exportData')) { exportData(e.target.closest('#exportData')); return; }
  if (e.target.closest('#importData')) { importData(e.target.closest('#importData')); return; }
});
document.addEventListener('keydown', e => { if (e.key === 'Escape' && $('#confirmModal').hidden) $('#settingsModal').hidden = true; });

/* ---------------- backup ---------------- */
// The file dialog is shown by the app itself; the request waits until the user picks a file or cancels.
async function busy(btn, fn) {
  btn.disabled = true;
  try { await fn(); } catch (err) { toast(err.message, 'err'); }
  btn.disabled = false;
}

function exportData(btn) {
  return busy(btn, async () => {
    const drafts = {};
    try {
      for (let i = 0; i < localStorage.length; i++) {
        const k = localStorage.key(i);
        if (DRAFT_KEY.test(k)) drafts[k] = localStorage.getItem(k);
      }
    } catch (e) { }
    const r = await api('/backup/export', 'POST', { drafts });
    if (!r.cancelled) toast(`Yedek kaydedildi: ${r.file}`, 'ok');
  });
}

async function importData(btn) {
  const ok = await confirmBox('Yedek içe aktarılsın mı?',
    'Yedekteki planlar ve oturumlar mevcutlara eklenir, ayarların yedektekilerle değiştirilir.', 'Dosya seç');
  if (!ok) return;
  return busy(btn, async () => {
    const r = await api('/backup/import', 'POST', {});
    if (r.cancelled) return;
    Object.entries(r.drafts || {}).forEach(([k, v]) => { if (DRAFT_KEY.test(k)) try { localStorage.setItem(k, v); } catch (e) { } });
    settings = await api('/settings');
    render();
    loadSims();
    loadGames(true);
    const added = [r.plans && `${r.plans} plan`, r.sessions && `${r.sessions} oturum`].filter(Boolean);
    let msg = added.length ? `${added.join(' ve ')} içe aktarıldı.` : r.skipped ? 'Yedekteki kayıtlar zaten mevcut.' : 'Yedekte plan veya oturum yok.';
    if (r.paused) msg += ' Devam edenler duraklatıldı, istediğinde sürdürebilirsin.';
    toast(msg + ' Ayarlar güncellendi.', 'ok');
  });
}
