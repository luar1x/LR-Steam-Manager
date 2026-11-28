// App shell: hash router. The main menu is the hub; every section has its own back button.
import { $, startPolling } from './core.js';
import home from './home.js';
import achievements from './achievements.js';
import gametime from './gametime.js';
import plan from './plan.js';
import './settings.js';

const views = { home, achievements, time: gametime, plan };
let current = null;

function parse() {
  const parts = location.hash.replace(/^#\/?/, '').split('/').filter(Boolean);
  const name = views[parts[0]] ? parts[0] : 'home';
  return { name, params: parts.slice(1) };
}

function route() {
  const { name, params } = parse();
  if (current && current.unmount) current.unmount();
  const el = $('#view');
  el.innerHTML = '';
  current = views[name];
  current.mount(el, params);
  window.scrollTo(0, 0);
}

window.addEventListener('hashchange', route);
document.addEventListener('keydown', e => {
  if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'f') {
    const s = $('#view input[data-q]');
    if (s) { e.preventDefault(); s.focus(); s.select(); }
  }
  // Alt+← works like the back button
  if (e.altKey && e.key === 'ArrowLeft') {
    const b = $('#view [data-back-btn]');
    if (b) { e.preventDefault(); b.click(); }
  }
});

// Window not in focus: endless decorative animations pause (see html.idle in app.css).
const idle = () => document.documentElement.classList.toggle('idle', !document.hasFocus());
window.addEventListener('focus', idle);
window.addEventListener('blur', idle);
idle();

route();
startPolling();
