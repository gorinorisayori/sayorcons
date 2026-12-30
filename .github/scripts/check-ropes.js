// checks workshop styles. only ever READS what ppl send in, never runs any of it.
// node check-ropes.js pr    -> checks the pull request in the event, comments and labels it
// node check-ropes.js all   -> checks every style that's in workshop/ right now
// node check-ropes.js test  -> tries the checker on good and bad made up styles
const fs = require('fs'), path = require('path');
const MAX = 4 * 1024 * 1024, MAX_FILES = 10, MARK = '<!-- rope-check -->';

// names come from strangers: no markdown, no @mentions, no links
const safe = (s, n = 60) => '`' + String(s).replace(/[`\r\n<>]/g, ' ').replace(/@/g, '(at)').slice(0, n).trim() + '`';
const isObj = v => v !== null && typeof v === 'object' && !Array.isArray(v);
const isPic = s => {
  if (typeof s !== 'string' || !/^[A-Za-z0-9+/]+={0,2}$/.test(s)) return false;
  const b = Buffer.from(s.slice(0, 16), 'base64');
  return b.subarray(0, 4).equals(Buffer.from([0x89, 0x50, 0x4e, 0x47])) || b.subarray(0, 3).equals(Buffer.from([0xff, 0xd8, 0xff]));
};

function checkRope(buf) {
  const bad = [], look = [];
  if (buf.length > MAX) return { bad: [`it's ${(buf.length / 1048576).toFixed(1)} mb, the max is 4 mb`], look };
  let r;
  try { r = JSON.parse(buf.toString('utf8').replace(/^\uFEFF/, '')); } catch { return { bad: ["it isn't a valid .rope, it can't be read"], look }; }
  if (!isObj(r) || !isObj(r.style)) return { bad: ["it isn't a valid .rope, there's no style in it"], look };
  const s = r.style, text = k => (typeof s[k] === 'string' ? s[k].trim() : '');
  if (!text('name')) bad.push('it has no name'); else if (text('name').length > 40) bad.push('the name is over 40 letters');
  if (!text('author')) bad.push('it doesn\'t say who made it ("made by" is empty)');
  if (!s.preview) bad.push('it has no preview pic, export it again from sayorcons'); else if (!isPic(s.preview)) bad.push("the preview pic isn't a real picture");
  if (['name', 'author', 'about'].some(k => /https?:|www\.|discord\.gg|\.(com|net|gg|xyz)\b/i.test(text(k)))) bad.push('it has a link in its text');
  if (s.backImage) { if (isPic(s.backImage)) look.push('has its own background pic'); else bad.push("the background pic isn't a real picture"); }
  const icons = isObj(r.icons) ? Object.values(r.icons).filter(isObj) : [], pics = icons.filter(i => i.image);
  if (icons.some(i => (i.image && !isPic(i.image)) || (i.mask && !isPic(i.mask)) || (isObj(i.style) && i.style.backImage && !isPic(i.style.backImage)))) bad.push("one of the icon pics isn't a real picture");
  if (icons.some(i => isObj(i.style) && i.style.backImage)) look.push("has a background pic on a single icon");
  if (pics.length) look.push(`has ${pics.length} own icon pic${pics.length > 1 ? 's' : ''}`);
  return { bad, look, name: text('name'), author: text('author') };
}

// files: [{ filename, status, sha }], get(sha) -> Buffer
async function checkFiles(files, get) {
  const out = [];
  if (files.length > MAX_FILES) return [{ file: `${files.length} files`, bad: [`that's a lot, max ${MAX_FILES} styles at once`], look: [] }];
  for (const f of files) {
    const m = /^workshop\/([^/]+)\.rope$/i.exec(f.filename);
    if (!m) { out.push({ file: f.filename, bad: ["only .rope files in the workshop folder can be changed here"], look: [] }); continue; }
    if (f.status !== 'added') { out.push({ file: f.filename, bad: ["it changes or removes a style that's already in the workshop"], look: [] }); continue; }
    if (m[1].length > 60) { out.push({ file: f.filename, bad: ['the file name is too long'], look: [] }); continue; }
    let r; try { r = checkRope(await get(f.sha)); } catch { r = { bad: ["couldn't open it"], look: [] }; }
    out.push({ file: f.filename, ...r });
  }
  if (!out.length) out.push({ file: 'nothing', bad: ['no files in here'], look: [] });
  return out;
}

function report(list) {
  const ok = list.every(r => !r.bad.length), lines = [MARK, ok ? '**looks good!** just waiting for a human to say yes.' : '**hey! something went wrong...** here\'s what to fix:', ''];
  for (const r of list) {
    lines.push(`- ${r.bad.length ? '❌' : '✅'} ${safe(r.file.replace(/^workshop\//, ''), 80)}${r.name && !r.bad.length ? `: ${safe(r.name)} by ${safe(r.author)}` : ''}`);
    for (const b of r.bad) lines.push(`  - ${b}`);
    for (const l of r.look) lines.push(`  - for the mod: ${l}, have a look at it`);
  }
  lines.push('', ok ? "<sub>this only checks the file. pics and names still need a human look.</sub>" : '<sub>fix it and add the file again, this checks by itself.</sub>');
  return { ok, body: lines.join('\n') };
}

async function pr(ev = JSON.parse(fs.readFileSync(process.env.GITHUB_EVENT_PATH, "utf8"))) {
  const n = ev.pull_request.number, base = `https://api.github.com/repos/${process.env.GITHUB_REPOSITORY}`;
  const api = async (url, method = 'GET', body) => {
    const r = await fetch(base + url, { method, body: body && JSON.stringify(body), headers: { authorization: `Bearer ${process.env.GITHUB_TOKEN}`, accept: 'application/vnd.github+json', 'user-agent': 'sayorcons-rope-check' } });
    if (!r.ok && !(method === 'DELETE' && r.status === 404)) throw new Error(`${method} ${url} -> ${r.status}`);
    return r.status === 204 || method === 'DELETE' ? null : r.json();
  };
  const files = await api(`/pulls/${n}/files?per_page=100`);
  const old = (await api(`/issues/${n}/comments?per_page=100`)).find(c => c.user.type === "Bot" && c.body.startsWith(MARK));
  // normal code changes aren't the workshop's business
  if (!old && ev.pull_request.changed_files <= files.length && !files.some(f => f.filename.startsWith("workshop/"))) { console.log("no workshop files in here, nothing to check"); return true; }
  const { ok, body } = report(await checkFiles(files, async sha => Buffer.from((await api(`/git/blobs/${sha}`)).content, "base64")));
  if (old) await api(`/issues/comments/${old.id}`, 'PATCH', { body }); else await api(`/issues/${n}/comments`, 'POST', { body });
  await api(`/issues/${n}/labels/${encodeURIComponent(ok ? 'needs fixing' : 'looks good')}`, 'DELETE');
  await api(`/issues/${n}/labels`, 'POST', { labels: [ok ? 'looks good' : 'needs fixing'] });
  console.log(body); return ok;
}

function all() {
  const dir = path.join(__dirname, '..', '..', 'workshop'), list = fs.readdirSync(dir).filter(f => /\.rope$/i.test(f)).map(f => ({ file: f, ...checkRope(fs.readFileSync(path.join(dir, f))) }));
  console.log(report(list).body); return list.length > 0 && list.every(r => !r.bad.length);
}

async function test() {
  const png = Buffer.from([0x89, 0x50, 0x4e, 0x47, 13, 10, 26, 10, 0, 0, 0, 13]).toString('base64'); let fails = 0;
  const say = (ok, what) => { console.log((ok ? 'ok    ' : 'FAIL  ') + what); if (!ok) fails++; };
  const rope = (style, more) => Buffer.from(JSON.stringify({ style: { name: 'a', author: 'b', preview: png, ...style }, ...more }));
  const one = (buf, f = {}) => checkFiles([{ filename: 'workshop/x.rope', status: 'added', sha: '1', ...f }], async () => buf);
  const bad = async (what, buf, f) => say((await one(buf, f))[0].bad.length > 0, 'says no to ' + what);
  say((await one(rope({})))[0].bad.length === 0, 'says yes to a normal style');
  say((await one(Buffer.concat([Buffer.from([0xef, 0xbb, 0xbf]), rope({})])))[0].bad.length === 0, 'says yes to one saved with a bom');
  await bad('junk', Buffer.from('{ nope')); await bad('a list', Buffer.from('[]')); await bad('null', Buffer.from('null')); await bad('no style', Buffer.from('{}')); await bad('an empty file', Buffer.alloc(0));
  await bad('over 4 mb', Buffer.alloc(MAX + 1, 32)); await bad('no name', rope({ name: ' ' })); await bad('no author', rope({ author: undefined })); await bad('no preview', rope({ preview: undefined }));
  await bad('a fake preview', rope({ preview: Buffer.from('MZ not a pic').toString('base64') })); await bad('a link', rope({ about: 'go to discord.gg/abc' })); await bad('a fake icon pic', rope({}, { icons: { a: { image: 'aaaa' } } }));
  await bad('changing the program', rope({}), { filename: 'src/Look.cs' }); await bad('changing featured.txt', rope({}), { filename: 'workshop/featured.txt' }); await bad('changing the checker', rope({}), { filename: '.github/workflows/workshop.yml' });
  await bad('a folder inside workshop', rope({}), { filename: 'workshop/a/x.rope' }); await bad('replacing a style', rope({}), { status: 'modified' }); await bad('deleting a style', rope({}), { status: 'removed' }); await bad('renaming a style', rope({}), { status: 'renamed' });
  say((await checkFiles(Array(11).fill({ filename: 'workshop/x.rope', status: 'added', sha: '1' }), async () => rope({})))[0].bad.length > 0, 'says no to 11 at once');
  say((await one(rope({}, { icons: { a: { image: png } } })))[0].look.length === 1, 'tells the mod about own pics');
  const evil = report([{ file: 'workshop/x`@everyone`\n# hi.rope', bad: [], look: [], name: '`@someone` <img src=x>\n# big', author: '[a](http://b)' }]).body;
  say(!/@/.test(evil) && !/<img/.test(evil) && !/^#/m.test(evil), "names can't ping ppl or mess up the comment");
  await bad("a fake mask", rope({}, { icons: { a: { mask: "aaaa" } } })); await bad("a fake pic in one icon's own style", rope({}, { icons: { a: { style: { backImage: "aaaa" } } } }));

  // the whole trip, with a pretend github
  const real = globalThis.fetch, log = console.log; let calls;
  const trip = async (files, buf, comments = [], count = files.length) => {
    calls = [];
    globalThis.fetch = async (url, o) => {
      const p = String(url).replace(/^.*?\/repos\/[^\/]*\/?[^\/]*(?=\/(pulls|issues|git)\/)/, ""); calls.push(`${o.method} ${p} ${o.body || ""}`);
      const data = p.includes("/files") ? files : p.includes("/blobs/") ? { content: buf.toString("base64") } : o.method === "GET" ? comments : {};
      return { ok: true, status: 200, json: async () => data };
    };
    console.log = () => {};
    try { return await pr({ pull_request: { number: 7, changed_files: count } }); } finally { globalThis.fetch = real; console.log = log; }
  };
  const did = t => calls.some(c => c.startsWith(t)), add = [{ filename: "workshop/x.rope", status: "added", sha: "1" }], mine = [{ id: 5, user: { type: "Bot" }, body: MARK + " hi" }];
  say(await trip(add, rope({})) === true && did("POST /issues/7/comments") && calls.some(c => c.startsWith("POST /issues/7/labels") && c.includes("looks good")), "good style: comments and labels it looks good");
  say(await trip(add, Buffer.from("nope")) === false && calls.some(c => c.startsWith("POST /issues/7/labels") && c.includes("needs fixing")), "bad style: fails and labels it needs fixing");
  say(await trip(add, rope({}), mine) === true && did("PATCH /issues/comments/5") && !did("POST /issues/7/comments"), "fixed style: edits its old comment, no spam");
  say(await trip(add, rope({}), [{ id: 6, user: { type: "User" }, body: MARK }]) === true && !did("PATCH"), "never edits a comment someone faked");
  say(await trip([{ filename: "src/Look.cs", status: "modified", sha: "1" }], rope({})) === true && !did("POST"), "stays quiet on normal code changes");
  say(await trip([{ filename: "src/Look.cs", status: "modified", sha: "1" }], rope({}), mine) === false, "a style swapped for code later loses its looks good");
  say(await trip(Array(100).fill({ filename: "a.txt", status: "added", sha: "1" }), rope({}), [], 150) === false, "can't hide a style in a huge pile of files");
  return fails === 0;
}

({ pr, all: async () => all(), test }[process.argv[2]] || (async () => false))().then(ok => { process.exitCode = ok ? 0 : 1; }, e => { console.error(e.message); process.exitCode = 1; });
