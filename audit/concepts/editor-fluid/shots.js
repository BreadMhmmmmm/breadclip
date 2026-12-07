// node shots.js  (run from a folder with playwright installed, or set NODE_PATH)
const {chromium}=require('playwright'),path=require('path'),fs=require('fs');const out=path.join(__dirname,'renders');fs.mkdirSync(out,{recursive:true});
(async()=>{const b=await chromium.launch({channel:'chrome'});const errs=[];
for(const [w,h] of [[2560,1392],[1920,1032]]){const p=await b.newPage({viewport:{width:w,height:h}});p.on('pageerror',e=>errs.push(e.message+' '+(e.stack||'').split('\n')[1]));p.on('console',m=>m.type()=='error'&&errs.push(m.text()));
for(const c of 'ABC')for(let t=0;t<10;t++){await p.goto(require('url').pathToFileURL(path.join(__dirname,'index.html')).href+`?c=${c}&t=${t}${c=='C'?'&x':''}`);await p.waitForTimeout(900);
const o=await p.evaluate(()=>{const g=[...document.querySelectorAll('.page')].pop();return g?g.scrollHeight-g.clientHeight:0});if(o>0)console.log(w,c,t,'overflow',o);
await p.screenshot({path:path.join(out,`${c}${t}_${w}.png`),clip:c=='B'?undefined:{x:84,y:0,width:690,height:h}})}
await p.goto(require('url').pathToFileURL(path.join(__dirname,'index.html')).href+'?c=C');await p.waitForTimeout(900);await p.screenshot({path:path.join(out,`C_home_${w}.png`)});
await p.goto(require('url').pathToFileURL(path.join(__dirname,'index.html')).href+'?c=A&t=3');await p.waitForTimeout(900);await p.screenshot({path:path.join(out,`A_full_${w}.png`)});await p.close()}
console.log('errors',[...new Set(errs)]);await b.close()})();
