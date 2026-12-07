// Working prototype of the Settings and Customisation concepts. Not app code.
// ?c=A|B|C  &p=settings|custom  &sec=<section id>  &theme=<preset name>  &measure  &test
const Q = new URLSearchParams(location.search), $ = s => document.querySelector(s);
const C = (Q.get('c') || 'A').toUpperCase();
const clone = o => JSON.parse(JSON.stringify(o)), ic = g => `<i aria-hidden="true">${g}</i>`;
const DEF = { display: 'Display 1 · 2560×1440', quality: 'Balanced', fps: '60', gaming: 'Automatic', excluded: '', mic: true, vgame: 100, vmic: 100, vdisc: 100,
  signin: false, recopen: false, channel: 'Preview', upcheck: true, updown: false, uppause: true,
  theme: 'Breadify', mode: 'Dark', accent: '#45d07a', canvasOn: false, canvas: '#0b0d10', font: 'Theme default', anim: false, welcome: true,
  ishow: true, iedge: 'Edge', istyle: 'Toast edge', ipal: '', ishape: 'EdgeTab', irot: 0, iop: 60, isize: 100, ibg: '#080808', iwave: '#e2b36f', idot: '#48d17a', wave: true, pulse: true, notice: true,
  peton: true, petanim: true, petfs: false, petsize: 'S', petf: 'All', pet: 'Follow theme', petpose: 'Idle',
  hmode: 'Desktop', hpre: 'Balanced', widget: 'Recent clips', hidden: [], full: ['Recent clips'], order: ['Recent clips', 'Breadclip stats', 'Audio devices', 'Specs'],
  snd: true, cue: 'Arcade', cuevol: 45 };
// Capture and audio changes restart the replay buffer, so they wait for Apply as they do today.
const PENDING = ['display', 'quality', 'fps', 'mic', 'vgame', 'vmic', 'vdisc'];
let S = clone(DEF), applied = clone(DEF), U = { page: Q.get('p') || 'settings', sec: Q.get('sec'), find: '', msg: '', all: {} };

const seg = (k, o) => `<div class="seg" role="group">${o.map(x => `<button class="${S[k] === x ? 'on' : ''}" aria-pressed="${S[k] === x}" data-v="${k}|${x}" data-k="${k}${x}">${x}</button>`).join('')}</div>`;
const sel = (k, o, label) => `<select data-s="${k}" data-k="${k}" aria-label="${label}">${o.map(x => `<option ${S[k] === x ? 'selected' : ''}>${x}</option>`).join('')}</select>`;
const sld = (k, min, max, u, label) => `<div class="sl"><input type="range" min="${min}" max="${max}" value="${S[k]}" data-r="${k}" data-k="${k}" aria-label="${label}"><input type="text" style="padding:0 7px" value="${S[k]}${u}" data-n="${k}" data-k="n${k}" aria-label="${label} value"></div>`;
const btn = (a, l, g = '', c = '') => `<button class="b ${c}" data-a="${a}" data-k="${a}${l}" ${/\bic\b/.test(c) ? `aria-label="${l}" title="${l}"` : ''}>${g ? ic(g) : ''}${/\bic\b/.test(c) ? '' : l}</button>`;
const app = (what, l, g, c) => btn('msg|' + what, l, g, c);
const row = (label, ctl, about = '', cls = '') => ({ label, about, html: `<div class="r ${cls}"><div>${label}${about ? `<p>${about}</p>` : ''}</div><div class="ctl">${ctl}</div></div>` });
const tog = (k, label, about = '') => ({ label, about, html: `<div class="r"><div>${label}${about ? `<p>${about}</p>` : ''}</div><div class="ctl"><button class="tg ${S[k] ? 'on' : ''}" role="switch" aria-checked="${S[k]}" aria-label="${label}" data-t="${k}" data-k="${k}"><s></s></button></div></div>` });
const col = (k, label) => row(label, `<input type="color" value="${S[k]}" data-c="${k}" data-k="${k}" aria-label="${label}">`);
const wv = c => `<svg viewBox="0 0 60 10" preserveAspectRatio="none"><path d="M0 5q4-5 8 0t8 0 8 0 8 0 8 0 8 0 8 0" fill="none" stroke="${c}" stroke-width="1.6"/></svg>`;
const ind = (c, shape, wave = true, op = 100, extra = '') => `<span class="ind ${shape}" style="background:${c[0]}${Math.round(op * 2.55).toString(16).padStart(2, '0')};${extra}"><b style="background:${c[2]}"></b>${wave ? wv(c[1]) : ''}</span>`;
const mix = (a, b, n) => `color-mix(in srgb,${a} ${100 - n}%,${b})`;
const swatch = t => `<span class="sw" style="background:${t.canvas}"><span style="background:${mix(t.canvas, t.accent, 35)}"></span><span style="background:${mix(t.canvas, t.light ? '#fff' : '#888', t.light ? 60 : 14)}"><u style="background:${t.accent}"></u></span></span>`;
const petAt = (n, scale = 1) => `<div class="pet" role="img" aria-label="${n} pet" style="background-position-x:${-56 * DATA.pets.indexOf(n)}px;${scale !== 1 ? `transform:scale(${scale});transform-origin:bottom right` : ''}"></div>`;
// A gallery shows the selected item and a first batch, then everything on request.
const gallery = (key, items, width, limit, draw, on, act) => {
  let list = items; const open = U.all[key] || U.find;
  if (!open && items.length > limit) { const cur = items.find(x => on(x)); list = items.slice(0, limit); if (cur && !list.includes(cur)) list = [cur, ...list.slice(0, -1)]; }
  return `<div class="gal" style="--tw:${width}px" role="group">${list.map(x => `<button class="${on(x) ? 'on' : ''}" aria-pressed="${on(x)}" title="${x.name || x}" data-a="${act}|${x.name || x}" data-k="${act}${x.name || x}">${draw(x)}${x.name || x}</button>`).join('')}</div>${items.length > limit && !U.find ? `<button class="b ghost" data-a="all|${key}" data-k="all${key}" aria-expanded="${!!open}">${open ? 'Show fewer' : `Show all ${items.length}`}</button>` : ''}`;
};
const CLUBS = ['Liverpool FC', 'Man City', 'Chelsea', 'Man United', 'Spurs', 'Arsenal'], OBJECTS = ['Toaster'];
const CUES = ['Windows notification', 'Soft chime', 'Pop', 'Arcade', 'Coin pickup', 'Level up', 'Achievement', 'Digital ping', 'Soft click', 'Victory'];

