// 1 回の読み取りの間の、通信(種類・相手)とスレッドごとの CPU 時間をまとめる。
(async () => {
  const base = 'http://127.0.0.1:9222', get = p => fetch(base + p).then(r => r.json());
  const open = url => new Promise(ok => { const ws = new WebSocket(url); let id = 0; const wait = new Map(), on = [];
    ws.onmessage = e => { const m = JSON.parse(e.data); if (m.id) wait.get(m.id)?.(m.result ?? m.error); else on.forEach(f => f(m)); };
    ws.onopen = () => ok({ send: (method, params = {}) => new Promise(r => { wait.set(++id, r); ws.send(JSON.stringify({ id, method, params })); }), on: f => on.push(f) }); });
  const browser = await open((await get('/json/version')).webSocketDebuggerUrl);
  const list = await get('/json/list'); console.log(list.map(t => t.type + ' ' + t.url).join('\n'));
  const page = await open(list.find(t => t.type === 'page' || t.type === 'webview').webSocketDebuggerUrl);
  const reqs = new Map(), events = [];
  page.on(m => {
    if (m.method === 'Network.requestWillBeSent') reqs.set(m.params.requestId, { host: new URL(m.params.request.url).host, path: m.params.request.url.split('?')[0].slice(0, 110), type: m.params.type, bytes: 0, t: m.params.timestamp });
    if (m.method === 'Network.dataReceived') { const r = reqs.get(m.params.requestId); if (r) r.bytes += m.params.dataLength; }
  });
  await page.send('Network.enable');
  browser.on(m => { if (m.method === 'Tracing.dataCollected') events.push(...m.params.value); });
  const finished = new Promise(r => browser.on(m => m.method === 'Tracing.tracingComplete' && r()));
  await browser.send('Tracing.start', { transferMode: 'ReportEvents', traceConfig: { includedCategories: ['toplevel', 'devtools.timeline', 'v8', 'disabled-by-default-v8.compile', 'gpu', 'cc'] } });
  await new Promise(r => setTimeout(r, 16000));
  await browser.send('Tracing.end'); await finished;
  const add = (m, k, v) => m.set(k, (m.get(k) ?? 0) + v), top = (m, n = 14) => [...m].sort((a, b) => b[1] - a[1]).slice(0, n).map(([k, v]) => `  ${(v / 1000).toFixed(0).padStart(6)} ms  ${k}`).join('\n');
  const names = new Map(), procs = new Map();
  for (const e of events) if (e.ph === 'M') { if (e.name === 'thread_name') names.set(e.pid + '/' + e.tid, e.args.name); if (e.name === 'process_name') procs.set(e.pid, e.args.name); }
  const threads = new Map(), kinds = new Map(), all = new Map();
  for (const e of events) if (e.ph === 'X') { const c = e.tdur ?? 0; const th = (procs.get(e.pid) ?? '?') + ' / ' + (names.get(e.pid + '/' + e.tid) ?? '?').replace(/\d+$/, '');
    if (e.name === 'ThreadControllerImpl::RunTask' || e.name === 'ThreadPool_RunTask' || e.name.startsWith('ThreadPool_')) add(threads, th, c);
    add(all, e.name, c); }
  console.log(`events ${events.length}\nCPU by thread (top-level tasks):\n${top(threads)}\nCPU by event (nested, overlaps):\n${top(all, 34)}`);
  const byType = new Map(), byHost = new Map();
  for (const r of reqs.values()) { for (const [m, k] of [[byType, r.type], [byHost, r.host]]) { const v = m.get(k) ?? [0, 0]; v[0]++; v[1] += r.bytes; m.set(k, v); } }
  const show = m => [...m].sort((a, b) => b[1][1] - a[1][1]).map(([k, v]) => `  ${k}: ${v[0]} requests, ${(v[1] / 1024).toFixed(0)} KB`).join('\n');
  console.log(`requests by type:\n${show(byType)}\nrequests by host:\n${show(byHost)}`);
  console.log('largest:\n' + [...reqs.values()].sort((a, b) => b.bytes - a.bytes).slice(0, 12).map(r => `  ${(r.bytes / 1024).toFixed(0)} KB ${r.type} ${r.path}`).join('\n'));
  process.exit(0);
})().catch(e => { console.log('trace failed', e); process.exit(1); });
