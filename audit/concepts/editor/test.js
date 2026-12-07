// Clicks through a concept and writes the results to <body data-test>. Run by render.py.
const fails = []; let count = 0;
const ok = (name, pass) => { count++; if (!pass) fails.push(name); };
const q = s => document.querySelector(s), press = s => { const e = q(s); if (!e) { fails.push('missing ' + s); return; } e.click(); };
const key = (k, o = {}) => (document.activeElement || document.body).dispatchEvent(new KeyboardEvent('keydown', { key: k, bubbles: true, cancelable: true, ...o }));
const show = k => { if (C === 'A') { U.tool = null; render(); } if (C !== 'A' && U.tool === k) return; press(`[data-k="o${k}"]`); };

// Every existing tool and its controls are reachable.
const need = { frame: ['draw', 'fit', 'handles', 'centre'], zoom: ['focus', 'del:zooms', 'add:zooms'], speed: ['add:speeds'], look: ['look:Noir', 'look:Neon'], marks: ['mark', 'delm:0', 'around'], audio: [], sfx: ['add:sfx'], cap: [] };
for (const [k, actions] of Object.entries(need)) {
  show(k);
  if (q('[data-a="adv"]') && !U.adv) press('[data-a="adv"]');
  for (const a of actions) ok(`${k}: ${a}`, !!q(`#pane [data-a="${a}"]`));
  ok(`${k} fits its column`, q('#scroll').scrollWidth <= q('#scroll').clientWidth);
}
show('audio'); if (!U.adv) press('[data-a="adv"]');
for (const p of ['vol', 'game', 'mic', 'disc', 'dpct']) ok('audio level ' + p, !!q(`#pane [data-p="${p}"]`));
for (const p of ['duck', 'lim', 'mgame', 'mmic', 'mdisc']) ok('audio switch ' + p, !!q(`#pane [data-t="${p}"]`));

// Slider change, undo and redo by keyboard.
const v = q('[data-p="vol"]'); v.value = 60; v.dispatchEvent(new Event('input', { bubbles: true })); v.dispatchEvent(new Event('change', { bubbles: true }));
ok('slider sets volume', S.vol === 60); key('z', { ctrlKey: true }); ok('undo', S.vol === 100); key('y', { ctrlKey: true }); ok('redo', S.vol === 60);

// Selecting on the timeline opens the matching tool; trim by keyboard; pane moves and hides.
show('frame'); press('.rg'); ok('timeline selection opens Zoom', U.tool === 'zoom');
U.ph = 4; key('i'); ok('I sets trim start', S.start === 4); U.ph = 20; key('o'); ok('O sets trim end', S.end === 20);
press('[data-a="side"]'); ok('pane moves right', q('#pane').getBoundingClientRect().left > q('#stage').getBoundingClientRect().left); press('[data-a="side"]');
const wide = q('#stage').clientWidth; press('[data-a="col"]'); ok('hiding tools widens the preview area', q('#stage').clientWidth > wide);
press(C === 'B' ? '[data-k="ospeed"]' : '[data-a="col"]'); ok('tools return', !!q('#scroll'));
show('speed'); press('#pane [data-a="add:speeds"]'); ok('speed section added', S.speeds.length === 1 && !!q('[data-lane="speeds"] .rg'));
press('[data-a="reset"]'); ok('reset', S.speeds.length === 0 && S.start === 0); key('z', { ctrlKey: true }); ok('reset can be undone', S.speeds.length === 1);
ok('every button is named', [...document.querySelectorAll('button')].every(b => b.getAttribute('aria-label') || b.textContent.replace(/[-\s]/g, '') || b.querySelector('span')));
document.body.dataset.test = JSON.stringify({ concept: C, checks: count, fails });
