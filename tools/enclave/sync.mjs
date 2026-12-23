// Keeps src/Aviary/Enclave/Core equal to the source those rules are written and tested in.
//
//   node tools/enclave/sync.mjs [--from <source folder>]                  copy the originals in again
//   node tools/enclave/sync.mjs --check                                   change nothing, fail on any difference
//
// Aviary carries COPIES, compiled straight in, instead of a project reference: Aviary's repository has to
// build on its own, and packages.lock.json stays exactly as it is. The price of a copy is that it can drift,
// so every copy names its original and holds a hash of its own body. --check always proves nobody edited a
// copy by hand; when the originals are on this computer it also proves the copies are up to date.
//
// Never edit a file in src/Aviary/Enclave/Core. Change the original, test it there, then run this.
import { createHash } from 'node:crypto';
import { existsSync, mkdirSync, readFileSync, readdirSync, writeFileSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const repo = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../..');
const target = path.join(repo, 'src/Aviary/Enclave/Core');
const args = process.argv.slice(2);
const check = args.includes('--check');
const app = path.resolve(args.includes('--from') ? args[args.indexOf('--from') + 1] : path.join(repo, '../Wally Secure Enclave'));

// Left out on purpose: ListFetcher (it downloads), FireWallService and LearningLog (they write). Aviary only reads.
const CORE = ['DomainSet.cs', 'Engine.cs', 'HostName.cs', 'KnownRealSites.cs', 'ListProviders.cs', 'ListStore.cs', 'LookAlike.cs', 'Models.cs', 'PublicSuffixes.cs'];
const APP = ['RequestGuard.cs'];

// The only words that are changed on the way: how one entry was checked by hand names places that do not belong in a public repository.
const trim = { 'KnownRealSites.cs': text => text.replace(/, including servers inside [^."]*(?=\.)/, '') };

const lf = text => text.replace(/^\uFEFF/, '').replace(/\r\n/g, '\n');
const hash = text => createHash('sha256').update(text).digest('hex');

function originals() {
  const project = path.join(app, 'src/Core/WallySecureEnclave.Core.csproj');
  if (!existsSync(project)) return null;
  const reference = readFileSync(project, 'utf8').match(/ProjectReference Include="([^"]*WallyFireWall\.Core\.csproj)"/);
  const core = reference && path.dirname(path.resolve(path.dirname(project), reference[1].replace(/\\/g, '/')));
  if (!core || !existsSync(core)) return null;
  return new Map([...CORE.map(f => [f, path.join(core, f)]), ...APP.map(f => [f, path.join(app, 'src/Core', f)])]);
}

function copyOf(name, original) {
  const text = lf(readFileSync(original, 'utf8'));
  const body = (trim[name] ? trim[name](text) : text).trimEnd() + '\n';
  return '// A copy, made by tools/enclave/sync.mjs. Change the original, never this file.\n' +
    '// body-sha256: ' + hash(body) + '\n' + body;
}

const problems = [];
const from = originals();
if (!check) {
  if (!from) { console.error('The originals were not found at ' + app + '. Say where they are with --from.'); process.exit(1); }
  mkdirSync(target, { recursive: true });
  for (const [name, original] of from) {
    const file = path.join(target, name), text = copyOf(name, original);
    if (existsSync(file) && lf(readFileSync(file, 'utf8')) === text) continue;
    writeFileSync(file, text);
    console.log('copied ' + name);
  }
}

const expected = [...CORE, ...APP].sort();
const present = existsSync(target) ? readdirSync(target).sort() : [];
if (present.join() !== expected.join()) problems.push('the folder should hold exactly: ' + expected.join(', '));
for (const name of present) {
  const text = lf(readFileSync(path.join(target, name), 'utf8'));
  const head = text.match(/^\/\/ A copy[^\n]*\n\/\/ body-sha256: ([0-9a-f]{64})\n/);
  if (!head) problems.push(name + ' has no copy header');
  else if (hash(text.slice(head[0].length)) !== head[1]) problems.push(name + ' was edited by hand');
  else if (from?.has(name) && copyOf(name, from.get(name)) !== text) problems.push(name + ' is older than its original: run tools/enclave/sync.mjs');
}
if (problems.length) { for (const p of problems) console.error('PROBLEM ' + p); process.exit(1); }
console.log('PASS ' + present.length + ' copies are whole' + (from ? ' and equal to their originals' : ' (the originals are not on this computer)'));
