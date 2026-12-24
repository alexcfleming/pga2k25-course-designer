// Checks a built 3D view page in a headless browser (Edge or Chrome) with no clicks: it loads the page, drives the
// camera, the walk and the drives replay through the page's own controls on a steady 60 fps clock, checks what each
// one does, saves screenshots and exits 1 on any failure or console error.
//
//   node tools/check-view3d.mjs "<course> - 3D View.html" [--out <folder>] [--browser <path>] [--software] [--keep]
//
// --pictures takes the same six views each time instead, with and without the finished light, on one sheet to score.
// It draws on the graphics card; --software draws on the processor instead (much slower: a second or so a frame).
//
// The page is built first with the CLI:  dotnet run --project src/Pga2K25.Cli -- view3d <file.course> -o <folder>
// Needs Node 22 or later (built-in WebSocket) and Microsoft Edge or Google Chrome.

import { spawn } from "node:child_process";
import { mkdtempSync, readFileSync, writeFileSync, mkdirSync, existsSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join, resolve, basename } from "node:path";
import { pathToFileURL } from "node:url";

const args = process.argv.slice(2);
const opt = (name, fallback) => { const i = args.indexOf(name); return i >= 0 ? args[i + 1] : fallback; };
const page = args.find((a, i) => !a.startsWith("--") && !["--out", "--browser"].includes(args[i - 1]));
if (!page || !existsSync(page)) {
  console.log("usage: node tools/check-view3d.mjs <page.html> [--out folder] [--browser path] [--pictures] [--keep]");
  process.exit(2);
}
const out = resolve(opt("--out", join(tmpdir(), "view3d-check")));
mkdirSync(out, { recursive: true });
const browserPath = opt("--browser", [
  "C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe",
  "C:/Program Files/Microsoft/Edge/Application/msedge.exe",
  "C:/Program Files/Google/Chrome/Application/chrome.exe",
].find(existsSync));
if (!browserPath) { console.log("No Edge or Chrome found; pass --browser <path>."); process.exit(2); }

// A steady clock: the page's animation frames run only when the check asks, 1/60 s apart, so timings are exact
// whatever the machine is doing.
const HARNESS = `(() => {
  let queue = [], t = 0;
  window.requestAnimationFrame = f => { queue.push(f); return queue.length; };
  window.__step = (n = 1) => { for (let i = 0; i < n; i++) { t += 1000 / 60; const q = queue; queue = []; q.forEach(f => f(t)); } return t; };
})();`;

const profile = mkdtempSync(join(tmpdir(), "view3d-browser-"));
const browser = spawn(browserPath, [
  "--headless=new", "--remote-debugging-port=0", `--user-data-dir=${profile}`, "--no-first-run", "--no-default-browser-check",
  ...(args.includes("--software") ? ["--use-angle=swiftshader", "--enable-unsafe-swiftshader"] : ["--enable-gpu", "--ignore-gpu-blocklist"]),
  "--window-size=1280,800", "about:blank",
], { stdio: "ignore" });

let failures = 0;
const results = [];
const check = (name, ok, detail = "") => { results.push({ name, ok, detail }); if (!ok) failures++; console.log(`${ok ? "pass" : "FAIL"}  ${name}${detail ? "  (" + detail + ")" : ""}`); };

