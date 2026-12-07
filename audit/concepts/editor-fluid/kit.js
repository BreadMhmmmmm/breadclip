// Shared state, springs, gestures and the stand-in clip.
const D=20,clamp=(v,a,b)=>Math.min(b,Math.max(a,v)),$=s=>document.querySelector(s),calm=matchMedia('(prefers-reduced-motion:reduce)').matches;
const S={crop:{x:0,y:0,w:1,h:1},shape:0,a:2,b:17,zx:.62,zy:.5,za:2,si:true,so:true,sp:.5,sa:7,sb:12,look:2,str:.7,wipe:.5,marks:[4.2,11.5],mk:1,bef:3,aft:2,
 vol:{all:1,game:1,mic:1.2,disc:.85},duck:false,duckTo:.3,prot:true,fx:[{t:5,k:2}],fxv:.5,cap:true,spk:true,capY:.86,preset:0,res:2,fps:1,q:.114,t:3,play:true,preview:null,tool:0};
const LOOKS=[['Original',''],['Mono','grayscale(1)'],['Cinema','contrast(1.25) saturate(.75) hue-rotate(-8deg)'],['Vivid','saturate(2)'],['Soft Film','contrast(.8) brightness(1.1) sepia(.25)'],['Noir','grayscale(1) contrast(1.7)'],['Golden','sepia(.6) saturate(1.6)'],['Frost','hue-rotate(28deg) brightness(1.15) saturate(.8)'],['Neon','saturate(2.2) hue-rotate(-40deg) contrast(1.2)']];
const ease=(a,b,t)=>a+(b-a)*t;

/* Springs: response and damping ratio. They start from the live value and keep velocity. */
const springs=new Set();
class Spring{constructor(x,cb,r=.36,d=1){this.x=this.t=x;this.v=0;this.cb=cb;this.r=r;this.d=d;cb&&cb(x)}
 to(t,v,d){this.t=t;if(v!=null)this.v=v;if(d!=null)this.d=d;if(calm){this.x=t;this.v=0;this.cb&&this.cb(t)}else springs.add(this);return this}
 set(x){springs.delete(this);this.x=this.t=x;this.v=0;this.cb&&this.cb(x)}
 step(dt){const w=2*Math.PI/this.r,n=Math.ceil(dt/.004);for(let i=0;i<n;i++){const h=dt/n;this.v+=(-w*w*(this.x-this.t)-2*this.d*w*this.v)*h;this.x+=this.v*h}
  if(Math.abs(this.x-this.t)<this.eps&&Math.abs(this.v)<this.eps*10){this.x=this.t;this.v=0;springs.delete(this)}this.cb&&this.cb(this.x)}}
Spring.prototype.eps=.001;
const project=v=>v/1000*.99/(1-.99)*1.0; // px or units per second
const rubber=(o,d,c=.55)=>o*d*c/(d+c*Math.abs(o));
const band=(v,a,b,d)=>v<a?a+rubber(v-a,d):v>b?b+rubber(v-b,d):v;

/* 1:1 drag with capture and release velocity. start may return false to decline. */
function drag(el,o){el.addEventListener('pointerdown',e=>{if(e.button)return;const s={x0:e.clientX,y0:e.clientY,dx:0,dy:0,vx:0,vy:0,moved:false};
 if(o.start&&o.start(e,s)===false)return;e.stopPropagation();el.setPointerCapture(e.pointerId);let h=[[e.clientX,e.clientY,e.timeStamp]];
 const mv=e=>{s.dx=e.clientX-s.x0;s.dy=e.clientY-s.y0;if(Math.hypot(s.dx,s.dy)>4)s.moved=true;h.push([e.clientX,e.clientY,e.timeStamp]);h=h.filter(p=>e.timeStamp-p[2]<90);o.move&&o.move(e,s)};
 const up=e=>{el.removeEventListener('pointermove',mv);el.removeEventListener('pointerup',up);el.removeEventListener('pointercancel',up);const f=h[0],dt=(e.timeStamp-f[2])/1000;if(dt>.008&&s.moved){s.vx=(e.clientX-f[0])/dt;s.vy=(e.clientY-f[1])/dt}o.end&&o.end(e,s)};
 el.addEventListener('pointermove',mv);el.addEventListener('pointerup',up);el.addEventListener('pointercancel',up)})}