const SECTIONS = {
  settings: () => [
    { id: 'capture', n: 'Capture', g: '', d: 'What is recorded and how it looks.', rows: [
      row('Primary display', sel('display', ['Display 1 · 2560×1440', 'Display 2 · 1080×1920'], 'Primary display') + app('Looks for newly connected displays.', 'Check for displays', '', 'ic')),
      row('Multiple screens', app('Opens the recording screen picker.', 'Choose recording screens…'), 'Record more than one display.'),
      row('Quality', sel('quality', ['Compact', 'Balanced', 'Balanced Plus', 'High', 'Max Quality'], 'Quality'), { Compact: '720p at 4 Mb/s', Balanced: '1080p at 8 Mb/s', 'Balanced Plus': '1080p at 20 Mb/s', High: '1440p at 28 Mb/s. Up to 144 FPS.', 'Max Quality': '4K at 50 Mb/s. Up to 60 FPS.' }[S.quality]),
      row('Frame rate', seg('fps', ['30', '60', '120', '144', '240']), 'Frames per second.', 'auto')] },
    { id: 'gaming', n: 'Gaming Mode', g: '', d: 'Gives games priority over interface effects.', rows: [
      row('Gaming Mode', seg('gaming', ['Off', 'Automatic', 'Always on']), S.gaming === 'Automatic' ? 'Follows the foreground game. No game detected.' : S.gaming === 'Off' ? 'Off. The interface always animates.' : 'Always gives games priority.', 'auto'),
      row('Excluded games', `<input type="text" style="width:230px" value="${S.excluded}" data-x="excluded" data-k="excluded" aria-label="Excluded games" placeholder="game.exe, another.exe">` + app('Exclusions saved.', 'Save'), 'Titles or programs, separated by commas.', 'auto')] },
    { id: 'audio', n: 'Audio', g: '', d: 'Levels apply to new saves.', rows: [
      tog('mic', 'Include microphone in clips'),
      row('Game and apps', sld('vgame', 0, 400, '%', 'Game and apps')), row('My microphone', sld('vmic', 0, 400, '%', 'My microphone')),
      row('Discord', sld('vdisc', 0, 400, '%', 'Discord'), 'Not connected. Start Discord, then apply.'),
      row('Using SteelSeries Sonar?', app('Set your game to Sonar Gaming, then choose Sonar Microphone as the input.', 'Set up separate audio'), 'Keep your microphone apart from game sound.')] },
    { id: 'storage', n: 'Storage', g: '', d: 'Existing clips stay where they are.', rows: [
      row('Clips folder', `<span class="path">Videos\\Bread Clip</span>${app('Opens the folder picker.', 'Change…')}${app('Opens the clips folder.', 'Open')}`, 'New clips are saved here.', 'auto')] },
    { id: 'keys', n: 'Shortcuts', g: '', d: 'Work while you are in a game.', rows: [
      row('Save replay', app('Press the new shortcut.', 'Alt+S', ''), 'Ctrl+Alt+F2 to F6 save 1 to 5 minutes.'),
      row('Mark a highlight', app('Press the new shortcut.', 'Ctrl+Alt+M', '') + app('Highlight marked.', 'Mark now'), 'Find marked moments later in the editor.')] },
    { id: 'startup', n: 'Startup', g: '', d: 'What happens when Windows or Bread Clip starts.', rows: [
      tog('signin', 'Start Bread Clip when I sign in', 'Opens quietly in the system tray.'), tog('recopen', 'Start recording when I open Bread Clip')] },
    { id: 'updates', n: 'Updates', g: '', d: 'Bread Clip 0.345.0', rows: [
      row('Bread Clip is up to date', app('Checks for updates.', 'Check now') + app('Opens release history.', 'History'), 'Checked just now.'),
      row('Release channel', sel('channel', ['Stable', 'Preview'], 'Release channel')), tog('upcheck', 'Check when Bread Clip opens'), tog('updown', 'Download in the background'), tog('uppause', 'Pause updates while gaming')] }],
  custom: () => [
    { id: 'theme', n: 'Theme', g: '', d: 'Colours and type for the whole app.', keys: ['theme', 'mode', 'accent', 'canvasOn', 'canvas', 'font'], rows: [
      row('Dark themes', gallery('dark', DATA.themes.filter(t => !t.light), 118, 99, swatch, t => S.theme === t.name, 'theme'), '', 'wide'),
      row('Light themes', gallery('light', DATA.themes.filter(t => t.light), 118, 99, swatch, t => S.theme === t.name, 'theme'), '', 'wide'),
      row('Interface font', sel('font', DATA.fonts, 'Interface font')), row('Appearance', seg('mode', ['Dark', 'Light'])), col('accent', 'Accent colour'),
      tog('canvasOn', 'Use a custom canvas colour'), ...(S.canvasOn ? [col('canvas', 'Canvas colour')] : [])] },
    { id: 'indicator', n: 'Indicator', g: '', d: 'The small tab shown while recording.', keys: Object.keys(DEF).filter(k => /^i(show|edge|style|pal|shape|rot|op|size|bg|wave|dot)$|^(wave|pulse|notice)$/.test(k)), rows: [
      tog('ishow', 'Show on-screen indicator'),
      row('Placement', seg('iedge', ['Edge', 'Floating', 'Vertical', 'Focus']) + btn('recentre', 'Recentre'), 'Drag it in the preview to fine-tune.', 'auto'),
      row('Style', gallery('styles', DATA.styles, 104, 8, x => ind(x.colours, x.shape, x.wave), x => S.istyle === x.name, 'istyle'), '', 'wide'),
      row('Colours', gallery('pal', DATA.palettes, 84, 8, x => `<span class="dots">${x.colours.map(c => `<b style="background:${c}"></b>`).join('')}</span>`, x => S.ipal === x.name, 'ipal'), '', 'wide'),
      row('Shape', sel('ishape', ['EdgeTab', 'Pill'], 'Shape').replace('EdgeTab<', 'Edge tab<').replace('<option selected>Edge', '<option value="EdgeTab" selected>Edge').replace('<option >Edge', '<option value="EdgeTab">Edge')),
      row('Size', sld('isize', 75, 150, '%', 'Size')), row('Opacity', sld('iop', 20, 100, '%', 'Opacity')), row('Rotation', sld('irot', -180, 180, '°', 'Rotation')),
      col('ibg', 'Background'), col('iwave', 'Waveform'), col('idot', 'Recording dot'),
      tog('wave', 'Show audio waveform'), tog('pulse', 'Pulse recording dot'), tog('notice', 'Animate saved-clip notice')] },
    { id: 'pet', n: 'Desktop pet', g: '', d: 'A small companion on your desktop.', keys: ['peton', 'petanim', 'petfs', 'petsize', 'petf', 'pet', 'petpose'], rows: [
      tog('peton', 'Show desktop pet'),
      row('Choose a pet', seg('petf', ['All', 'Themes', 'Clubs', 'Objects']) + gallery('pets', DATA.pets.filter(p => S.petf === 'All' || (S.petf === 'Clubs' ? CLUBS.includes(p) : S.petf === 'Objects' ? OBJECTS.includes(p) : !CLUBS.includes(p) && !OBJECTS.includes(p))), 84, 8, p => petAt(p), p => S.pet === p, 'pet'), '', 'wide'),
      row('Size', seg('petsize', ['S', 'M', 'L']) + app('Pet moved back to its starting place.', 'Reset position')), row('Preview pose', seg('petpose', ['Idle', 'Run'])),
      tog('petanim', 'Pet animations', 'Blinks, sprints and football kicks.'), tog('petfs', 'Hide in fullscreen')] },
    { id: 'home', n: 'Home layout', g: '', d: 'Hiding a widget never deletes clips.', keys: ['hmode', 'hpre', 'widget', 'hidden', 'full', 'order'], rows: [
      row('Layout', seg('hpre', ['Balanced', 'Library first', 'Control room']), '', 'auto'), row('Preview as', seg('hmode', ['Desktop', 'Compact'])),
      row('Widgets', `<div class="home">${S.order.map(w => `<button class="${S.full.includes(w) ? 'big' : ''} ${S.widget === w ? 'on' : ''} ${S.hidden.includes(w) ? 'hid' : ''}" aria-pressed="${S.widget === w}" data-v="widget|${w}" data-k="w${w}">${w}</button>`).join('')}</div>`, 'Select one to change it.', 'wide ' + (S.hmode === 'Compact' ? 'compact' : '')),
      row(S.widget, btn('hide', S.hidden.includes(S.widget) ? 'Show' : 'Hide') + btn('full', S.full.includes(S.widget) ? 'Normal width' : 'Full row') + btn('mv|-1', 'Move earlier', '', 'ic') + btn('mv|1', 'Move later', '', 'ic'), '', 'auto'),
      row('Arrange directly', app('Opens Home in arrange mode.', 'Arrange on Home'))] },
    { id: 'sound', n: 'Save sound', g: '', d: 'Plays when a clip is saved.', keys: ['snd', 'cue', 'cuevol'], rows: [
      tog('snd', 'Play a sound when a clip saves'), row('Sound', sel('cue', CUES, 'Sound') + app('Plays the chosen sound.', 'Preview', '', 'ic') + app('Stops the sound.', 'Stop', '', 'ic')),
      row('Volume', sld('cuevol', 0, 400, '%', 'Volume')), row('Your own sound', app('Opens a WAV, MP3 or M4A picker.', 'Import sound…'), 'WAV, MP3 or M4A, up to 8 seconds.')] },
    { id: 'motion', n: 'Motion', g: '', d: 'Follows Windows by default.', keys: ['anim', 'welcome'], rows: [
      tog('anim', 'Animate even when Windows turns animations off', 'Contrast themes still use reduced motion.'), tog('welcome', 'Show welcome when I open the app'), row('Welcome animation', app('Plays the welcome animation.', 'Preview', ''))] }],
};