try {
  const port = await waitFor(() => {
    const f = join(profile, "DevToolsActivePort");
    return existsSync(f) ? readFileSync(f, "utf8").split("\n")[0].trim() : null;
  }, 20000, "the browser to start");
  const targets = await (await fetch(`http://127.0.0.1:${port}/json/list`)).json();
  const target = targets.find(t => t.type === "page");
  const cdp = await connect(target.webSocketDebuggerUrl);
  const errors = [];
  cdp.on("Runtime.exceptionThrown", p => errors.push(p.exceptionDetails.exception?.description || p.exceptionDetails.text));
  cdp.on("Runtime.consoleAPICalled", p => { if (p.type === "error") errors.push(p.args.map(a => a.value ?? a.description).join(" ")); });
  await cdp.send("Runtime.enable");
  await cdp.send("Page.enable");
  await cdp.send("Emulation.setDeviceMetricsOverride", { width: 1280, height: 800, deviceScaleFactor: 1, mobile: false });
  await cdp.send("Page.addScriptToEvaluateOnNewDocument", { source: HARNESS });
  await cdp.send("Page.navigate", { url: pathToFileURL(resolve(page)).href });
  const js = async (expression) => {
    const r = await cdp.send("Runtime.evaluate", { expression, awaitPromise: true, returnByValue: true });
    if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description || r.exceptionDetails.text);
    return r.result.value;
  };
  const shot = async (name) => {
    const r = await cdp.send("Page.captureScreenshot", { format: "png" });
    writeFileSync(join(out, name), Buffer.from(r.data, "base64"));
  };

  await waitFor(() => js("!!window.view3d"), 60000, "the page to build its model");
  await js("__step(5)");
  check("page loads with no errors", errors.length === 0, errors.slice(0, 2).join(" | "));
  await shot("1 overview.png");

  // --pictures: the same six views every time, with and without the finished light, on one sheet with a score table to
  // fill in. For judging by eye before a release; it says nothing about whether the page works, so the checks don't run.
  if (args.includes("--pictures")) {
    await js("window.__draw = view3d.finish.draw");
    const holes = await js("view3d.holes.map(h => ({ n: h.n, par: h.par }))"), last = holes[holes.length - 1].n;
    const short = (holes.find(h => h.par === 3) || holes[0]).n, long = (holes.find(h => h.par === 5) || holes[holes.length - 1]).n, mid = (holes.find(h => h.par === 4) || holes[0]).n;
    const views = [["Whole course", "v.choose(null)"], [`Hole ${last} tee`, `v.showHole(${last}, 'tee')`], [`Hole ${short} green`, `v.showHole(${short}, 'green')`],
      [`Walking hole ${mid}`, `v.startTour('walk', true, v.holes.find(h => h.n === ${mid}))`, 1200], [`Flying hole ${long}`, `v.startTour('fly', true, v.holes.find(h => h.n === ${long}))`, 300], [`Hole ${mid} green`, `v.showHole(${mid}, 'green')`]];
    const cells = [];
    for (const [i, [name, go, frames = 420]] of views.entries()) {
      const marks = [];
      for (const on of [0, 1]) {
        marks.push(await js(`(() => { const v = view3d, b = document.getElementById('tFinish'), c = document.getElementById('view'); v.finish.draw = () => {}; if (v.walking() && ${on} === 0) v.endWalk(false);
          if (${on} === 0) { ${go}; __step(${frames}); if (v.walking()) { v.pauseWalk(true); __step(60); } }
          b.checked = !!${on}; b.onchange(); v.finish.draw = window.__draw; __step(2); v.finish.draw();
          const k = document.createElement('canvas'); k.width = 480; k.height = 300; const x = k.getContext('2d'); x.drawImage(c, 0, 0, 480, 300); const a = x.getImageData(0, 0, 480, 300).data;
          let white = 0, black = 0; for (let j = 0; j < a.length; j += 4) { const l = 0.2126 * a[j] + 0.7152 * a[j + 1] + 0.0722 * a[j + 2]; if (l > 250) white++; if (l < 8) black++; }
          return { white: 400 * white / a.length, black: 400 * black / a.length }; })()`));
        await shot(`view ${i + 1} ${on ? "finished" : "plain"}.png`);
      }
      cells.push({ name, marks, i: i + 1 });
      check(`${name}: nothing burnt out or lost in the dark`, marks[1].white < 2 && marks[1].black < 2, `${marks[1].white.toFixed(2)}% white, ${marks[1].black.toFixed(2)}% black`);
    }
    const judged = ["Light and depth", "Colours look natural", "Shapes read clearly", "Labels easy to read", "Ground cover detail"];
    writeFileSync(join(out, "picture check.html"), `<!doctype html><meta charset="utf-8"><title>Picture check</title><style>body{font:16px Georgia,serif;background:#f4f1ea;color:#1f1d1a;margin:24px}section{display:grid;grid-template-columns:1fr 1fr;gap:6px;margin-bottom:20px}h2{grid-column:1/-1;font-size:18px;margin:0}img{width:100%}td,th{text-align:left;border-top:1px solid #b09766;padding:8px 20px 8px 0}</style><h1>Picture check: ${basename(page).replace(/[<&]/g, "")}</h1><p>Plain on the left, finished light on the right. Score each row out of 5; anything under 3 needs work.</p>${cells.map(c => `<section><h2>${c.name}</h2><img src="view ${c.i} plain.png"><img src="view ${c.i} finished.png"></section>`).join("")}<table><tr><th>What is judged<th>Plain<th>Finished<th>Why</tr>${judged.map(j => `<tr><td>${j}<td contenteditable><td contenteditable><td contenteditable></tr>`).join("")}</table>`);
    check("no console errors during the pictures", errors.length === 0, errors.slice(0, 2).join(" | "));
    console.log(`\nSheet to score: ${join(out, "picture check.html")}`);
    cdp.close(); throw null;
  }

  // A glide redirected part-way keeps its speed instead of restarting from a standstill.
  const speeds = await js(`(() => {
    const v = view3d, pos = () => v.state().p, sp = []; let prev = pos();
    const step = () => { __step(1); const p = pos(); sp.push(Math.hypot(p[0]-prev[0], p[1]-prev[1], p[2]-prev[2]) * 60); prev = p; };
    v.showHole(1); for (let i = 0; i < 24; i++) step();
    v.showHole(v.holes.length > 4 ? 5 : v.holes.length); for (let i = 0; i < 4; i++) step();
    let n = 0; while (v.state().moving && n < 600) { __step(1); n++; }
    return { before: sp[23], after: sp[24], settled: !v.state().moving };
  })()`);
  check("a redirected glide keeps its speed", speeds.after > speeds.before * 0.6, `${Math.round(speeds.before)} then ${Math.round(speeds.after)} m/s`);
  check("the camera settles after a glide", speeds.settled);
  await shot("2 tee view.png");

  // A flick coasts on and stops; a drag that stops before letting go stays put.
  const drag = await js(`(() => {
    const v = view3d, c = document.querySelector('canvas'), ev = (t, x) => c.dispatchEvent(new PointerEvent(t, { clientX: x, clientY: 400, pointerId: 1, button: 0, bubbles: true }));
    const ang = () => { const s = v.state(); return Math.atan2(s.p[0] - s.l[0], s.p[2] - s.l[2]) * 180 / Math.PI; };
    const tang = () => { const s = v.state().target; return Math.atan2(s.p[0] - s.l[0], s.p[2] - s.l[2]) * 180 / Math.PI; };
    const settle = () => { let n = 0; while (v.state().moving && n < 900) { __step(1); n++; } return n; };
    // pointer event times come from the real clock, so the drag waits real time between moves
    const wait = ms => { const t = performance.now(); while (performance.now() - t < ms) {} };
    let a0 = tang(); ev('pointerdown', 600); for (let i = 1; i <= 8; i++) { wait(17); __step(1); ev('pointermove', 600 + i * 12); }
    const atRelease = tang(); ev('pointerup', 696); const frames = settle(); const coast = ang() - atRelease;
    a0 = tang(); ev('pointerdown', 600); for (let i = 1; i <= 8; i++) { wait(17); __step(1); ev('pointermove', 600 + i * 12); }
    wait(150); __step(9); const held = tang(); ev('pointerup', 696); settle();
    return { coast, frames, still: ang() - held };
  })()`);
  check("a flick coasts and stops", Math.abs(drag.coast) > 2 && Math.abs(drag.coast) < 60 && drag.frames < 900, `${drag.coast.toFixed(1)}° in ${drag.frames} frames`);
  check("stopping before letting go doesn't coast", Math.abs(drag.still) < 1.5, `${drag.still.toFixed(2)}°`);

  // Walk the course, with its data card: starts, pauses on Space, carries on, ends on Esc and puts the contour setting back.
  const walk = await js(`(() => {
    const v = view3d, key = k => window.dispatchEvent(new KeyboardEvent('keydown', { key: k, code: k === ' ' ? 'Space' : k, bubbles: true }));
    const contoursBefore = document.getElementById('tContours').checked;
    v.showHole(1); __step(200);
    document.getElementById('walk').click(); __step(360);
    const w1 = v.walking(), st = v.state(), eye = document.getElementById('lvEye').textContent, card = getComputedStyle(document.getElementById('live')).display;
    key(' '); const sPaused = v.walking().s; __step(90); const w2 = v.walking();
    const sayPaused = document.getElementById('lvMode').textContent;
    key(' '); __step(240); const w3 = v.walking();
    return { sayPaused, started: !!w1, moved: w1 && w1.s, eye, card, contoursOn: document.getElementById('tContours').checked,
      paused: w2.paused, pausedMoved: w2.s - sPaused, resumedMoved: w3.s - sPaused, contoursBefore };
  })()`);
  check("walk starts and moves along the route", walk.started && walk.moved > 5, `${Math.round(walk.moved)} m in 6 s`);
  check("the data card shows, with the eye 6 ft up", walk.card === "block" && walk.eye === "6 ft", walk.eye);
  check("walk turns 1 ft contours on", walk.contoursOn);
  check("Space pauses the walk", walk.paused && walk.pausedMoved === 0 && walk.sayPaused.startsWith("Paused"), walk.sayPaused);
  check("Space carries the walk on", walk.resumedMoved > 5, `${Math.round(walk.resumedMoved)} m`);
  await shot("3 walking.png");
  const ended = await js(`(() => { window.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true })); __step(30);
    return { walking: !!view3d.walking(), contours: document.getElementById('tContours').checked }; })()`);
  check("Esc ends the walk and restores contours", !ended.walking && ended.contours === walk.contoursBefore);

  // The card's figures against the page's own ground and tees, worked out here, walking and flying; then a flight's
  // pause, its height, moving to another hole part-way, and the stop at the green.
  const tour = await js(`(() => {
    const v = view3d, $ = id => document.getElementById(id), num = t => /level/.test(t) ? 0 : (/▼/.test(t) ? -1 : 1) * parseInt(t.replace(/[^0-9]/g, ''));
    const draw = v.renderer.render; v.renderer.render = () => {};   // figures only: no pictures needed
    const h = v.holes.find(x => x.par > 3) || v.holes[0], back = h.tees[h.tees.length - 1], out = { hole: h.n };
    const rows = id => [...$(id).rows].map(r => ({ name: r.cells[0].innerText.trim(), yards: parseInt(r.cells[1].innerText), feet: num(r.cells[2].innerText) }));
    const off = () => { const [x, y, z] = v.state().p, here = v.ground(x, -z), yd = p => Math.hypot(p[0] - x, p[1] + z) * 1.0936133, up = p => (v.ground(p[0], p[1]) - here) * 3.2808399;
      const t = rows('lvTees'), g = rows('lvGreen'), c = g[g.length - 1];
      return { rows: t.length === h.tees.length, name: t[0].name, worst: Math.max(Math.abs(t[0].yards - yd(back)), Math.abs(t[0].feet + up(back)), Math.abs(c.yards - yd(h.green)), Math.abs(c.feet - up(h.green)),
        Math.abs(parseInt($('lvEye').textContent) - (y - here) * 3.2808399)), front: g.length === 2 ? g[0].yards < c.yards : null, eye: parseInt($('lvEye').textContent) }; };
    const pause = () => { v.pauseWalk(true); __step(120); };
    v.showHole(h.n); __step(200); $('walkHole').click(); __step(900); pause(); out.walk = off();
    $('flyHole').click(); __step(200); pause(); out.fly = off(); out.contours = $('tContours').checked;
    const s = v.walking().s; __step(60); out.held = v.walking().s === s; $('lvPause').click(); __step(30); out.on = v.walking().s > s;
    const other = v.holes[v.holes.length - 1]; v.showHole(other.n); __step(5); out.moved = v.walking().mode === 'fly' && v.walking().hole === other.n;
    $('walkHole').click(); out.buttons = ['flyHole', 'walkHole', 'walk'].map(id => $(id).textContent).join(' / ');
    let n = 0; while (v.walking() && n < 9000) { __step(10); n += 10; }
    out.ended = !v.walking() && getComputedStyle($('live')).display === 'none' && $('holeName').textContent.startsWith('Hole ' + other.n + ' ');
    v.renderer.render = draw;
    return out;
  })()`);
  check("the card's yards and feet are right, walking", tour.walk.rows && tour.walk.worst <= 1.1 && tour.walk.front !== false, `hole ${tour.hole}, ${tour.walk.name} tee, worst ${tour.walk.worst.toFixed(2)}`);
  check("the card's yards and feet are right, flying", tour.fly.rows && tour.fly.worst <= 1.1, `worst ${tour.fly.worst.toFixed(2)}`);
  check("flying is well above walking", tour.fly.eye > 20 && tour.walk.eye === 6, `${tour.fly.eye} ft and ${tour.walk.eye} ft`);
  check("a flight pauses and carries on", tour.held && tour.on);
  check("picking a hole flies on from it", tour.moved);
  check("one button at a time says Stop", tour.buttons === "Fly the hole / Stop walking / Walk the course", tour.buttons);
  check("Walk the hole stops at its own green", tour.ended);

  // Drives: made-up shots down the first hole's line replay to the end and clear.
  const drives = await js(`(() => {
    const v = view3d, h = v.holes[0], t = h.line[0], a = h.line[1], d = [a[0] - t[0], a[1] - t[1]], L = Math.hypot(...d), f = [d[0] / L, d[1] / L], r = [f[1], -f[0]];
    let seed = 3; const rnd = () => (seed = (seed * 16807) % 2147483647) / 2147483647, g = () => { let u = 0; for (let i = 0; i < 6; i++) u += rnd(); return u - 3; };
    const reach = Math.min(L, 230), shots = [];
    for (let i = 0; i < 120; i++) { const c = reach + g() * 10, s = g() * 12, roll = 10 + rnd() * 15;
      shots.push(t[0] + f[0] * c + r[0] * s, t[1] + f[1] * c + r[1] * s, t[0] + f[0] * (c + roll) + r[0] * s, t[1] + f[1] * (c + roll) + r[1] * s, Math.abs(s) < 10 ? 5 : 2); }
    const kinds = ['Native','Heavy rough','Rough','Scrub','Water','Fairway','Bunker','Green'].map((name, i) => ({ name, colour: ['#b9a77e','#8f7a3c','#d0c159','#8a5a3a','#3d8fd6','#7fd36b','#f3e6b9','#2f9e56'][i] }));
    v.showShots({ hole: h.n, title: 'Check drives', facts: 'made-up spread', tee: t, pin: h.line[h.line.length - 1], kinds, shots });
    __step(60); const mid = v.shotsShown();
    let n = 0; while (v.state().moving && n < 900) { __step(1); n++; }
    return { n: v.shotsShown().n, mid: mid.clock, end: v.shotsShown().clock, full: v.shotsShown().end, box: document.getElementById('shotsBox').style.display };
  })()`);
  check("drives draw and replay to the end", drives.n === 120 && drives.mid > 0.5 && drives.end === drives.full && drives.box === "block", `${drives.n} drives, ${drives.full.toFixed(1)} s replay`);
  await shot("4 drives.png");
  const cleared = await js(`(() => { document.getElementById('shotsClear').click(); __step(2); return !view3d.shotsShown() && document.getElementById('shotsBox').style.display === 'none'; })()`);
  check("Clear removes the drives", cleared);

  // Greens book greens: hidden from afar, the hole's own green shown at the green, gone again when the box is unticked.
  const greens = await js(`(() => {
    const all = view3d.greens();
    if (!all.length) return { none: true };
    view3d.choose(null); __step(400);
    const far = view3d.greens().filter(g => g.shown).length;
    const n = view3d.holes[0].n; view3d.showHole(n, 'green'); __step(400);
    const near = view3d.greens().filter(g => g.shown), key = document.getElementById('greenKey');
    return { none: false, count: all.length, far, near: near.map(g => g.hole), lift: near.length ? Math.max(...near.map(g => g.lift)) : 0,
             key: key.style.display, keyText: document.getElementById('greenKeyName').textContent, hole: n };
  })()`);
  if (!greens.none) {
    check("greens book greens are hidden from afar", greens.far === 0, `${greens.count} greens in the page`);
    check("at the green, its greens book green shows in place", greens.near.includes(greens.hole) && greens.key === "block", `${greens.keyText}; lift ${greens.lift.toFixed(2)} m`);
    check("the green sits on the map's ground (lift under 1 m)", greens.lift < 1, `${greens.lift.toFixed(2)} m`);
    await shot("5 greens book green.png");
    // Scroll in towards the green, as a mouse wheel would, for a close look at its contours, arrows and pins.
    const close = await js(`(() => { const c = document.getElementById('view'), r = c.getBoundingClientRect();
      for (let i = 0; i < 9; i++) { c.dispatchEvent(new WheelEvent('wheel', { deltaY: -120, clientX: r.width / 2, clientY: r.height * 0.52, bubbles: true, cancelable: true })); __step(8); }
      __step(300); return view3d.greens().filter(g => g.shown).map(g => g.hole); })()`);
    check("scrolled in close, the green is still shown", close.includes(greens.hole));
    await shot("6 greens book green close.png");
    const off = await js(`(() => { const b = document.getElementById('tGreens'); b.checked = false; b.onchange(); __step(2);
      const n = view3d.greens().filter(g => g.shown).length, k = document.getElementById('greenKey').style.display; b.checked = true; b.onchange(); __step(2); return { n, k }; })()`);
    check("unticking the box hides it", off.n === 0 && off.k === "none");
  }

  // The made-up native grass: none from high above; unticking its box clears it. Every plant is drawn once, near or far.
  const grass = await js(`(() => { const v = view3d, b = document.getElementById('tGrass'), tick = on => { b.checked = on; b.onchange(); __step(2); };
    v.choose(null); __step(400); const high = v.state().grass, plants = v.state().plantsDrawn.near + v.state().plantsDrawn.far === v.state().plants;
    let most = 0; for (const h of v.holes.slice(0, 4)) { v.showHole(h.n, 'tee'); __step(400); most = Math.max(most, v.state().grass); }
    tick(false); const off = !v.scene.children.some(m => m.userData.count && m.visible); tick(true); return { high, most, off, plants }; })()`);
  check("native grass grows near the eye only", grass.high === 0 && grass.most > 0, `${grass.most} tufts at most`);
  check("unticking its box clears the grass", grass.off);
  check("every plant is drawn once", grass.plants);

  // Moving waves (courses with a sea): off to start with, runs while ticked, and stops the page drawing when unticked.
  const waves = await js(`(() => {
    const b = document.getElementById('tWaves'), v = view3d; if (document.getElementById('wavesRow').style.display === 'none') return { none: true };
    const settle = () => { let n = 0; while (v.state().moving && n < 900) { __step(1); n++; } };
    const tick = on => { b.checked = on; b.onchange(); };
    const before = b.checked; settle(); const idle = !v.state().moving, t0 = v.state().waves;
    tick(true); __step(61); const ran = v.state().waves - t0, on = v.state().moving;
    tick(false); settle(); const t1 = v.state().waves; __step(30);
    return { none: false, before, idle, ran, on, off: !v.state().moving && v.state().waves === t1 };
  })()`);
  if (!waves.none) {
    check("waves are still to start with", !waves.before && waves.idle);
    check("Moving waves runs the sea", waves.on && waves.ran > 0.9 && waves.ran < 1.1, `${waves.ran.toFixed(2)} s in 1 s`);
    check("unticking it stops the drawing", waves.off);
  }

  // The finished light: on to start with, changes the picture and nothing else, keeps the greens book's own colours, and unticking it gives the plain view back.
  const light = await js(`(() => { const v = view3d, b = document.getElementById('tFinish'), tick = on => { b.checked = on; b.onchange(); __step(2); }, c = document.getElementById('view');
    const g = document.createElement('canvas'); g.width = 320; g.height = 200; const x = g.getContext('2d', { willReadFrequently: true });
    const look = () => { v.finish.draw(); x.drawImage(c, 0, 0, 320, 200); return x.getImageData(0, 0, 320, 200).data; };
    const apart = (p, q) => { let s = 0; for (let i = 0; i < p.length; i++) s += Math.abs(p[i] - q[i]); return s / p.length; };
    if (!v.finish.able) return { none: true };
    v.showHole(v.holes[0].n, 'green'); __step(400); const started = b.checked && v.finish.on; tick(true); const on = look();   // ticking redraws the shadows round this view, so do it once first
    tick(false); const off = look(); tick(true); const again = look();
    let far = []; const hue = (r, g, b) => { const M = Math.max(r, g, b), d = M - Math.min(r, g, b); return d < 90 ? null : 60 * (M === r ? (g - b) / d + 6 : M === g ? (b - r) / d + 2 : (r - g) / d + 4) % 360; };
    for (let i = 0; i < on.length; i += 4) { const a = hue(on[i], on[i + 1], on[i + 2]), z = hue(off[i], off[i + 1], off[i + 2]); if (a === null || z === null || !(z > 190 && z < 250 || z < 40) || off[i + 2] > 235) continue; const d = Math.abs(a - z); far.push(Math.min(d, 360 - d)); }
    far.sort((a, b) => a - b); let mean = 0; for (let i = 0; i < on.length; i += 4) mean += on[i + 1]; mean /= on.length / 4;
    return { started, changed: apart(on, off), back: apart(on, again), mean, inks: far.length, shift: far[far.length >> 1] || 0 }; })()`);
  if (!light.none) {
    check("the finished light is on to start with and changes the picture", light.started && light.changed > 1 && light.mean > 40, `${light.changed.toFixed(1)} of 255 on average`);
    check("ticking it off and on gives the same picture", light.back < 0.5, light.back.toFixed(2));
    check("the greens book's colours still match their key", light.shift < 6, `${light.shift.toFixed(1)}° of hue over ${light.inks} points`);
  }

  // Wind and sea: only while a walk or flight is moving, and not when its box is unticked. Sea by the shore only.
  const air = await js(`(() => { const v = view3d, b = document.getElementById('tAir'), h = v.holes[0], out = { still: v.air.state().playing };
    const draw = v.renderer.render; v.renderer.render = () => {};
    v.startTour('walk', true, h); __step(10); out.walking = v.air.state().playing; v.pauseWalk(true); __step(3); out.paused = v.air.state().playing;
    v.pauseWalk(false); __step(3); out.on = v.air.state().playing; b.checked = false; b.onchange(); __step(3); out.off = v.air.state().playing; b.checked = true; b.onchange(); v.endWalk(false); __step(3); out.ended = v.air.state().playing;
    out.near = v.air.levels(0, 2).surf; out.far = v.air.levels(500, 2).surf; v.renderer.render = draw; return out; })()`);
  // The clock above has stopped, as when Studio puts the page away: the sound notices by itself.
  await js("view3d.startTour('walk', true, view3d.holes[0]), __step(3)");
  const before = await js("view3d.air.state().playing"); await new Promise(r => setTimeout(r, 2600));
  check("the sound stops when the page stops drawing", before && !(await js("view3d.air.state().playing")));
  await js("view3d.endWalk(false), __step(3)");
  check("wind and sea sound only while moving", !air.still && air.walking && !air.paused && air.on && !air.ended);
  check("its box turns the sound off", !air.off);
  check("the sea is heard near the shore only", air.near > 0.5 && air.far === 0);

  check("no console errors during the checks", errors.length === 0, errors.slice(0, 2).join(" | "));
  writeFileSync(join(out, "results.json"), JSON.stringify({ page: basename(page), failures, results }, null, 2));
  console.log(`\n${results.length - failures} of ${results.length} checks passed. Screenshots in ${out}`);
  cdp.close();
} catch (e) {
  if (e) { console.log(`FAIL  ${e.message}`); failures++; }   // null: the pictures were all that was asked for
} finally {
  browser.kill();
  if (!args.includes("--keep")) setTimeout(() => { try { rmSync(profile, { recursive: true, force: true }); } catch {} }, 500);
}
process.exitCode = failures ? 1 : 0;

async function waitFor(fn, ms, what) {
  const end = Date.now() + ms;
  for (;;) {
    try { const v = await fn(); if (v) return v; } catch {}
    if (Date.now() > end) throw new Error(`timed out waiting for ${what}`);
    await new Promise(r => setTimeout(r, 200));
  }
}

function connect(url) {
  return new Promise((ok, no) => {
    const ws = new WebSocket(url), pending = new Map(), handlers = new Map();
    let id = 0;
    ws.onopen = () => ok({
      send: (method, params = {}) => new Promise((res, rej) => { const n = ++id; pending.set(n, { res, rej }); ws.send(JSON.stringify({ id: n, method, params })); }),
      on: (method, fn) => handlers.set(method, fn),
      close: () => ws.close(),
    });
    ws.onerror = e => no(new Error("could not reach the browser: " + (e.message || e.type)));
    ws.onmessage = m => {
      const msg = JSON.parse(m.data);
      if (msg.id && pending.has(msg.id)) { const p = pending.get(msg.id); pending.delete(msg.id); msg.error ? p.rej(new Error(msg.error.message)) : p.res(msg.result); }
      else if (msg.method && handlers.has(msg.method)) handlers.get(msg.method)(msg.params);
    };
  });
}