function keys(el,label,get,set,step,text){el.tabIndex=0;el.setAttribute('role','slider');el.setAttribute('aria-label',label);const say=()=>el.setAttribute('aria-valuetext',text());say();el.addEventListener('keydown',e=>{const d={ArrowRight:1,ArrowUp:1,ArrowLeft:-1,ArrowDown:-1}[e.key];if(d){e.preventDefault();set(get()+d*step);say()}})}
const lives=[];function live(el,fn){lives.push({el,fn,seen:false})}
function E(tag,cls,host,html){const e=document.createElement(tag);if(cls)e.className=cls;if(html!=null)e.innerHTML=html;host&&host.append(e);return e}
const I=c=>`<i>&#x${c};</i>`,time=t=>{t=Math.max(0,t);return `${t/60|0}:${(t%60).toFixed(1).padStart(4,'0')}`};

/* The clip: a small drawn scene so every preview is live without any footage. */
function scene(g,w,h,t){const s=w/960;g.save();g.scale(s,h/540);let k=g.createLinearGradient(0,0,0,400);k.addColorStop(0,'#26325c');k.addColorStop(.6,'#b7698a');k.addColorStop(1,'#f2b07b');g.fillStyle=k;g.fillRect(0,0,960,540);
 g.fillStyle='#ffe3ad';g.beginPath();g.arc(640,300,62,0,7);g.fill();
 const hills=(c,y,a,f,v)=>{g.fillStyle=c;g.beginPath();g.moveTo(0,540);for(let x=0;x<=960;x+=16){const u=(x+t*v)*f;g.lineTo(x,y-Math.abs(Math.sin(u)*a+Math.sin(u*2.3+1)*a*.4))}g.lineTo(960,540);g.fill()};
 hills('#70507f',390,110,.006,14);hills('#41365f',420,70,.009,40);g.fillStyle='#1d1b31';g.fillRect(0,412,960,128);
 g.strokeStyle='#f2b07b66';g.lineWidth=4;for(let i=0;i<9;i++){const x=1000-((i*130+t*420)%1170);g.beginPath();g.moveTo(x,478);g.lineTo(x+62,478);g.stroke()}
 const j=Math.max(0,Math.sin(t*1.1))**3*120,x=430+Math.sin(t*.7)*130,y=446-j;g.fillStyle='#0008';g.beginPath();g.ellipse(x,462,70-j*.2,8,0,0,7);g.fill();g.translate(x,y);g.rotate(-Math.cos(t*1.1)*j*.0022);
 g.fillStyle='#e9503f';g.beginPath();g.roundRect(-78,-32,156,34,13);g.fill();g.fillStyle='#ffd9b0';g.beginPath();g.roundRect(-34,-58,72,32,[18,18,4,4]);g.fill();g.fillStyle='#fff3c4';g.fillRect(66,-24,12,10);g.fillStyle='#14131f';for(const q of[-46,46]){g.beginPath();g.arc(q,4,17,0,7);g.fill()}g.restore()}
const SC=document.createElement('canvas');SC.width=1280;SC.height=720;const SG=SC.getContext('2d');
function fit(c){const r=c.getBoundingClientRect(),d=Math.min(2,devicePixelRatio||1);const w=Math.max(1,Math.round((c.clientWidth||r.width)*d)),h=Math.max(1,Math.round((c.clientHeight||r.height)*d));if(c.width!=w||c.height!=h){c.width=w;c.height=h}return c.getContext('2d')}
const css=(n,s)=>!n||!s?'none':LOOKS[n][1];
function paint(c,v,look=S.look,str=S.str){const g=fit(c);v=v||{x:0,y:0,w:1,h:1};const a=[SC,v.x*1280,v.y*720,v.w*1280,v.h*720,0,0,c.width,c.height];g.filter='none';g.globalAlpha=1;g.drawImage(...a);if(look&&str){g.filter=LOOKS[look][1];g.globalAlpha=str;g.drawImage(...a);g.filter='none';g.globalAlpha=1}}
function film(c){const g=fit(c),n=Math.max(4,Math.round(c.width/c.height/1.6)),w=c.width/n;for(let i=0;i<n;i++){g.save();g.translate(i*w,0);g.beginPath();g.rect(0,0,w+1,c.height);g.clip();const h=c.height,ww=h*16/9;g.translate((w-ww)/2,0);scene(g,ww,h,(i+.5)/n*D);g.restore()}}
const amp=(seed,x)=>(.2+.8*Math.abs(Math.sin(x*1.7*seed)*Math.sin(x*4.1+seed)))*(.55+.45*Math.sin(x*.8+seed));

let last=performance.now();
function frame(now){const dt=Math.min(.05,(now-last)/1000);last=now;
 if(S.play){const inS=S.tool==3&&S.t>=S.sa&&S.t<=S.sb;S.t+=dt*(inS?S.sp:1);if(S.t>S.b||S.t<S.a-.05)S.t=S.a}
 scene(SG,1280,720,S.preview??S.t);for(const s of[...springs])s.step(dt);
 for(let i=lives.length;i--;){const l=lives[i];if(l.el.isConnected){l.seen=true;l.fn(dt)}else if(l.seen)lives.splice(i,1)}requestAnimationFrame(frame)}

