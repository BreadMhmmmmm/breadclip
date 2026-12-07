// Working prototype of the three editing pane concepts. Not app code.
// ?c=A|B|C  &s=default|active|advanced|small  &theme=light  &measure
const Q = new URLSearchParams(location.search), $ = s => document.querySelector(s), D = 24.6;
const C = (Q.get('c') || 'A').toUpperCase(), st = Q.get('s') || 'default';
const clone = o => JSON.parse(JSON.stringify(o));

let S = { aspect: 'Original', cx: 50, mag: 100, start: 0, end: D,
  zooms: [{ a: 6, b: 9.5, amt: 160, fi: true, fo: true, fx: 62, fy: 60 }], speeds: [], filters: [], sfx: [], marks: [12.4],
  vol: 100, game: 100, mic: 120, disc: 80, mgame: false, mmic: false, mdisc: false, duck: true, dpct: 35, lim: true,
  cap: false, spk: true, bef: 5, aft: 3, snd: 'Pop' };
const initial = clone(S);
let H = [], R = [];
const U = { tool: C === 'A' ? null : 'frame', i: 0, adv: false, right: false, col: false, ph: 8, play: false, pop: null, focus: false, msg: '',
  tracks: { zooms: 1, speeds: 0, filters: 0, audio: 1, sfx: 0 } };

const I = { frame: '', trim: '', zoom: '', speed: '', look: '', marks: '', audio: '', sfx: '', cap: '' };
const N = { frame: 'Crop', trim: 'Trim', zoom: 'Zoom', speed: 'Speed', look: 'Filters', marks: 'Highlights', audio: 'Audio mix', sfx: 'Sounds', cap: 'Captions' };
const toolLane = { zoom: 'zooms', speed: 'speeds', look: 'filters', sfx: 'sfx' };
const laneTool = { zooms: 'zoom', speeds: 'speed', filters: 'look', sfx: 'sfx' };
const GROUPS = [['Video', ['frame', 'trim', 'zoom', 'speed', 'look', 'marks']], ['Audio', ['audio', 'sfx']], ['Captions', ['cap']]];
const TRACKS = [['zooms', 'Zoom', 'zoom'], ['speeds', 'Speed', 'speed'], ['filters', 'Filters', 'filter'], ['audio', 'Audio', 'audio'], ['sfx', 'Sounds', 'sound']];
const LOOK = { Original: 'none', Mono: 'grayscale(1)', Cinema: 'contrast(1.15) saturate(.8) sepia(.12)', Vivid: 'saturate(1.7)', 'Soft film': 'contrast(.85) brightness(1.08)',
  Noir: 'grayscale(1) contrast(1.5)', Golden: 'sepia(.45) saturate(1.3)', Frost: 'hue-rotate(-25deg) brightness(1.08)', Neon: 'saturate(2) hue-rotate(25deg)' };

const t = s => `${Math.floor(s / 60)}:${(s % 60).toFixed(2).padStart(5, '0')}`;
const ic = g => `<i aria-hidden="true">${g}</i>`;
const get = p => p.split('.').reduce((o, k) => o?.[k], S);
const set = (p, v) => { const k = p.split('.'), l = k.pop(); k.reduce((o, x) => o[x], S)[l] = v; };
const push = b => { H.push(b || clone(S)); R = []; };

// Controls
const btn = (a, label, glyph = '', cls = '', extra = '') => {
  const icon = /\bic\b/.test(cls);
  return `<button class="b ${cls}" data-a="${a}" data-k="${a}" ${extra} ${icon ? `aria-label="${label}" title="${label}"` : ''}>${glyph ? ic(glyph) : ''}${icon ? '' : label}</button>`;
};
const sl = (p, label, min, max, unit = '%', mute) => `<div class="f sl ${mute ? 'm' : label ? 'n' : ''}">${label ? `<span>${label}</span>` : ''}
  <input type="range" min="${min}" max="${max}" value="${get(p)}" data-p="${p}" data-k="r${p}" aria-label="${label || 'Amount'}">
  <input type="text" value="${get(p)}${unit}" data-n="${p}" data-k="n${p}" aria-label="${label || 'Amount'} value">
  ${mute ? `<button class="b ic ghost" style="width:28px" data-t="${mute}" data-k="${mute}" aria-label="Mute ${label}" aria-pressed="${get(mute)}">${ic(get(mute) ? '' : '')}</button>` : ''}</div>`;
