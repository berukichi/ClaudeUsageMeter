// claude.ai の代わりをする、試験用の重いページ。部品をたくさん読み込んで組み立て、途中で使用量のデータが届き、そのあとも続きを組み立てて動き続ける。
const https = require('https'), fs = require('fs'), crypto = require('crypto');
let mode = 'ok';
const counts = { usage: 0, login: 0, beat: 0, image: 0, font: 0, script: 0 };
const chunk = n => { let s = `/*${n}*/(function(){const m={};`; for (let i = 0; i < 700; i++) s += `m.f${n}_${i}=function(a,b){let r=a*${i}+b;for(let k=0;k<${20 + (i % 30)};k++){r=(r*31+k^${n * i})|0}return {r,k:'${n}-${i}',l:[a,b,r]}};`; return s + `let t=0;for(const k in m)t+=m[k](${n},2).r;window.t=(window.t||0)+t;})();`; };
const chunks = Array.from({ length: 120 }, (_, n) => chunk(n));
const png = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==', 'base64');
const org = '/api/organizations/00000000-0000-0000-0000-000000000000/';
const page = data => `<!doctype html><title>t</title><style>@font-face{font-family:F;src:url(/f.woff2)}body{font-family:F}#x{width:300px;height:300px;background:conic-gradient(red,blue,red)}</style>
<div id=x></div><p>Usage page</p><div id=list></div><script>
const load=n=>new Promise(r=>{const s=document.createElement('script');s.src='/a/'+n+'.js';s.onload=s.onerror=r;document.head.append(s)});
const row=n=>{const d=document.createElement('div');d.innerHTML='<img src="/i/'+n+'.png" width=20 height=20><b>row '+n+'</b>'+'<span>text </span>'.repeat(60);document.getElementById('list').append(d);d.offsetHeight};
const work=ms=>{const t=performance.now();let a=[];while(performance.now()-t<ms)a.push({v:Math.random()});return a.length};
(async()=>{await Promise.all(Array.from({length:60},(_,n)=>load(n)));for(let n=0;n<40;n++){row(n);work(4)}
${data ? `fetch('${org}usage').then(r=>r.json()).then(o=>window.u=o);fetch('${org}prepaid/credits').then(r=>r.json()).then(o=>window.c=o,()=>0);` : ''}
for(let n=60;n<120;n++){await load(n);row(n);work(10)}})();
let k=0;(function f(){document.getElementById('x').style.transform='rotate('+(k++)+'deg)';requestAnimationFrame(f)})();
setInterval(()=>work(3),20);setInterval(()=>fetch('/beat').then(r=>r.text()),1000);
</script>`;
https.createServer({ key: fs.readFileSync(process.argv[2]), cert: fs.readFileSync(process.argv[3]) }, (q, r) => {
  const path = q.url.split('?')[0]; let m;
  const send = (type, body, cache) => { r.writeHead(200, { 'content-type': type, 'cache-control': cache ? 'public,max-age=31536000,immutable' : 'no-store' }); r.end(body); };
  const json = (o, wait = 0) => setTimeout(() => send('application/json', JSON.stringify(o)), wait);
  if (path === '/mode') { mode = q.url.split('?')[1]; return json({ mode }); }
  if (path === '/counts') return json(counts);
  if (path === '/beat') { counts.beat++; return json({}); }
  if ((m = /^\/a\/(\d+)\.js$/.exec(path))) { counts.script++; return send('text/javascript', chunks[+m[1]], true); }
  if (path.startsWith('/i/')) { counts.image++; return send('image/png', png, true); }
  if (path === '/f.woff2') { counts.font++; r.writeHead(404); return r.end(); }
  if (path === '/settings/usage') {
    counts.usage++;
    if (mode === 'login') { r.writeHead(302, { location: '/login?returnTo=x' }); return r.end(); }
    return send('text/html', page(true));
  }
  if (path === '/login') { counts.login++; return send('text/html', page(false)); }
  if (path === org + 'usage') return json({ five_hour: { utilization: 17, resets_at: '2027-01-01T00:00:00Z' }, seven_day: { utilization: 42, resets_at: '2027-01-02T00:00:00Z' } }, 250);
  if (path === org + 'prepaid/credits' && mode !== 'nocredit') return json({ amount: 3863 }, 450);
  r.writeHead(404); r.end();
}).listen(8443, '127.0.0.1', () => console.log('listening'));
