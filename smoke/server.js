// claude.ai の代わりをする、試験用のページ。開いている間ずっと動き続ける。
const https = require('https'), fs = require('fs');
let mode = 'ok';
const counts = { usage: 0, login: 0, beat: 0 };
const busy = `<div id=x style="width:300px;height:300px;background:conic-gradient(red,blue,red)"></div><p>Usage page</p><script>
let n=0;(function f(){document.getElementById('x').style.transform='rotate('+(n++)+'deg)';requestAnimationFrame(f)})();
setInterval(()=>{const t=performance.now();while(performance.now()-t<3);},20);
setInterval(()=>fetch('/beat'),1000);
</script>`;
const org = '/api/organizations/00000000-0000-0000-0000-000000000000/';
https.createServer({ key: fs.readFileSync(process.argv[2]), cert: fs.readFileSync(process.argv[3]) }, (q, r) => {
  const path = q.url.split('?')[0];
  const html = t => { r.writeHead(200, { 'content-type': 'text/html' }); r.end('<!doctype html><title>t</title>' + t); };
  const json = o => { r.writeHead(200, { 'content-type': 'application/json' }); r.end(JSON.stringify(o)); };
  if (path === '/mode') { mode = q.url.split('?')[1]; return json({ mode }); }
  if (path === '/counts') return json(counts);
  if (path === '/beat') { counts.beat++; return json({}); }
  if (path === '/settings/usage') {
    counts.usage++;
    if (mode === 'login') { r.writeHead(302, { location: '/login?returnTo=x' }); return r.end(); }
    return html(busy + `<script>setTimeout(()=>{fetch('${org}usage');fetch('${org}prepaid/credits')},700)</script>`);
  }
  if (path === '/login') { counts.login++; return html(busy); }
  if (path === org + 'usage') return json({ five_hour: { utilization: 17, resets_at: '2027-01-01T00:00:00Z' }, seven_day: { utilization: 42, resets_at: '2027-01-02T00:00:00Z' } });
  if (path === org + 'prepaid/credits') return json({ amount: 3863 });
  r.writeHead(404); r.end();
}).listen(8443, '127.0.0.1', () => console.log('listening'));