const tg = (p, label) => `<button class="tg f ${get(p) ? 'on' : ''}" role="switch" aria-checked="${!!get(p)}" data-t="${p}" data-k="t${p}"><span>${label}</span><s></s></button>`;
const seg = (p, options) => `<div class="seg f" role="group">${options.map(x => `<button class="${get(p) === x ? 'on' : ''}" aria-pressed="${get(p) === x}" data-v="${p}|${x}" data-k="v${p}${x}">${x}</button>`).join('')}</div>`;
const time = (p, label) => `<div><div class="lab">${label}</div><div class="row"><input type="text" value="${t(get(p))}" data-time="${p}" data-k="m${p}" aria-label="${label}">${btn('ph:' + p, 'Set to playhead', '', 'ic')}</div></div>`;
const range = k => `<div class="row f">${time(`${k}.${U.i}.a`, 'From')}${time(`${k}.${U.i}.b`, 'To')}</div>`;
const pick = (k, name) => S[k].length > 1 ? `<div class="seg f">${S[k].map((_, i) => `<button class="${i === U.i ? 'on' : ''}" data-a="sel:${k}:${i}" data-k="s${k}${i}">${name} ${i + 1}</button>`).join('')}</div>` : '';

// Every tool: s summary, e has edits, b everyday controls, an/a advanced name and controls.
const T = {
  frame: () => ({ s: S.aspect + (S.mag > 100 ? ` · ${S.mag}%` : ''), e: S.aspect !== 'Original' || S.mag > 100,
    b: seg('aspect', ['Original', '16:9', '9:16', '1:1']) + `<div class="row f">${btn('draw', 'Draw crop', '')}${btn('fit', 'Fit full video', '', 'ic')}</div>`,
    an: 'Precise framing',
    a: `<div class="lab">Magnify</div>${sl('mag', '', 100, 400)}<div class="lab">Position</div>${sl('cx', '', 0, 100)}<div class="row f">${btn('handles', 'Adjust handles')}${btn('centre', 'Centre frame')}</div>` }),
  trim: () => ({ s: S.start || S.end < D ? t(S.end - S.start) : 'Full clip', e: S.start > 0 || S.end < D,
    b: `<div class="row f">${time('start', 'Start')}${time('end', 'End')}</div><p class="note">Press I or O to set these at the playhead.</p>` }),
  zoom: () => { const z = S.zooms[U.i]; return { s: S.zooms.length ? `${S.zooms.length} range${S.zooms.length > 1 ? 's' : ''}` : 'None', e: S.zooms.length,
    b: z ? pick('zooms', 'Zoom') + `<div class="lab">Amount</div>${sl(`zooms.${U.i}.amt`, '', 100, 400)}${range('zooms')}<div class="row f">${btn('focus', 'Set zoom focus', '')}${btn('del:zooms', 'Remove range', '', 'ic')}</div>`
      : `<p class="note">Zoom in on a moment.</p>${btn('add:zooms', 'Add at playhead', '', 'full f')}`,
    an: 'Smoothing', a: z ? tg(`zooms.${U.i}.fi`, 'Smooth in') + tg(`zooms.${U.i}.fo`, 'Smooth out') + btn('add:zooms', 'Add another zoom', '', 'full f') : '' }; },
  speed: () => ({ s: S.speeds.length ? `${S.speeds.length} section${S.speeds.length > 1 ? 's' : ''}` : '1×', e: S.speeds.length,
    b: S.speeds[U.i] ? pick('speeds', 'Section') + seg(`speeds.${U.i}.amt`, ['0.25×', '0.5×', '0.75×', '1.5×', '2×']) + range('speeds') + `<div class="row f">${btn('add:speeds', 'Add section', '')}${btn('del:speeds', 'Remove section', '', 'ic')}</div>`
      : `<p class="note">Slow down or speed up part of the clip.</p>${btn('add:speeds', 'Add at playhead', '', 'full f')}` }),
  look: () => { const f = S.filters[U.i]; return { s: S.filters.length > 1 ? `${S.filters.length} ranges` : f?.amt || 'Original', e: S.filters.length,
    b: pick('filters', 'Range') + `<div class="lk">${Object.keys(LOOK).map(k => `<button class="${(f?.amt || 'Original') === k ? 'on' : ''}" aria-pressed="${(f?.amt || 'Original') === k}" data-a="look:${k}" data-k="l${k}"><span style="filter:${LOOK[k]}"></span>${k}</button>`).join('')}</div>` + (f ? `<div class="lab">Strength</div>${sl(`filters.${U.i}.str`, '', 0, 100)}` : ''),
    an: 'Filter range', a: f ? range('filters') + `<div class="row f">${btn('full', 'Apply to full clip')}${btn('del:filters', 'Remove range', '', 'ic')}</div>` : '' }; },
  marks: () => ({ s: `${S.marks.length} marker${S.marks.length === 1 ? '' : 's'}`, e: 0,
    b: S.marks.map((m, i) => `<div class="row"><button class="li" data-a="go:${m}" data-k="g${i}">${ic('')}${t(m)}</button>${btn('delm:' + i, 'Remove marker', '', 'ic ghost')}</div>`).join('') + btn('mark', 'Add at playhead', '', 'full f', 'style="margin-top:8px"'),
    an: 'Trim around a marker', a: sl('bef', 'Before', 1, 30, ' s') + sl('aft', 'After', 1, 30, ' s') + btn('around', 'Trim around', '', 'full f') }),
  audio: () => ({ s: `${S.vol}%`, e: S.vol !== 100,
    b: sl('vol', 'Master', 0, 200) + sl('game', 'Game', 0, 200, '%', 'mgame') + sl('mic', 'Microphone', 0, 200, '%', 'mmic') + sl('disc', 'Discord', 0, 200, '%', 'mdisc'),
    an: 'Voice and protection', a: tg('duck', 'Lower game audio during speech') + (S.duck ? sl('dpct', 'Game level', 0, 100) : '') + tg('lim', 'Prevent audio clipping') + btn('msg:Voice export opens the save dialog in the app.', 'Export voice', '', 'full f') }),
  sfx: () => ({ s: S.sfx.length ? `${S.sfx.length} added` : 'None', e: S.sfx.length,
    b: ['Boing', 'Fart', 'Pop'].map(n => `<button class="li ${S.snd === n ? 'on' : ''}" aria-pressed="${S.snd === n}" data-v="snd|${n}" data-k="snd${n}">${ic('')}${n}</button>`).join('') + `<div class="row f" style="margin-top:8px">${btn('add:sfx', 'Add at playhead', '')}${btn('msg:Import opens a WAV, MP3 or M4A picker in the app.', 'Import audio', '', 'ic')}</div>`
      + (S.sfx[U.i] ? `<div class="lab">Selected: ${S.sfx[U.i].amt}</div>${sl(`sfx.${U.i}.vol`, 'Volume', 0, 200)}${btn('del:sfx', 'Remove selected', '', 'full f')}` : '') }),
  cap: () => ({ s: S.cap ? 'On' : 'Off', e: S.cap,
    b: tg('cap', 'Include captions') + `<p class="note">Processed on your PC. Caption tools are not installed.</p>${btn('msg:Downloads the local caption tools in the app.', 'Download AI captions', '', 'full f')}`,
    an: 'Transcript', a: tg('spk', 'Speaker labels') + `<p class="note">Your transcript appears here after generation.</p><div class="row f"><button class="b" disabled>Review captions</button><button class="b" disabled>Generate again</button></div>` }),
};