function preview() {
  const t = DATA.themes.find(x => x.name === S.theme), canvas = S.canvasOn ? S.canvas : t.canvas, light = S.mode === 'Light', card = mix(canvas, light ? '#fff' : '#888', light ? 70 : 12);
  const pet = S.pet === 'Follow theme' ? DATA.pets.find(p => p.toLowerCase() === S.theme.toLowerCase()) : S.pet;
  const place = { Edge: 'top:0', Floating: 'top:4%', Vertical: 'top:45%;left:94%', Focus: 'top:0;left:86%' }[S.iedge];
  return `<div class="pv ${S.peton ? '' : 'off'}" role="img" aria-label="Live preview: ${S.theme} theme, ${S.istyle} indicator, ${pet} pet"><div class="win" style="background:${canvas};color:${light ? '#1d1f23' : '#f5f6f7'}"><div style="background:${mix(canvas, S.accent, 12)}"></div><div><h3>Home</h3>${[0, 1].map(i => `<div class="card" style="background:${card}"><i style="background:${i ? '#8888' : S.accent}"></i></div>`).join('')}</div></div>
  ${S.ishow ? ind([S.ibg, S.iwave, S.idot], S.ishape, S.wave, S.iop, `${place};transform:translateX(-50%) rotate(${S.irot + (S.iedge === 'Vertical' ? 90 : 0)}deg) scale(${S.isize / 100})`) : ''}${petAt(pet, { S: 1, M: 1.3, L: 1.6 }[S.petsize])}</div>`;
}
const title = (s, icon = true) => `<h2 class="gt">${icon ? ic(s.g) : ''}${s.n}${s.keys && s.keys.some(k => JSON.stringify(S[k]) !== JSON.stringify(DEF[k])) ? btn('reset|' + s.id, 'Reset', '', 'ghost') : ''}</h2>`;
const body = s => s.rows.map(r => r.html).join('');

