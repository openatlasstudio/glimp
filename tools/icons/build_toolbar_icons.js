// Genereert src/Glimp/Icons.cs uit Lucide-iconen (ISC-licentie).
// Gebruik:  cd tools/icons && npm install && node build_toolbar_icons.js
const fs = require('fs'), path = require('path'), svgpath = require('svgpath');
const dir = path.join(__dirname, 'node_modules/lucide-static/icons/');
const map = { Pen:'pencil', Arrow:'arrow-up-right', Rect:'square', Ellipse:'circle', Marker:'highlighter', Text:'type',
  Eraser:'eraser', Undo:'undo-2', Redo:'redo-2', Pin:'pin', Ocr:'scan-text', Print:'printer', Copy:'copy', Save:'save',
  Close:'x', Settings:'settings', Blur:'droplets' };
const num = v => (+(+v).toFixed(3)).toString();
const norm = d => { const o = []; svgpath(d).abs().unshort().iterate(s => { o.push(s[0] + ' ' + s.slice(1).map(num).join(' ')); }); return o.join(' '); };
function toPath(tag, a) {
  const g = k => +(a[k] || 0);
  if (tag === 'path') return norm(a.d);
  if (tag === 'line') return `M ${g('x1')} ${g('y1')} L ${g('x2')} ${g('y2')}`;
  if (tag === 'polyline' || tag === 'polygon') { const p = a.points.trim().split(/[\s,]+/).map(Number); let s = `M ${p[0]} ${p[1]}`; for (let i = 2; i < p.length; i += 2) s += ` L ${p[i]} ${p[i+1]}`; return tag === 'polygon' ? s + ' Z' : s; }
  if (tag === 'circle') { const cx = g('cx'), cy = g('cy'), r = g('r'); return `M ${num(cx-r)} ${cy} A ${r} ${r} 0 1 1 ${num(cx+r)} ${cy} A ${r} ${r} 0 1 1 ${num(cx-r)} ${cy} Z`; }
  if (tag === 'rect') { const x = g('x'), y = g('y'), w = g('width'), h = g('height'), r = +(a.rx || a.ry || 0);
    if (!r) return `M ${x} ${y} L ${x+w} ${y} L ${x+w} ${y+h} L ${x} ${y+h} Z`;
    return norm(`M${x+r} ${y}H${x+w-r}A${r} ${r} 0 0 1 ${x+w} ${y+r}V${y+h-r}A${r} ${r} 0 0 1 ${x+w-r} ${y+h}H${x+r}A${r} ${r} 0 0 1 ${x} ${y+h-r}V${y+r}A${r} ${r} 0 0 1 ${x+r} ${y}Z`); }
  throw new Error('onbekend element ' + tag);
}
const res = {};
for (const [k, f] of Object.entries(map)) {
  const s = fs.readFileSync(dir + f + '.svg', 'utf8'), parts = [];
  for (const m of s.matchAll(/<(path|line|polyline|polygon|circle|rect)\s([^>]*?)\/>/g)) {
    const a = {}; for (const am of m[2].matchAll(/([\w-]+)="([^"]*)"/g)) a[am[1]] = am[2];
    parts.push(toPath(m[1], a));
  }
  res[k] = parts.join(' ');
}
res.Line = 'M 5 19 L 19 5';
res.Redact = 'M 5 3 H 19 A 2 2 0 0 1 21 5 V 19 A 2 2 0 0 1 19 21 H 5 A 2 2 0 0 1 3 19 V 5 A 2 2 0 0 1 5 3 Z M 3 11 L 11 3 M 3 19 L 19 3 M 11 21 L 21 11';
res.Privacy = 'M 20 13 C 20 18 16.5 20.5 12.34 21.95 A 1 1 0 0 1 11.67 21.94 C 7.5 20.5 4 18 4 13 V 6 A 1 1 0 0 1 5 5 C 7 5 9.5 3.8 11.24 2.28 A 1.17 1.17 0 0 1 12.76 2.28 C 14.51 3.81 17 5 19 5 A 1 1 0 0 1 20 6 Z M 9 12 L 11 14 L 15 10'; // Lucide shield-check
res.Number ='M 3 12 A 9 9 0 1 1 21 12 A 9 9 0 1 1 3 12 Z M 10 9.5 L 12.5 8 L 12.5 16 M 10 16 L 15 16';
let cs = '// Iconen afgeleid van Lucide (https://lucide.dev), ISC-licentie. Zie THIRD-PARTY-NOTICES.md.\n// Gegenereerd door tools/icons/build_toolbar_icons.js\nnamespace Glimp;\n\ninternal static class Icons\n{\n';
for (const [k, v] of Object.entries(res)) cs += `    public const string ${k} = "${v}";\n`;
fs.writeFileSync(path.join(__dirname, '../../src/Glimp/Icons.cs'), cs + '}\n');
console.log('Icons.cs bijgewerkt');