const toolBody = k => {
  const x = T[k]();
  return x.b + (x.a ? `<button class="adv" data-a="adv" data-k="adv" aria-expanded="${U.adv}">${ic(U.adv ? '' : '')}${x.an}</button>${U.adv ? `<div class="more">${x.a}</div>` : ''}` : '');
};
const history = () => btn('undo', 'Undo (Ctrl+Z)', '', 'ic ghost', H.length ? '' : 'disabled') + btn('redo', 'Redo (Ctrl+Y)', '', 'ic ghost', R.length ? '' : 'disabled') + btn('reset', 'Reset all edits', '', 'ic ghost');
const placement = () => btn('side', U.right ? 'Move tools left' : 'Move tools right', U.right ? '' : '', 'ic ghost') + btn('col', 'Hide tools', U.right ? '' : '', 'ic ghost');
const toolLink = k => `<button class="li" data-a="tool:${k}" data-k="o${k}">${ic(I[k])}${k === 'frame' ? 'Crop details' : N[k]}<em>${k === 'frame' ? S.mag + '%' : T[k]().s}</em>${ic('')}</button>`;

function pane() {
  if (C !== 'B' && U.col) return `<div style="padding:6px 5px">${btn('col', 'Show tools', U.right ? '' : '', 'ic ghost')}</div>`;
  if (C === 'A') {
    const k = U.tool;
    return `<div class="wrap"><div class="bar">${k ? btn('back', 'Back to clip (Esc)', '', 'ic ghost') : ''}<h2>${k ? N[k] : 'Clip'}</h2><span class="sp"></span>${history()}${placement()}</div><div id="scroll">${k ? toolBody(k)
      : `<div class="hd">Crop</div>${seg('aspect', ['Original', '16:9', '9:16', '1:1'])}<div class="hd">Trim</div><div class="row f">${time('start', 'Start')}${time('end', 'End')}</div><div class="hd">Master volume</div>${sl('vol', '', 0, 200)}<div class="hd">All tools</div>${['frame', 'look', 'zoom', 'speed', 'audio', 'sfx', 'cap', 'marks'].map(toolLink).join('')}`}</div></div>`;
  }
  if (C === 'B') return `<div class="rail" role="tablist" aria-orientation="vertical" aria-label="Editing tools">${Object.keys(N).map(k => {
      const on = k === U.tool && !U.col;
      return `<button role="tab" aria-selected="${on}" title="${N[k]}" aria-label="${N[k]}${T[k]().e ? ', edited' : ''}" class="${on ? 'on' : ''} ${T[k]().e ? 'ed' : ''}" data-a="rail:${k}" data-k="o${k}">${ic(I[k])}<span>${{ marks: 'Marks', audio: 'Audio' }[k] || N[k]}</span></button>`;
    }).join('')}</div>${U.col ? '' : `<div class="wrap"><div class="bar"><h2>${N[U.tool]}</h2><span class="sp"></span>${history()}${placement()}</div><div id="scroll">${toolBody(U.tool)}</div></div>`}`;
  return `<div class="wrap"><div class="bar">${history()}<span class="sp"></span>${placement()}</div><div id="scroll">${GROUPS.map(([g, ks]) => `<div class="gh">${g}</div>` + ks.map(k => {
    const x = T[k](), on = k === U.tool;
    return `<div class="ac ${on ? 'on' : ''}"><button data-a="acc:${k}" data-k="o${k}" aria-expanded="${on}">${ic(I[k])}${N[k]}<em class="${x.e ? 'ed' : ''}">${x.s}</em>${ic(on ? '' : '')}</button>${on ? `<div>${toolBody(k)}</div>` : ''}</div>`;
  }).join('')).join('')}</div></div>`;
}

