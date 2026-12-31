'use strict';
const $ = s => document.querySelector(s);

// The plant: sunlight first, then batteries, then engines. Limits in watts, as in the mod.
const limits = {solar: 1800, battery: 2400, engine: 3000}, board = $('#board'), watts = n => n.toLocaleString('en-US') + ' W';
function dispatch() {
  const load = +$('#load').value, night = board.elements.time.value === 'night';
  let left = load;
  const use = {};
  for (const [name, most] of Object.entries(limits)) {
    use[name] = Math.min(left, name === 'solar' && night ? 0 : most);
    left -= use[name];
    const row = board.querySelector(`[data-source=${name}]`);
    row.querySelector('.watts').textContent = name === 'solar' && night ? 'No sun' : `${watts(use[name])} of ${watts(most)}`;
    row.querySelector('i').style.transform = `scaleX(${use[name] / most})`;
    row.classList.toggle('off', !use[name]);
  }
  $('#loadText').textContent = watts(load);
  const spare = night ? 0 : limits.solar - use.solar;
  $('#verdict').textContent = !load ? (night ? 'Nothing is switched on.' : 'Nothing is switched on, so all the sunlight charges the batteries.') : use.engine ? 'The engines are running and burning gasoline to cover the rest.'
    : use.battery ? 'Batteries cover the gap. The engines wait and burn nothing.'
    : spare ? `Sunlight covers everything. The other ${watts(spare)} charges the batteries.`
    : 'Sunlight covers everything, with nothing to spare.';
}
board.addEventListener('input', dispatch);
board.addEventListener('submit', e => e.preventDefault());
dispatch();

// Snow: eight photos from one camera. The two nearest the slider are blended.
const frames = $('#frames'), snow = $('#snow'), winter = $('#winter'), pictures = [frames.querySelector('img')];
function fall() {
  const at = +snow.value;
  pictures.forEach((p, i) => { p.style.opacity = i === 0 ? 1 : Math.min(1, Math.max(0, at - i + 1)); });
  winter.style.setProperty('--snow', at / 7);
  winter.style.setProperty('--ink', at > 3.4 ? '#14201a' : '#f0e8d0');
  snow.setAttribute('aria-valuetext', ['No snow', 'First flakes settle', 'A few patches', 'Patches spread', 'Half covered', 'Mostly covered', 'Thin gaps left', 'Deep winter'][Math.round(at)]);
}
function gather() {
  for (let i = 1; i < 8; i++) {
    const p = new Image(1600, 863); p.alt = ''; p.style.opacity = 0; p.src = `media/snow${i}.webp`;
    frames.append(p); pictures.push(p);
  }
  fall();
}
snow.addEventListener('input', fall);
fall();
// Load the rest shortly before the forest scrolls into view.
new IntersectionObserver((seen, o) => { if (seen.some(s => s.isIntersecting)) { o.disconnect(); gather(); } }, {rootMargin: '900px'}).observe(winter);

// One machine runs at a time.
let running = null;
function stop() { if (!running) return; running.audio.pause(); running.b.textContent = 'Start it'; running.b.setAttribute('aria-pressed', 'false'); running.b.closest('li').classList.remove('running'); running = null; }
document.querySelectorAll('[data-sound]').forEach(b => {
  b.setAttribute('aria-pressed', 'false');
  b.setAttribute('aria-label', `Hear the ${b.closest('li').querySelector('h3').textContent.toLowerCase()}`);
  b.addEventListener('click', () => {
    const again = running && running.b === b; stop(); if (again) return;
    const audio = new Audio(`media/${b.dataset.sound}.mp3`); audio.volume = .7;
    running = {audio, b}; b.textContent = 'Stop it'; b.setAttribute('aria-pressed', 'true'); b.closest('li').classList.add('running');
    audio.addEventListener('ended', stop);
    audio.play().catch(stop);
  });
});
