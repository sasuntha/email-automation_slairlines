// Minimal static file server for client/dist/portal with /api proxy to the API.
// Development aid for UI checks only; production uses the Angular proxy or a real web server.
const http = require('http');
const fs = require('fs');
const path = require('path');

const dist = path.join(__dirname, '..', 'client', 'dist', 'portal', 'browser');
const types = {
  '.html': 'text/html', '.js': 'text/javascript', '.css': 'text/css', '.png': 'image/png',
  '.svg': 'image/svg+xml', '.ico': 'image/x-icon', '.woff2': 'font/woff2', '.json': 'application/json',
};

http.createServer((req, res) => {
  if (req.url.startsWith('/api/')) {
    const proxy = http.request({ hostname: '127.0.0.1', port: 5099, path: req.url, method: req.method,
      headers: { ...req.headers, host: '127.0.0.1:5099' } },
      pr => { res.writeHead(pr.statusCode, pr.headers); pr.pipe(res); });
    proxy.on('error', () => { res.writeHead(502, { 'content-type': 'application/json' }); res.end('{"error":{"code":"BAD_GATEWAY"}}'); });
    req.pipe(proxy);
    return;
  }
  let p = path.join(dist, req.url === '/' ? 'index.html' : req.url.split('?')[0]);
  if (!p.startsWith(dist) || !fs.existsSync(p) || fs.statSync(p).isDirectory()) p = path.join(dist, 'index.html');
  res.writeHead(200, { 'content-type': types[path.extname(p)] ?? 'application/octet-stream' });
  fs.createReadStream(p).pipe(res);
}).listen(4200, () => console.log('static+proxy on :4200'));