const wave = Array.from({ length: 150 }, (_, i) => { const h = 15 + 70 * Math.abs(Math.sin(i * .37) * Math.cos(i * .11 + 1)); return `<rect x="${i}" y="${50 - h / 2}" width=".6" height="${h}"/>`; }).join('');
const pc = x => x / D * 100;
function timeline() {
  const small = innerHeight < 800;
  // A adds effects from here and hides track visibility in a menu. B and C keep today's track toggles.
  const tools = C === 'A' ? TRACKS.filter(x => x[0] !== 'audio').map(([k, n]) => btn('add:' + k, n, '')).join('') + btn('mark', 'Marker', '')
    : TRACKS.map(([k, n, c]) => `<button class="b ${U.tracks[k] ? '' : 'off'}" data-a="trk:${k}" data-k="k${k}" aria-pressed="${!!U.tracks[k]}"><span class="dot" style="background:var(--${c})"></span>${n}</button>`).join('');
  const lanes = TRACKS.filter(x => U.tracks[x[0]]).map(([k, n, c]) => `<div class="ln"><span>${n}</span><div data-lane="${k}">${k === 'audio'
    ? `<svg class="wave" width="100%" height="80%" viewBox="0 0 150 100" preserveAspectRatio="none" fill="var(--audio)" opacity="${Math.min(1, .25 + S.vol / 140)}">${wave}</svg>`
    : S[k].map((r, i) => `<button class="rg ${U.tool === laneTool[k] && U.i === i ? 'on' : ''}" data-a="sel:${k}:${i}" data-k="rg${k}${i}" aria-label="${n} range ${i + 1}" style="left:${pc(r.a)}%;width:${pc(r.b - r.a)}%;background:var(--${c})">${r.amt}${k === 'zooms' ? '%' : ''}</button>`).join('')}</div></div>`).join('');
  return `<div class="tr">${btn('play', U.play ? 'Pause (Space)' : 'Play (Space)', U.play ? '' : '', 'ic')}<time id="clock"></time>${tools}<span class="sp"></span>${C === 'A' ? btn('pop:tracks', 'Tracks', '') : ''}</div>
  <div id="lanes" style="--lh:${small ? 25 : 30}px;--vh:${small ? 42 : 62}px"><div class="ln ru"><span></span><div id="ruler">${[0, 4, 8, 12, 16, 20, 24].map(x => `<b style="left:${pc(x)}%">0:${String(x).padStart(2, '0')}</b>`).join('')}${S.marks.map(m => `<span class="mk" style="left:${pc(m)}%"></span>`).join('')}<div id="ph"></div></div></div>
  <div class="ln v"><span>Video</span><div data-a="clip"><div class="film ${!U.tool && C === 'A' ? 's' : ''}"></div><div class="cut" style="left:0;width:${pc(S.start)}%"></div><div class="cut" style="right:0;width:${100 - pc(S.end)}%"></div></div></div>${lanes}</div>`;
}