function page() {
  const list = SECTIONS[U.page](), custom = U.page === 'custom';
  if (C === 'A') {
    // Small settings groups share a category so no page holds only one or two rows.
    const cats = custom ? list.map(x => ({ ...x, parts: [x] })) : [['Recording', 'capture', 'gaming'], ['Audio', 'audio'], ['General', 'startup', 'storage', 'keys'], ['Updates', 'updates']].map(([n, ...ids]) => { const parts = ids.map(i => list.find(x => x.id === i)); return { ...parts[0], n, g: n === 'General' ? '' : parts[0].g, parts }; });
    const s = cats.find(x => x.parts.some(y => y.id === U.sec)) || cats[0];
    return `<div class="cats" role="tablist" aria-orientation="vertical">${cats.map(x => `<button role="tab" aria-selected="${x === s}" class="${x === s ? 'on' : ''}" data-a="sec|${x.id}" data-k="sec${x.id}">${ic(x.g)}${x.n}</button>`).join('')}</div>${custom ? `<div class="side" style="order:3">${preview()}<p class="note" style="margin-top:8px">Changes save automatically. Recording keeps running.</p></div>` : ''}<div class="scroll"><div>${s.parts.map(x => title(x, false) + body(x)).join('')}</div></div>`;
  }
  if (C === 'B') return `<div class="scroll"><div class="cards">${custom ? `<section class="card0" style="padding:12px"><h2 class="gt" style="margin-bottom:8px">Preview</h2>${preview()}</section>` : ''}${list.map(s => `<section class="card0" id="${s.id}">${title(s)}${body(s)}</section>`).join('')}</div></div>`;
  // C: Settings and Customisation become one searchable page.
  const every = [...SECTIONS.settings(), ...SECTIONS.custom()], f = U.find.toLowerCase();
  const shown = every.map(s => ({ ...s, rows: f && !s.n.toLowerCase().includes(f) ? s.rows.filter(r => `${r.label} ${r.about}`.toLowerCase().includes(f)) : s.rows })).filter(s => s.rows.length);
  return `<div class="jump">${every.map(s => `<button class="${s.id === U.sec ? 'on' : ''}" data-a="jump|${s.id}" data-k="jump${s.id}">${s.n}</button>`).join('')}</div><div class="scroll">${shown.map(s => `<section class="sec" id="${s.id}"><div>${title(s, false)}<p>${s.d}</p></div><div>${['theme', 'indicator', 'pet'].includes(s.id) && !f ? preview() : ''}${body(s)}</div></section>`).join('') || '<p class="note">No settings match. Try another word.</p>'}</div>`;
}
const pending = () => PENDING.some(k => S[k] !== applied[k]);
function render() {
  const key = document.activeElement?.dataset?.k, caret = document.activeElement?.selectionStart, y = $('.scroll')?.scrollTop || 0;
  const t = DATA.themes.find(x => x.name === S.theme);
  document.documentElement.dataset.theme = S.mode === 'Light' ? 'light' : '';
  document.documentElement.style.cssText = `--accent:${S.accent};--bg:${S.canvasOn ? S.canvas : t.canvas};--on:${S.mode === 'Light' ? '#fff' : '#07130b'}`
    + (S.theme === 'Breadify' ? '' : `;--surface:${mix(t.canvas, S.mode === 'Light' ? '#fff' : '#999', S.mode === 'Light' ? 75 : 8)};--raised:${mix(t.canvas, S.mode === 'Light' ? '#000' : '#999', S.mode === 'Light' ? 6 : 15)};--sel:${mix(t.canvas, S.accent, 16)}`);
  document.body.className = `${C} ${U.page === 'custom' ? 'custom' : ''}`;
  $('nav').innerHTML = [['', '', 'Home'], ['', '', 'Clips'], ['settings', '', C === 'C' ? 'Preferences' : 'Settings'], ...(C === 'C' ? [] : [['custom', '', 'Customisation']])].map(([p, g, n]) => p ? `<button class="${U.page === p || C === 'C' ? 'on' : ''}" aria-label="${n}" title="${n}" data-a="page|${p}" data-k="page${p}">${ic(g)}</button>` : `<span title="${n}">${ic(g)}</span>`).join('') + `<span>${ic('')}</span>`;
  $('header').innerHTML = `<h1>${C === 'C' ? 'Preferences' : U.page === 'custom' ? 'Customisation' : 'Settings'}</h1><span class="sp"></span>${C === 'C' ? `<input type="search" placeholder="Search settings" aria-label="Search settings" value="${U.find}" data-k="find" id="find">` : ''}${U.page === 'custom' || C === 'C' ? btn('resetall', 'Reset customisation', '', 'ghost') : ''}`;
  $('#page').innerHTML = page();
  $('#apply').innerHTML = pending() ? `<span>Applying capture or audio changes clears unsaved replay history.</span><span class="sp"></span>${btn('discard', 'Discard')}${btn('apply', 'Apply changes', '', 'pri')}` : U.msg ? `<span role="status">${U.msg}</span>` : '';
  if ($('.scroll')) $('.scroll').scrollTop = y;
  const el = key && document.querySelector(`[data-k="${CSS.escape(key)}"]`);
  if (el) { el.focus({ preventScroll: true }); if (el.id === 'find') el.setSelectionRange(caret, caret); }
}
const ACT = {
  page(x) { U.page = x; U.sec = null; }, sec(x) { U.sec = x; if ($('.scroll')) $('.scroll').scrollTop = 0; }, msg(x) { U.msg = x; }, all(x) { U.all[x] = !U.all[x]; },
  jump(x) { U.find = ''; U.sec = x; render(); $('.scroll').scrollTop = $('#' + x).offsetTop - $('.scroll').offsetTop; },
  theme(x) { const t = DATA.themes.find(y => y.name === x); Object.assign(S, { theme: x, accent: t.accent, canvas: t.canvas, canvasOn: false, mode: t.light ? 'Light' : 'Dark' }); },
  istyle(x) { const s = DATA.styles.find(y => y.name === x); Object.assign(S, { istyle: x, ipal: '', ishape: s.shape, ibg: s.colours[0], iwave: s.colours[1], idot: s.colours[2], iop: s.opacity, wave: s.wave }); },
  ipal(x) { const p = DATA.palettes.find(y => y.name === x); Object.assign(S, { ipal: x, ibg: p.colours[0], iwave: p.colours[1], idot: p.colours[2] }); },
  pet(x) { S.pet = x; }, recentre() { S.iedge = 'Edge'; },
  hide() { S.hidden = S.hidden.includes(S.widget) ? S.hidden.filter(x => x !== S.widget) : [...S.hidden, S.widget]; }, full() { S.full = S.full.includes(S.widget) ? S.full.filter(x => x !== S.widget) : [...S.full, S.widget]; },
  mv(d) { const i = S.order.indexOf(S.widget), j = Math.min(3, Math.max(0, i + +d)); S.order.splice(j, 0, S.order.splice(i, 1)[0]); },
  reset(id) { for (const k of SECTIONS.custom().find(s => s.id === id).keys) S[k] = clone(DEF[k]); }, resetall() { for (const s of SECTIONS.custom()) for (const k of s.keys) S[k] = clone(DEF[k]); U.msg = 'Customisation reset.'; },
  apply() { applied = clone(S); U.msg = 'Changes applied.'; }, discard() { for (const k of PENDING) S[k] = applied[k]; },
};
document.addEventListener('click', e => {
  const b = e.target.closest('[data-a],[data-t],[data-v]'); if (!b) return; const d = b.dataset; U.msg = '';
  if (d.a) { const [n, x] = d.a.split('|'); ACT[n](x); } else if (d.t) S[d.t] = !S[d.t]; else { const [k, v] = d.v.split('|'); S[k] = v; }
  render();
});
document.addEventListener('input', e => {
  if (e.target.id === 'find') { U.find = e.target.value; return render(); }
  const k = e.target.dataset.r || e.target.dataset.c; if (!k) return;
  S[k] = e.target.dataset.r ? +e.target.value : e.target.value;
  if (e.target.dataset.r) { const n = $(`[data-n="${k}"]`); n.value = e.target.value + n.value.replace(/[-\d.]/g, ''); }
  document.querySelectorAll('.pv').forEach(p => { p.outerHTML = preview(); });
});
document.addEventListener('change', e => {
  const d = e.target.dataset;
  if (d.s) S[d.s] = e.target.value; else if (d.x) S[d.x] = e.target.value.replace(/[<>"&]/g, '');
  else if (d.n) { const v = parseFloat(e.target.value), r = $(`[data-r="${d.n}"]`); if (!isNaN(v)) S[d.n] = Math.min(+r.max, Math.max(+r.min, v)); }
  render();
});
document.addEventListener('keydown', e => {
  const step = { ArrowDown: 1, ArrowUp: -1 }[e.key];
  if (step && e.target.closest('.cats')) { e.preventDefault(); const b = [...document.querySelectorAll('.cats button')]; b[(b.indexOf(e.target) + step + b.length) % b.length].focus(); }
  else if (C === 'C' && e.ctrlKey && e.key.toLowerCase() === 'f') { e.preventDefault(); $('#find').focus(); }
});

$('#app').innerHTML = '<nav></nav><main><header></header><div id="page"></div><div id="apply"></div></main><footer><span>Recording off</span><span>Alt+S saves replay</span><b>60 FPS · Balanced</b></footer>';
if (Q.get('theme')) ACT.theme(Q.get('theme'));
render();
if (C === 'C' && (U.sec || U.page === 'custom')) { ACT.jump(U.sec || 'theme'); }

const clipped = () => [...document.querySelectorAll('#page .r, #page .ctl, #page .gal button, .scroll, header')].filter(x => x.scrollWidth > x.clientWidth + 1).map(x => x.className + ': ' + x.textContent.trim().slice(0, 30));
if (Q.has('measure')) { const s = $('.scroll'); document.body.dataset.measure = JSON.stringify({ c: C, p: U.page, w: innerWidth, h: innerHeight, visible: s.clientHeight, content: s.scrollHeight, clipped: clipped() }); }
if (Q.has('test')) {
  const fails = []; let n = 0; const ok = (name, pass) => { n++; if (!pass) fails.push(name); };
  // Every control key must be reachable somewhere in the concept.
  const seen = new Set(), scan = () => document.querySelectorAll('#page [data-k]').forEach(x => { const d = x.dataset; [d.t, d.s, d.r, d.c, d.x, d.v?.split('|')[0], d.a?.split('|')[0]].forEach(k => k && seen.add(k)); });
  S.canvasOn = true;
  for (const p of ['settings', 'custom']) for (const s of SECTIONS[p]()) { U.page = p; U.sec = s.id; render(); scan(); ok(`${p}/${s.id} fits`, !clipped().length); }
  S.canvasOn = false;
  for (const k of [...Object.keys(DEF).filter(k => !['hidden', 'full', 'order'].includes(k)), 'hide', 'full', 'mv', 'recentre']) ok('reachable: ' + k, seen.has(k));
  S.fps = '120'; render(); ok('capture change waits for Apply', !!$('[data-a="apply"]') && applied.fps === '60'); $('[data-a="apply"]').click(); ok('apply', applied.fps === '120' && !$('[data-a="apply"]'));
  S.quality = 'High'; render(); $('[data-a="discard"]').click(); ok('discard', S.quality === 'Balanced');
  ACT.theme('Matcha'); ok('theme preset', S.mode === 'Light'); ACT.reset('theme'); ok('section reset', S.theme === 'Breadify'); S.fps = '120'; S.cue = 'Pop'; ACT.resetall(); ok('reset leaves settings alone', S.cue === 'Arcade' && S.fps === '120');
  if (C === 'C') { U.find = 'opacity'; render(); ok('search narrows', document.querySelectorAll('.r').length === 1); U.find = ''; }
  document.body.dataset.test = JSON.stringify({ c: C, w: innerWidth, checks: n, fails });
}
