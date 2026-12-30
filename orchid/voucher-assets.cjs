const fs = require('node:fs');
const out = '../RazorPagesMovie/wwwroot/orchid/';
for (const name of ['pdf.min', 'pdf.worker.min']) {
    fs.copyFileSync('node_modules/pdfjs-dist/build/' + name + '.mjs', out + name + '.js');
}
fs.copyFileSync('node_modules/pdfjs-dist/LICENSE', out + 'pdf-license.txt');