const art = `<svg viewBox="0 0 1280 720"><defs><linearGradient id="g" x2="0" y2="1"><stop stop-color="#3a3d68"/><stop offset="1" stop-color="#a77a9c"/></linearGradient></defs><path fill="url(#g)" d="M0 0H1280V720H0z"/><circle cx="930" cy="210" r="105" fill="#e3aacb"/><path d="M0 520 210 300 420 480 640 280 900 500 1090 340 1280 480V720H0z" fill="#4b4a75"/><path d="M0 600 300 430 560 590 840 440 1280 610V720H0z" fill="#302f52"/><path d="M0 612H1280V720H0z" fill="#1e1e2e"/><path d="M0 612H1280" stroke="#e3aacb" stroke-width="4"/><g fill="#e3aacb"><circle cx="850" cy="490" r="11"/><circle cx="910" cy="470" r="11"/><circle cx="970" cy="490" r="11"/></g><g transform="translate(690 540)"><path d="M0 18Q0 0 20 0H50Q70 0 70 18 70 28 64 32V70H6V32Q0 28 0 18z" fill="#e8b56c"/><path d="M8 20Q8 8 22 8H48Q62 8 62 20 62 26 56 28V62H14V28Q8 26 8 20z" fill="#f9dfa6"/><circle cx="27" cy="38" r="4"/><circle cx="45" cy="38" r="4"/></g></svg>`;
function scene() {
  const el = $('#stage'), W = Math.max(60, Math.min(el.clientWidth - 16, (el.clientHeight - 16) * 16 / 9)), Hh = W * 9 / 16;
  const inside = r => U.ph >= r.a && U.ph <= r.b, z = S.zooms.find(inside), f = S.filters.find(inside);
  const ratio = { '9:16': 9 / 16, '1:1': 1 }[S.aspect], mw = ratio ? Hh * ratio : W;
  el.innerHTML = `<div id="scene" style="width:${W}px;height:${Hh}px"><div style="transform-origin:${z ? z.fx : 50}% ${z ? z.fy : 50}%;transform:scale(${(z ? z.amt / 100 : 1) * S.mag / 100});filter:${f ? LOOK[f.amt] : 'none'}">${art}</div>${ratio ? `<div id="mask" style="width:${mw}px;left:${(W - mw) * S.cx / 100}px"></div>` : ''}</div>${U.msg ? `<div id="hint" role="status">${U.msg}</div>` : ''}`;
  $('#clock').textContent = `${t(U.ph)} / ${t(D)}`;
  $('#ph').style.left = pc(U.ph) + '%';
}