/* Controls */
function seg(host,items,get,set,label){const el=E('div','seg',host),pill=E('b','',el),bs=items.map((t,n)=>{const b=E('button','',el,t);b.onclick=()=>{if(!el.dragged)pickIt(n)};return b});el.setAttribute('role','radiogroup');el.setAttribute('aria-label',label);let drg=false;
 const x=new Spring(get(),null,.34,.9);const pickIt=(n,v)=>{set(n);x.to(n,v)};
 el.addEventListener('pointerdown',()=>el.dragged=false);let x0;drag(el,{start:e=>{const r=el.getBoundingClientRect(),n=Math.floor((e.clientX-r.left)/r.width*items.length);x0=x.x;if(n!=Math.round(x.x)){return false}drg=true},move:(e,s)=>{if(s.moved)el.dragged=true;const w=(el.clientWidth-6)/items.length;x.set(band(x0+s.dx/w,0,items.length-1,1))},end:(e,s)=>{drg=false;const w=(el.clientWidth-6)/items.length;pickIt(clamp(Math.round(x.x+project(s.vx)/w*.5),0,items.length-1),s.vx/w)}});
 live(el,()=>{if(!drg&&x.t!=get())x.to(get());const w=(el.clientWidth-6)/items.length;pill.style.width=w+'px';pill.style.transform=`translateX(${3+x.x*w}px)`;const on=Math.round(x.x);bs.forEach((b,n)=>{b.classList.toggle('on',n==on);b.setAttribute('role','radio');b.setAttribute('aria-checked',n==get())})});return el}
function sw(host,text,k){const b=E('button','sw',host,`<span>${text}</span><s></s>`);b.setAttribute('role','switch');b.onclick=()=>S[k]=!S[k];live(b,()=>b.setAttribute('aria-checked',S[k]));return b}
/* Thick fader: the whole surface is the handle. At the ends it stretches instead of stopping dead. */
function fader(host,o){const v=o.v,el=E('div','fd '+(v?'v':'h'),host),u=E('u','',el),l=E('div','l',el,`${o.icon?I(o.icon):''}${o.label&&!v?`<span>${o.label}</span>`:''}${v?'':'<em></em>'}`),em=l.querySelector('em'),max=o.max||1;el.style.setProperty('--c',o.c||'var(--k)');let x0;
 const st=new Spring(0,x=>{const g=Math.abs(x);el.style.transform=v?`scale(${1-g*.06},${1+g*.07})`:`scale(${1+g*.05},${1-g*.1})`;el.style.transformOrigin=v?(x>0?'50% 100%':'50% 0'):(x>0?'0 50%':'100% 50%')},.3,.7);
 drag(el,{start:()=>{x0=o.get()/max},move:(e,s)=>{const n=x0+(v?-s.dy/el.clientHeight:s.dx/el.clientWidth);o.set(clamp(n,0,1)*max);st.set(n>1?rubber(n-1,1):n<0?rubber(n,1):0)},end:()=>st.to(0)});
 el.addEventListener('dblclick',()=>o.reset!=null&&o.set(o.reset));keys(el,o.label,()=>o.get(),n=>o.set(clamp(n,0,max)),max/20,()=>Math.round(o.get()*100)+'%');
 const sm=new Spring(o.get()/max,null,.18);live(el,()=>{sm.t!=o.get()/max&&sm.to(o.get()/max);const p=clamp(sm.x,0,1)*100;u.style[v?'height':'width']=p+'%';if(em){em.textContent=o.text?o.text():Math.round(o.get()*100)+'%'}l.classList.toggle('dk',v?p>14:false);if(!v){l.style.background=`linear-gradient(90deg,#101113 ${p}%,var(--text) ${p}%)`;l.style.webkitBackgroundClip='text';l.style.color='transparent'}});return el}
let ac;function blip(k){try{ac??=new AudioContext();const t=ac.currentTime,o=ac.createOscillator(),g=ac.createGain();o.type=['sine','sawtooth','triangle'][k];const f=[[180,520],[110,55],[900,240]][k];o.frequency.setValueAtTime(f[0],t);o.frequency.exponentialRampToValueAtTime(f[1],t+.22);g.gain.setValueAtTime(.12*S.fxv*2,t);g.gain.exponentialRampToValueAtTime(.001,t+.3);o.connect(g).connect(ac.destination);o.start();o.stop(t+.3)}catch{}}
