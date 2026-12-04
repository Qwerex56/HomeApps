#!/usr/bin/env node
// HomeApps' one version, kept in step everywhere it has to be written down.
//
//   node scripts/version.mjs            prints the version (Directory.Build.props is the source)
//   node scripts/version.mjs 3.2.0      sets it everywhere and renames CHANGELOG.md's "## Unreleased" to "## 3.2.0"
//   node scripts/version.mjs --check    fails when a file disagrees with Directory.Build.props
//   node scripts/version.mjs --check 3.2.0   ... or with the given version (the release workflow passes the tag)
//
// Where it lives: Directory.Build.props (every .NET project), the web app, @home-apps/plugin-sdk, the HomeMix npm
// packages with their @home-apps/* dependencies, the create-homemix templates (^version and requires.homeApps) and
// both package-lock.json files. Image tags in the compose files carry no version. Official add-ons
// (homemix/official) have versions of their own and are left alone.
import { readFileSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const props = 'Directory.Build.props';
const packages = [
  'src/Web/package.json',
  'src/Web/plugin-sdk/package.json',
  'src/Web/homemix/package.json',
  'src/Web/homemix/sdk/package.json',
  'src/Web/homemix/css/package.json',
  'src/Web/homemix/vue/package.json',
  'src/Web/homemix/cli/package.json',
  'src/Web/homemix/create-homemix/package.json',
];
const templates = ['vanilla', 'vue'].map(t => `src/Web/homemix/create-homemix/templates/${t}`);
const locks = ['src/Web/package-lock.json', 'src/Web/homemix/package-lock.json'];
// The homemix workspace root is private and keeps its own version.
const ownVersion = new Set(['src/Web/homemix/package.json']);
// Workspace folders in src/Web/homemix/package-lock.json that are our packages.
const workspaces = ['sdk', 'css', 'vue', 'cli', 'create-homemix'];

const read = file => readFileSync(join(root, file), 'utf8');
const write = (file, text) => writeFileSync(join(root, file), text);
const semver = /^\d+\.\d+\.\d+$/;
const homeAppsDependency = /("@home-apps\/[a-z-]+": ")(\^?)\d+\.\d+\.\d+(")/g;

const current = () => {
  const match = read(props).match(/<Version>(.+?)<\/Version>/);
  if (!match) throw new Error(`${props} has no <Version>.`);
  return match[1];
};

/** Every place and the version written there, for --check. */
function found() {
  const places = [[props, current()]];
  for (const file of packages) {
    const json = JSON.parse(read(file));
    if (!ownVersion.has(file)) places.push([file, json.version]);
    for (const section of ['dependencies', 'devDependencies', 'peerDependencies']) {
      for (const [name, range] of Object.entries(json[section] ?? {})) {
        if (name.startsWith('@home-apps/')) places.push([`${file} ${name}`, range.replace(/^\^/, '')]);
      }
    }
  }
  for (const dir of templates) {
    const json = JSON.parse(read(`${dir}/package.json`));
    for (const [name, range] of Object.entries({ ...json.dependencies, ...json.devDependencies })) {
      if (name.startsWith('@home-apps/')) places.push([`${dir}/package.json ${name}`, range.replace(/^\^/, '')]);
    }
    places.push([`${dir}/public/homemix.json requires.homeApps`, JSON.parse(read(`${dir}/public/homemix.json`)).requires?.homeApps]);
  }
  const web = JSON.parse(read(locks[0]));
  places.push([`${locks[0]}`, web.version], [`${locks[0]} packages[""]`, web.packages[''].version]);
  const homemix = JSON.parse(read(locks[1]));
  for (const ws of workspaces) {
    const entry = homemix.packages[ws];
    places.push([`${locks[1]} ${ws}`, entry.version]);
    for (const [name, range] of Object.entries(entry.dependencies ?? {})) {
      if (name.startsWith('@home-apps/')) places.push([`${locks[1]} ${ws} ${name}`, range.replace(/^\^/, '')]);
    }
  }
  return places;
}

function set(version) {
  write(props, read(props).replace(/<Version>.+?<\/Version>/, `<Version>${version}</Version>`));
  for (const file of packages) {
    let text = read(file);
    if (!ownVersion.has(file)) text = text.replace(/("version": ")[^"]+(")/, `$1${version}$2`);
    write(file, text.replace(homeAppsDependency, `$1$2${version}$3`));
  }
  for (const dir of templates) {
    write(`${dir}/package.json`, read(`${dir}/package.json`).replace(homeAppsDependency, `$1$2${version}$3`));
    const manifest = `${dir}/public/homemix.json`;
    write(manifest, read(manifest).replace(/("homeApps": ")[^"]+(")/, `$1${version}$2`));
  }
  const web = JSON.parse(read(locks[0]));
  web.version = version;
  web.packages[''].version = version;
  write(locks[0], JSON.stringify(web, null, 2) + '\n');
  const homemix = JSON.parse(read(locks[1]));
  for (const ws of workspaces) {
    const entry = homemix.packages[ws];
    entry.version = version;
    for (const name of Object.keys(entry.dependencies ?? {})) {
      if (name.startsWith('@home-apps/')) entry.dependencies[name] = entry.dependencies[name].startsWith('^') ? `^${version}` : version;
    }
  }
  write(locks[1], JSON.stringify(homemix, null, 2) + '\n');

  const changelog = read('CHANGELOG.md');
  const heading = `## ${version}`;
  if (!changelog.split('\n').some(line => line === heading || line.startsWith(`${heading} `))) {
    write('CHANGELOG.md', changelog.replace(/^## Unreleased$/m, `## ${version}`));
  }
}

const [first, second] = process.argv.slice(2);
if (!first) {
  console.log(current());
} else if (first === '--check') {
  const expected = (second ?? current()).replace(/^[vV]/, '');
  const wrong = found().filter(([, v]) => v !== expected);
  for (const [place, v] of wrong) console.error(`${place}: ${v ?? '(missing)'} instead of ${expected}`);
  if (wrong.length) {
    console.error(`Run: node scripts/version.mjs ${expected}`);
    process.exit(1);
  }
  console.log(`Version ${expected} everywhere.`);
} else if (semver.test(first.replace(/^[vV]/, ''))) {
  const version = first.replace(/^[vV]/, '');
  set(version);
  console.log(`Version ${version} set. Review with git diff, then commit.`);
} else {
  console.error('Usage: node scripts/version.mjs [<x.y.z> | --check [<x.y.z>]]');
  process.exit(2);
}