function render() {
  const key = document.activeElement?.dataset?.k, y = $('#scroll')?.scrollTop || 0;
  document.body.className = `${C} ${U.right ? 'right' : ''} ${U.col ? 'col' : ''}`;
  const mb = Math.max(1, Math.round((S.end - S.start) * 1.02));
  $('header').innerHTML = btn('msg:Returns to Clips in the app.', 'Clips', '', 'ghost') + `<h1>Edit clip</h1>` + btn('msg:Opens the previous clip in the app.', 'Previous clip', '', 'ic ghost') + `<span class="meta">3 of 48</span>` + btn('msg:Opens the next clip in the app.', 'Next clip', '', 'ic ghost')
    + `<button class="meta b ghost" data-a="pop:info" data-k="info" title="Video details">1080p · 60 FPS · about ${mb} MB ${ic('')}</button><span class="sp"></span>`
    + btn('msg:Saves an edited copy in the app.', 'Save (Ctrl+S)', '', 'ic') + btn('msg:Opens compression in the app.', 'Compress clip', '') + btn('msg:Opens Discord sharing in the app.', 'Share to Discord', '', 'dc');
  $('#pane').innerHTML = pane();
  $('#tl').innerHTML = timeline();
  scene();
  $('.pop')?.remove();
  if (U.pop) {
    const d = document.createElement('div'), r = $(`[data-a="pop:${U.pop}"]`).getBoundingClientRect();
    d.className = 'pop';
    if (U.pop === 'tracks') {
      d.innerHTML = TRACKS.map(([k, n]) => `<button class="tg ${U.tracks[k] ? 'on' : ''}" style="padding:0 6px" role="switch" aria-checked="${!!U.tracks[k]}" data-a="trk:${k}" data-k="k${k}"><span>${n}</span><s></s></button>`).join('');
      d.style.right = innerWidth - r.right + 'px'; d.style.bottom = innerHeight - r.top + 6 + 'px';
    } else {
      d.innerHTML = `1920 × 1080, 60 FPS<br>Length ${t(S.end - S.start)}<br>Estimated size about ${mb} MB`;
      d.style.left = r.left + 'px'; d.style.top = r.bottom + 4 + 'px'; d.style.padding = '10px 14px';
    }
    document.body.append(d);
  }
  if ($('#scroll')) $('#scroll').scrollTop = y;
  if (key) document.querySelector(`[data-k="${CSS.escape(key)}"]`)?.focus({ preventScroll: true });
}

