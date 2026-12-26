// Confere idiomas\*.txt com os textos que estao no codigo. Uso: node idiomas/conferir.mjs [arquivo ...]
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url)), root = path.dirname(here), keys = new Set();
for (const dir of ['', 'instalador', 'idiomas']) for (const name of fs.readdirSync(path.join(root, dir))) {
  if (name === 'Trials.cs' || !/\.(cs|xaml)$/.test(name)) continue;
  const text = fs.readFileSync(path.join(root, dir, name), 'utf8');
  if (name.endsWith('.cs')) for (const [, t] of text.matchAll(/\bTr\(\s*"((?:[^"\\]|\\.)*)"/g)) keys.add(JSON.parse(`"${t}"`));
  else {
    for (const [, t] of text.matchAll(/\b(?:Text|Content|Header|ToolTip|Title|AutomationProperties\.Name)="([^"{][^"]*)"/g)) if (/[a-zà-ú]{3}/i.test(t)) keys.add(t);
    for (const [, t] of text.matchAll(/<TextBlock[^>]*>([^<>]*[a-zà-ú]{3}[^<>]*)</gi)) if (t.trim()) keys.add(t.trim());
  }
}
keys.delete('MacFiles');

const marks = t => (t.match(/\{\d\}/g) ?? []).sort().join();
// So com as linhas que mudam em relacao a lingua de base (Lang.Base).
const variants = ['en-GB', 'es-MX', 'fr-CA', 'pt-PT', 'ca-valencia', 'sr-Cyrl-BA'];
const fileNames = ['Nova pasta', 'Imagem colada', 'Texto colado'];
const given = process.argv.slice(2);
let bad = 0;
for (const file of given.length ? given : fs.readdirSync(here).filter(f => f.endsWith('.txt')).map(f => path.join(here, f))) {
  const seen = new Set(), say = t => { bad++; console.log(`${path.basename(file)}: ${t}`); };
  for (const line of fs.readFileSync(file, 'utf8').replace(/^\uFEFF/, '').split(/\r?\n/)) {
    if (line === '' || line[0] === '#') continue;
    const cells = line.split(' | ');
    if (cells.length !== 2 || cells.some(c => c === '' || c !== c.trim())) { say(`linha fora do formato: ${line}`); continue; }
    const [key, text] = cells;
    if (!keys.has(key)) say(`nao existe no codigo: ${key}`);
    if (seen.has(key)) say(`repetido: ${key}`);
    seen.add(key);
    if (marks(key) !== marks(text)) say(`{0} e {1} diferentes: ${line}`);
    if (key.endsWith('…') !== text.endsWith('…')) say(`reticencias diferentes: ${line}`);
    if (key.startsWith('bytes ') && text.split(' ').length !== 5) say(`sao cinco unidades: ${line}`);
    if (/\.\.\./.test(text)) say(`use … no lugar de ...: ${line}`);
    if (fileNames.includes(key) && /[\\/:*?"<>|]/.test(text)) say(`nao serve de nome de arquivo: ${line}`);
  }
  if (!variants.includes(path.basename(file, '.txt'))) for (const key of keys) if (!seen.has(key)) say(`falta: ${key}`);
}
console.log(bad ? `${bad} problemas` : `${keys.size} textos, tudo certo`);
process.exit(bad ? 1 : 0);
