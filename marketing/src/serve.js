import http from 'node:http'
import { existsSync, readFileSync, statSync } from 'node:fs'
import { extname, resolve, sep } from 'node:path'
const base = resolve('dist')
const types = {
  '.html': 'text/html; charset=utf-8',
  '.js': 'text/javascript',
  '.css': 'text/css',
  '.webp': 'image/webp',
  '.jpg': 'image/jpeg',
  '.svg': 'image/svg+xml',
  '.woff2': 'font/woff2',
  '.xml': 'application/xml',
  '.txt': 'text/plain',
}
const server = http.createServer((req, res) => {
  let path = resolve(base, '.' + req.url.split('?')[0])
  if ((path === base || path.startsWith(base + sep)) && existsSync(path)) {
    if (statSync(path).isDirectory()) path += '/index.html'
    if (existsSync(path)) {
      res.setHeader('Content-Type', types[extname(path)] || 'application/octet-stream')
      return res.end(readFileSync(path))
    }
  }
  res.writeHead(404, { 'Content-Type': 'text/html' }).end(readFileSync('dist/404.html'))
})
server.listen(process.env.PORT || 3000, '0.0.0.0')