function openTool(k, i = 0) {
  U.tool = k; U.i = i; U.adv = false; U.col = false;
  if (toolLane[k]) U.tracks[toolLane[k]] = 1;
  if ($('#scroll')) $('#scroll').scrollTop = 0;
}
const DEFAULTS = { zooms: () => ({ amt: 160, fi: true, fo: true, fx: 50, fy: 50 }), speeds: () => ({ amt: '0.5×' }), filters: () => ({ amt: 'Cinema', str: 100 }), sfx: () => ({ amt: S.snd, vol: 100 }) };
const ACT = {
  undo() { if (H.length) { R.push(clone(S)); S = H.pop(); } }, redo() { if (R.length) { H.push(clone(S)); S = R.pop(); } },
  reset() { push(); S = clone(initial); S.zooms = []; U.i = 0; },
  side() { U.right = !U.right; }, col() { U.col = !U.col; }, adv() { U.adv = !U.adv; }, back() { U.tool = null; U.adv = false; },
  tool(x) { openTool(x); }, rail(x) { U.tool === x && !U.col ? U.col = true : openTool(x); }, acc(x) { U.tool === x ? U.tool = null : openTool(x); },
  clip() { if (C === 'A') U.tool = null; },
  sel(x, y) { openTool(laneTool[x], +y); const r = S[x][y]; if (U.ph < r.a || U.ph > r.b) U.ph = r.a + .5; },
  add(x) { push(); const a = Math.min(U.ph, D - 1); S[x].push({ a, b: Math.min(D, a + (x === 'sfx' ? 1.2 : 2)), ...DEFAULTS[x]() }); openTool(laneTool[x], S[x].length - 1); },
  del(x) { push(); S[x].splice(U.i, 1); U.i = 0; },
  look(x) { push(); if (x === 'Original') { S.filters.splice(U.i, 1); U.i = 0; } else if (S.filters[U.i]) S.filters[U.i].amt = x; else { S.filters.push({ a: 0, b: D, amt: x, str: 100 }); U.i = 0; U.tracks.filters = 1; } },
  full() { push(); Object.assign(S.filters[U.i], { a: 0, b: D }); },
  mark() { push(); S.marks.push(U.ph); S.marks.sort((a, b) => a - b); U.msg = 'Marker added at ' + t(U.ph); }, delm(x) { push(); S.marks.splice(x, 1); }, go(x) { U.ph = +x; },
  around() { if (!S.marks.length) return; push(); const m = S.marks.reduce((p, q) => Math.abs(q - U.ph) < Math.abs(p - U.ph) ? q : p); S.start = Math.max(0, m - S.bef); S.end = Math.min(D, m + S.aft); },
  draw() { push(); S.aspect = '1:1'; U.msg = 'Drag the frame on the video.'; }, handles() { U.msg = 'Drag the frame on the video.'; }, fit() { push(); S.aspect = 'Original'; S.mag = 100; }, centre() { push(); S.cx = 50; },
  focus() { U.focus = true; U.msg = 'Click the video to set the zoom focus.'; }, ph(p) { push(); set(p, U.ph); },
  trk(x) { U.tracks[x] = U.tracks[x] ? 0 : 1; }, pop(x) { U.pop = U.pop === x ? null : x; },
  play() { U.play = !U.play; last = 0; if (U.play) requestAnimationFrame(tick); }, msg(x) { U.msg = x; },
};
function act(a) {
  const [n, ...args] = a.split(':');
  if (n !== 'pop' && n !== 'trk') U.pop = null;
  U.msg = ''; U.focus = false;
  ACT[n](...args); render();
}
let last = 0, before = null;
function tick(now) {
  if (!U.play) return;
  if (last) U.ph += (now - last) / 1000;
  last = now; if (U.ph >= S.end) U.ph = S.start;
  scene(); requestAnimationFrame(tick);
}

