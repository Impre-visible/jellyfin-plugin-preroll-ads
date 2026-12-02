// Minimal stand-in for the Jellyfin server: serves the plugin scripts + a fake jellyfin-web page.
const http = require('http');
const fs = require('fs');
const path = require('path');
const WEB = process.argv[2] || path.join(__dirname, '../../src/Jellyfin.Plugin.PrerollAds/Web');
const PORT = +process.argv[3] || 8097;
const tracks = [];
const routes = {
  '/PrerollAds/ClientScript': [path.join(WEB, 'client.js'), 'text/javascript'],
  '/PrerollAds/VastClient': [path.join(WEB, 'vendor/vast-client.min.js'), 'text/javascript'],
  '/web/index.html': [path.join(__dirname, 'index.html'), 'text/html'],
  '/static/vast.xml': [path.join(__dirname, 'vast.xml'), 'application/xml'],
  '/static/ad.webm': [path.join(__dirname, 'ad.webm'), 'video/webm'],
  '/static/empty.xml': [path.join(__dirname, 'empty.xml'), 'application/xml'],
};
http.createServer((req, res) => {
  const p = req.url.split('?')[0];
  if (p === '/track') { tracks.push(req.url.split('?')[1]); res.writeHead(204, {'Access-Control-Allow-Origin': '*'}); return res.end(); }
  if (p === '/tracklog') { res.writeHead(200, {'Content-Type': 'application/json'}); res.end(JSON.stringify(tracks)); tracks.length = 0; return; }
  if (p === '/slow.xml') { return; /* never answers */ }
  const r = routes[p];
  if (!r || !fs.existsSync(r[0])) { res.writeHead(404); return res.end(); }
  res.writeHead(200, { 'Content-Type': r[1], 'Access-Control-Allow-Origin': '*' });
  fs.createReadStream(r[0]).pipe(res);
}).listen(PORT, () => console.log('listening', PORT));
