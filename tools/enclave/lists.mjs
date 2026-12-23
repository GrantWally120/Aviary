// Makes the lists Wally Secure Enclave ships with: src/Aviary/Enclave/Lists.
//
//   node tools/enclave/lists.mjs --phishing <phishing-domains-ACTIVE.txt> --licence <its LICENSE> --popular <majestic_million.csv> --taken <YYYY-MM-DD>
//   node tools/enclave/lists.mjs --check        change nothing, fail when a file and its record differ
//
// It downloads nothing: it is given files that are already on this computer. --taken is the day they were downloaded, which
// Aviary shows in Settings, so give the real one. Only lists whose licence allows passing them on may be added here; the
// notices are in README.txt and LICENSE-phishing-database.txt beside the lists, and ship with Aviary.
import { createHash } from 'node:crypto';
import { copyFileSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { gunzipSync, gzipSync } from 'node:zlib';

const target = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../../src/Aviary/Enclave/Lists');
const args = process.argv.slice(2);
const given = name => { const i = args.indexOf('--' + name); return i < 0 ? '' : args[i + 1] ?? ''; };
const hash = data => createHash('sha256').update(data).digest('hex');
const stop = message => { console.error('PROBLEM ' + message); process.exit(1); };
const record = path.join(target, 'lists.json');

if (!args.includes('--check')) {
  const taken = given('taken');
  if (!/^\d{4}-\d{2}-\d{2}$/.test(taken)) stop('say with --taken YYYY-MM-DD when the files were downloaded');
  for (const name of ['phishing', 'licence', 'popular']) if (!given(name)) stop('--' + name + ' is missing');

  // Exactly as published, only compressed.
  const phishing = readFileSync(given('phishing'));

  // Only the names, in the order of the ranking, from the top 100,000 rows. README.txt says that this was done.
  const rows = readFileSync(given('popular'), 'utf8').split(/\r?\n/).filter(Boolean).slice(0, 100_001);
  const column = rows[0].split(',').findIndex(f => f.toLowerCase() === 'domain');
  if (column < 0) stop('the popular-sites file has no Domain column');
  const popular = Buffer.from(rows.slice(1).map(r => r.split(',')[column].toLowerCase()).join('\n') + '\n');

  mkdirSync(target, { recursive: true });
  const lists = [];
  for (const [id, data] of [['phishing-database', phishing], ['popular-sites', popular]]) {
    writeFileSync(path.join(target, id + '.txt.gz'), gzipSync(data, { level: 9 }));
    lists.push({ id, file: id + '.txt.gz', taken, bytes: data.length, sha256: hash(data) });
  }
  copyFileSync(given('licence'), path.join(target, 'LICENSE-phishing-database.txt'));
  writeFileSync(record, JSON.stringify({ lists }, null, 2) + '\n');
}

for (const list of JSON.parse(readFileSync(record, 'utf8')).lists) {
  const packed = readFileSync(path.join(target, list.file)), data = gunzipSync(packed);
  if (data.length !== list.bytes || hash(data) !== list.sha256) stop(list.file + ' is not the file lists.json describes');
  console.log(`PASS ${list.file}: ${data.toString('latin1').split('\n').filter(Boolean).length.toLocaleString('en')} lines from ${list.taken}, ${(packed.length / 1e6).toFixed(1)} MB (${(data.length / 1e6).toFixed(1)} MB unpacked)`);
}