document.addEventListener('click', e => {
  const b = e.target.closest('[data-a],[data-t],[data-v]');
  if (!b) { if (U.pop) { U.pop = null; render(); } return; }
  const d = b.dataset;
  if (d.a) return act(d.a);
  push();
  if (d.t) set(d.t, !get(d.t)); else { const [p, v] = d.v.split('|'); set(p, v); }
  render();
});
document.addEventListener('input', e => {
  const p = e.target.dataset.p; if (!p) return;
  before ??= clone(S); set(p, +e.target.value);
  const n = document.querySelector(`[data-n="${p}"]`); n.value = e.target.value + n.value.replace(/[\d.]/g, '');
  scene();
});
document.addEventListener('change', e => {
  const d = e.target.dataset;
  if (d.p) { push(before); before = null; }
  else if (d.n) { const v = parseFloat(e.target.value), r = document.querySelector(`[data-p="${d.n}"]`); if (!isNaN(v)) { push(); set(d.n, Math.min(+r.max, Math.max(+r.min, v))); } }
  else if (d.time) { const m = e.target.value.split(':').map(Number), v = m.length > 1 ? m[0] * 60 + m[1] : m[0]; if (!isNaN(v)) { push(); set(d.time, Math.min(D, Math.max(0, v))); } }
  render();
});
document.addEventListener('pointerdown', e => {
  const drag = (move, done) => { const up = () => { removeEventListener('pointermove', move); removeEventListener('pointerup', up); done?.(); }; addEventListener('pointermove', move); addEventListener('pointerup', up); move(e); };
  if (U.focus && e.target.closest('#scene')) {
    const r = $('#scene').getBoundingClientRect(); push();
    Object.assign(S.zooms[U.i], { fx: (e.clientX - r.left) / r.width * 100, fy: (e.clientY - r.top) / r.height * 100 });
    U.focus = false; U.msg = ''; return render();
  }
  if (e.target.closest('#mask')) {
    const b = clone(S), free = $('#scene').offsetWidth - $('#mask').offsetWidth, x0 = e.clientX, c0 = S.cx;
    return drag(v => { S.cx = Math.round(Math.min(100, Math.max(0, c0 + (v.clientX - x0) / free * 100))); scene(); }, () => { push(b); render(); });
  }
  if (e.target.closest('.rg')) return;
  const l = e.target.closest('#ruler,[data-lane],.ln.v>div');
  if (l) { const r = l.getBoundingClientRect(); drag(v => { U.ph = Math.min(D, Math.max(0, (v.clientX - r.left) / r.width * D)); scene(); }); }
});
document.addEventListener('keydown', e => {
  if (e.target.matches('input[type=text]')) return;
  const k = e.key.toLowerCase(), go = a => { e.preventDefault(); act(a); };
  if (e.ctrlKey) { if (k === 'z') go(e.shiftKey ? 'redo' : 'undo'); else if (k === 'y') go('redo'); return; }
  if (k === 'i') go('ph:start'); else if (k === 'o') go('ph:end');
  else if (k === ' ' && !e.target.closest('button')) go('play');
  else if (k === 'escape') { if (U.pop || U.msg) { U.pop = null; U.msg = ''; U.focus = false; render(); } else if (C === 'A' && U.tool) go('back'); }
  else if ((k === 'arrowdown' || k === 'arrowup') && e.target.closest('.rail')) { e.preventDefault(); const b = [...document.querySelectorAll('.rail button')]; b[(b.indexOf(e.target) + (k === 'arrowdown' ? 1 : -1) + b.length) % b.length].focus(); }
});

if (Q.get('theme') === 'light') document.documentElement.dataset.theme = 'light';
$('#app').innerHTML = `<nav>${['', '', '', '', ''].map((g, i) => `<span class="${i === 1 ? 'on' : ''}">${ic(g)}</span>`).join('')}</nav><main><header></header><div id="body"><section id="pane" aria-label="Editing tools"></section><section id="stage" aria-label="Preview"></section><section id="tl" aria-label="Timeline"></section></div></main><footer><span>Recording off</span><span>Alt+S saves replay</span><b>60 FPS · Balanced</b></footer>`;
if (st === 'active' || st === 'small') openTool('zoom');
if (st === 'advanced') { H.push(clone(S)); S.aspect = '9:16'; S.cx = 68; U.ph = 3; openTool('frame'); U.adv = true; }
render();
addEventListener('resize', render);

// Layout measurements for the comparison, read from the rendered page.
if (Q.has('measure')) {
  const s = $('#scroll'), v = $('#scene'), m = { c: C, s: st, w: innerWidth, h: innerHeight, toolsVisible: s.clientHeight, toolsContent: s.scrollHeight, previewW: v.offsetWidth, previewH: v.offsetHeight, timelineW: $('#lanes').offsetWidth,
    overflowX: document.documentElement.scrollWidth > innerWidth || s.scrollWidth > s.clientWidth || $('header').scrollWidth > $('header').clientWidth || $('.tr').scrollWidth > $('.tr').clientWidth };
  document.body.dataset.measure = JSON.stringify(m);
}
if (Q.has('test')) document.body.append(Object.assign(document.createElement('script'), { src: 'test.js' }));
