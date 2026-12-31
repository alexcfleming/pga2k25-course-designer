/*{{SOUNDS}}*/
// The overhead playthrough: one clip, drawn from a clock. state(t) says where the camera and ball are at t seconds and
// draw(t) paints it, so playing, scrubbing and the MP4 export all show the same frames. Map units are metres, x east, y south.
(async () => {
  const $ = id => document.getElementById(id), YARD = 0.9144;
  const D = JSON.parse($('data').textContent), cv = $('c'), g = cv.getContext('2d'), pc = $('prof'), pg = pc.getContext('2d');
  // The Field Guide scorecard map's palette (FieldGuideRenderer).
  const C = { paper: '#F3EBDA', minor: '#CDB48D', major: '#A97B4E', rough: '#DCDDC3', fairway: '#C6D59F', fairwayEdge: '#5F7F4F', green: '#6E9A62', greenEdge: '#1F3527',
    sand: '#FBF7EE', sandEdge: '#24352A', water: '#BACAC3', waterEdge: '#5D7A72', tree: '#8FAE74', purple: '#5B3F8C', arc: '#6A4FA0', ink: '#24302A', waste: '#EFE2C4', path: '#E6D9BD', dark: '#1F3B2A' };
  const RELIEF = 0.54, FACE = 'OldStandard,Georgia,serif';
  const clamp = (x, a, b) => Math.max(a, Math.min(b, x)), mix = (a, b, t) => a + (b - a) * t, ease = t => { t = clamp(t, 0, 1); return t * t * (3 - 2 * t); }, dist = (a, b) => Math.hypot(a[0] - b[0], a[1] - b[1]);
  const picture = url => url ? new Promise((yes, no) => { const i = new Image(); i.onload = () => yes(i); i.onerror = () => no(new Error('A map picture could not be read.')); i.src = url; }) : null;
  const [relief, sea] = await Promise.all([picture(PICTURES.relief), picture(PICTURES.sea), document.fonts.load(`20px OldStandard`), document.fonts.load(`italic 20px OldStandard`)]);
  const asked = new URLSearchParams(location.search), fixed = asked.get('t');

  // ---- the map's shapes, built once in metres ----
  const trace = (path, p, close) => { for (let i = 0; i < p.length; i += 2) i ? path.lineTo(p[i], p[i + 1]) : path.moveTo(p[0], p[1]); if (close) path.closePath(); };
  const surfaces = {}, water = [];
  for (const s of D.shapes) {
    const path = s.k === 'water' ? new Path2D() : (surfaces[s.k] ??= {})[s.h] ??= new Path2D();
    for (const ring of s.p) trace(path, ring, true);
    if (s.k === 'water') water.push(path);
  }
  const ribbons = list => list.map(r => { const path = new Path2D(); trace(path, r.p, false); return [r.w, path]; });
  const paths = ribbons(D.paths), streams = ribbons(D.streams);
  // Contours and trees go in squares of the map, so a long run of holes only draws the ground in view.
  const TILE = 160, tiles = new Map();
  const tile = (x, y) => {
    const i = Math.floor(x / TILE), j = Math.floor(y / TILE), key = i + ',' + j;
    if (!tiles.has(key)) tiles.set(key, { x: (i + 0.5) * TILE, y: (j + 0.5) * TILE, minor: new Path2D(), major: new Path2D(), tree: new Path2D() });
    return tiles.get(key);
  };
  for (const c of D.contours) for (let i = 0; i < c.p.length - 2;) {
    const t = tile(c.p[i], c.p[i + 1]), line = c.i ? t.major : t.minor;
    line.moveTo(c.p[i], c.p[i + 1]);
    do { i += 2; line.lineTo(c.p[i], c.p[i + 1]); } while (i < c.p.length - 2 && tile(c.p[i], c.p[i + 1]) === t);
  }
  for (let i = 0; i < D.trees.length; i += 3) { const [x, y, r] = D.trees.slice(i, i + 3), t = tile(x, y).tree; t.moveTo(x + r, y); t.arc(x, y, r, 0, 7); }
  const groundFeet = p => {
    const G = D.grid, x = clamp(p[0] / G.step, 0, G.w - 1.01), y = clamp(p[1] / G.step, 0, G.h - 1.01), i = x | 0, j = y | 0, z = (a, b) => G.z[b * G.w + a];
    return mix(mix(z(i, j), z(i + 1, j), x - i), mix(z(i, j + 1), z(i + 1, j + 1), x - i), y - j);
  };

  // ---- the clip: steps of a few seconds, each with a camera (centre, turn, pixels a metre) ----
  let W = 0, H = 0, dpr = 1, steps = [], total = 0, T = 0, playing = false;
  const way = {}; for (const h of D.holes) way[h.n] = Math.min(h.ways.length - 1, +asked.get('way') || 0);
  const upright = (a, b) => Math.atan2(b[0] - a[0], a[1] - b[1]);   // the turn that puts b straight up the page from a
  function frame(pts, turn, [top, right, bottom, left], most) {      // the closest camera that keeps every point inside the margins
    const c = Math.cos(turn), s = Math.sin(turn), xs = pts.map(p => p[0] * c + p[1] * s), ys = pts.map(p => p[1] * c - p[0] * s);
    const x0 = Math.min(...xs), x1 = Math.max(...xs), y0 = Math.min(...ys), y1 = Math.max(...ys);
    const k = Math.max(0.05, Math.min((W - left - right) / Math.max(1, x1 - x0), (H - top - bottom) / Math.max(1, y1 - y0), most));
    const mx = (x0 + x1) / 2 + (right - left) / 2 / k, my = (y0 + y1) / 2 + (bottom - top) / 2 / k;
    return { x: mx * c - my * s, y: mx * s + my * c, a: turn, k };
  }
  function between(a, b, t) {
    const e = ease(t), zoom = Math.exp(mix(Math.log(a.k), Math.log(b.k), e)), far = Math.hypot(a.x - b.x, a.y - b.y) * Math.min(a.k, b.k) / Math.max(W, H), da = Math.atan2(Math.sin(b.a - a.a), Math.cos(b.a - a.a));
    // The centre moves at a pace that matches the zoom, so a close view doesn't slide away sideways; a long walk pulls back on the way.
    const w = Math.abs(a.k - b.k) < 1e-6 ? e : (1 / zoom - 1 / a.k) / (1 / b.k - 1 / a.k);
    return { x: mix(a.x, b.x, w), y: mix(a.y, b.y, w), a: a.a + da * e, k: zoom / (1 + Math.max(0, far - 0.35) * 0.9 * Math.sin(Math.PI * e)) };
  }
  const round = (p, r) => [[p[0] - r, p[1]], [p[0] + r, p[1]], [p[0], p[1] - r], [p[0], p[1] + r]];
  function plan() {
    steps = []; let t = 0, cam = null;
    D.holes.forEach((h, hi) => {
      const w = h.ways[way[h.n]], u = Math.min(W, H) / 100, add = (d, o) => { steps.push({ t, d, h, hi, w, ...o }); t += d; };
      const full = frame([h.tee, ...round(h.pin, 20), ...h.route, ...w.shots.flatMap(s => [s.land, s.finish])], upright(h.tee, h.pin), [13 * u, 16 * u, 15 * u, 16 * u], 9);
      if (cam) add(2.4, { k: 'move', from: cam, to: full, n: 0, prev: D.holes[hi - 1] });
      add(1.3, { k: 'hold', cam: full, n: 0, start: 1 }); cam = full;
      w.shots.forEach((s, i) => {
        if (i) { const c = frame([s.from, s.land, s.finish, ...round(h.pin, 20)], dist(s.from, h.pin) > 2 ? upright(s.from, h.pin) : cam.a, [15 * u, 20 * u, 16 * u, 20 * u], 6.5); add(1.5, { k: 'move', from: cam, to: c, at: s.from, n: i }); cam = c; }
        add(0.45, { k: 'hold', cam, at: s.from, n: i });
        add(1.5 + s.carry / 210, { k: 'fly', cam, s, n: i });
        add(clamp(dist(s.land, s.finish) / 22, 0.35, 1.4), { k: 'roll', cam, s, n: i });
        add(0.9, { k: 'hold', cam, at: s.finish, n: i + 1, said: i });
      });
      const n = w.shots.length;
      if (w.putts.length) {
        const at = w.putts[0].path.slice(0, 2), c = frame([at, h.pin, ...round(h.pin, 13)], cam.a, [20 * u, 15 * u, 15 * u, 15 * u], 16);
        add(1.3, { k: 'move', from: cam, to: c, at, n, close: 1 }); cam = c;
        w.putts.forEach((p, i) => {
          add(clamp((p.path.length / 2 - 1) * p.step / 1.8, 0.5, 4.5), { k: 'putt', cam, p, pi: i, n, close: 1 });
          add(i === w.putts.length - 1 ? 0.2 : 0.45, { k: 'hold', cam, at: p.path.slice(-2), pi: i + 1, n, close: 1, gone: p.holed });
        });
      }
      add(2.2, { k: 'hold', cam, n, done: 1, pi: 99, close: w.putts.length ? 1 : 0 });
    });
    total = t;
  }
  const curveAt = (c, u) => { const n = c.length / 2 - 1, x = clamp(u, 0, 1) * n, i = Math.min(n - 1, x | 0), f = x - i; return [mix(c[2 * i], c[2 * i + 2], f), mix(c[2 * i + 1], c[2 * i + 3], f)]; };
  const between2 = (a, b, t) => [mix(a[0], b[0], t), mix(a[1], b[1], t)];
  function state(t) {
    const s = steps.find(x => t < x.t + x.d) || steps[steps.length - 1], u = clamp((t - s.t) / s.d, 0, 1);
    const o = { s, u, h: s.h, w: s.w, cam: s.cam || between(s.from, s.to, u), ball: s.at || null, up: 0, fade: s.prev ? ease(u) : 1, close: s.close ? (s.k === 'move' ? ease(u) : 1) : 0 };
    if (s.start) o.ball = s.h.tee;
    if (s.k === 'fly') { const [along, up] = curveAt(s.s.curve, u); o.ball = between2(s.s.from, s.s.land, along); o.up = up * s.s.apex; }
    if (s.k === 'roll') { o.ball = between2(s.s.land, s.s.finish, 1 - (1 - u) ** 2); o.up = (1 - u) ** 2 * Math.abs(Math.sin(u * 9)) * 1.6; }
    if (s.k === 'putt') { const p = s.p.path, n = p.length / 2 - 1, x = u * n, j = Math.min(n - 1, x | 0); o.ball = between2([p[2 * j], p[2 * j + 1]], [p[2 * j + 2], p[2 * j + 3]], x - j); o.rolled = x; }
    return o;
  }

  // ---- drawing the ground ----
  let showRelief = true, cache = null, cacheKey = '';
  function ground(q, m, active, prev, fade) {
    q.setTransform(1, 0, 0, 1, 0, 0); q.globalAlpha = 1; q.fillStyle = C.paper; q.fillRect(0, 0, cv.width, cv.height);
    q.setTransform(dpr, 0, 0, dpr, 0, 0); q.translate(W / 2, H / 2); q.rotate(-m.a); q.scale(m.k, m.k); q.translate(-m.x, -m.y);
    const px = 1 / m.k, reach = Math.hypot(W, H) / 2 / m.k + TILE, near = [...tiles.values()].filter(t => Math.hypot(t.x - m.x, t.y - m.y) < reach);
    q.lineJoin = q.lineCap = 'round';
    const strength = n => n === active ? mix(0.34, 1, fade) : n === prev ? mix(1, 0.34, fade) : 0.34;   // the hole being played stands out
    const each = (k, f) => { for (const n in surfaces[k] || {}) f(surfaces[k][n], strength(+n)); };
    const contours = a => {
      q.globalAlpha = a * clamp((m.k - 0.55) / 0.6, 0.35, 1); q.strokeStyle = C.minor; q.lineWidth = 0.8 * px; for (const t of near) q.stroke(t.minor);
      q.globalAlpha = a * 0.85; q.strokeStyle = C.major; q.lineWidth = 1.15 * px; for (const t of near) q.stroke(t.major);
    };
    if (sea) { q.globalAlpha = RELIEF; q.drawImage(sea, ...D.picture); }
    each('rough', (p, a) => { q.globalAlpha = 0.75 * a; q.fillStyle = C.rough; q.fill(p); });
    each('waste', (p, a) => { q.globalAlpha = 0.9 * a; q.fillStyle = C.waste; q.fill(p); });
    each('fairway', (p, a) => { q.globalAlpha = 0.42 * a; q.strokeStyle = C.rough; q.lineWidth = 16; q.stroke(p); });
    contours(1);
    q.globalAlpha = 1;
    for (const p of water) { q.fillStyle = C.water; q.fill(p, 'evenodd'); q.strokeStyle = C.waterEdge; q.lineWidth = 1.2 * px; q.stroke(p); }
    for (const [w, p] of streams) { q.strokeStyle = C.waterEdge; q.lineWidth = w + 2.4 * px; q.stroke(p); q.strokeStyle = C.water; q.lineWidth = w; q.stroke(p); }
    q.globalAlpha = 0.3; q.fillStyle = C.tree; for (const t of near) q.fill(t.tree);
    each('fairway', (p, a) => { q.globalAlpha = 0.84 * a; q.fillStyle = C.fairway; q.fill(p, 'evenodd'); q.globalAlpha = a; q.strokeStyle = C.fairwayEdge; q.lineWidth = 1.1 * px; q.stroke(p); });
    q.save(); const mown = new Path2D(); each('fairway', p => mown.addPath(p)); q.clip(mown); contours(0.42); q.restore();
    q.globalAlpha = 0.8; q.strokeStyle = C.path; for (const [w, p] of paths) { q.lineWidth = Math.max(w, 1.5); q.stroke(p); }
    for (const h of D.holes) {
      q.globalAlpha = strength(h.n); q.fillStyle = C.fairway; q.strokeStyle = C.fairwayEdge; q.lineWidth = px;
      for (const t of h.tees) { q.beginPath(); q.ellipse(t[0], t[1], 5, 8, upright(h.tee, h.route[1]), 0, 7); q.fill(); q.stroke(); }
    }
    if (showRelief) { q.globalAlpha = RELIEF; q.imageSmoothingQuality = 'high'; q.drawImage(relief, ...D.picture); }
    // The modelled ground fades into the paper at its edges.
    q.globalAlpha = 1;
    for (const [x0, y0, x1, y1] of [[0, 0, 90, 0], [D.w, 0, D.w - 90, 0], [0, 0, 0, 90], [0, D.h, 0, D.h - 90]]) {
      const e = q.createLinearGradient(x0, y0, x1, y1); e.addColorStop(0, C.paper); e.addColorStop(1, 'rgba(243,235,218,0)'); q.fillStyle = e;
      if (x0 === x1) q.fillRect(-20, y0 < y1 ? y0 - 20 : y1, D.w + 40, 110); else q.fillRect(x0 < x1 ? x0 - 20 : x1, -20, 110, D.h + 40);
    }
    each('bunker', (p, a) => { q.globalAlpha = Math.max(a, 0.5); q.fillStyle = C.sand; q.fill(p, 'evenodd'); q.strokeStyle = C.sandEdge; q.lineWidth = 1.3 * px; q.stroke(p); });
    each('green', (p, a) => { a = Math.max(a, 0.45); q.globalAlpha = a * 0.94; q.fillStyle = C.green; q.fill(p); q.globalAlpha = a; q.strokeStyle = C.greenEdge; q.lineWidth = 1.8 * px; q.stroke(p); });
    if (surfaces.green?.[active]) { q.save(); q.clip(surfaces.green[active]); contours(0.3); q.restore(); }
    q.globalAlpha = 1;
  }

  // ---- drawing the play over it ----
  function label(t, x, y, size, colour, align = 'left', style = '') {
    g.font = `${style} ${size}px ${FACE}`; g.textAlign = align; g.lineJoin = 'round'; g.strokeStyle = 'rgba(243,235,218,.9)'; g.lineWidth = size * 0.32; g.strokeText(t, x, y); g.fillStyle = colour; g.fillText(t, x, y);
  }
  function chip(x, y, z, big, small, side, sizes = [17, 14]) {   // a small paper label; x is its left, right or centre edge
    g.font = `${sizes[0] * z}px ${FACE}`; const a = g.measureText(big).width; g.font = `italic ${sizes[1] * z}px ${FACE}`;
    const w = Math.max(a, g.measureText(small).width) + 20 * z, h = (sizes[0] + sizes[1]) * z * 1.45 + 3 * z;
    const l = clamp(side === 'right' ? x - w : side === 'centre' ? x - w / 2 : x, 6, W - w - 6), t = clamp(y - h / 2, 6, H - h - 6);
    g.fillStyle = 'rgba(247,241,227,.95)'; g.strokeStyle = C.greenEdge; g.lineWidth = 1.1 * z; g.beginPath(); g.rect(l, t, w, h); g.fill(); g.stroke();
    g.textAlign = 'center'; g.fillStyle = sizes[0] > 20 ? C.purple : C.ink; g.font = `${sizes[0] * z}px ${FACE}`; g.fillText(big, l + w / 2, t + sizes[0] * 1.25 * z);
    g.fillStyle = '#4b4d45'; g.font = `italic ${sizes[1] * z}px ${FACE}`; g.fillText(small, l + w / 2, t + h - sizes[1] * 0.55 * z);
  }
  function disc(n, p, r, alpha, colour) {
    g.globalAlpha = alpha; g.fillStyle = '#fff'; g.beginPath(); g.arc(...p, r + 1.5, 0, 7); g.fill(); g.fillStyle = colour; g.beginPath(); g.arc(...p, r, 0, 7); g.fill();
    g.font = `${r * 1.25}px ${FACE}`; g.textAlign = 'center'; g.fillStyle = '#fff'; g.fillText(n, p[0], p[1] + r * 0.42); g.globalAlpha = 1;
  }
  function draw(t) {
    const o = state(t), m = o.cam, { h, w, s } = o, z = clamp(Math.min(W, H) / 520, 0.85, 2.1);
    const key = [m.x, m.y, m.a, m.k, h.n, o.fade, showRelief, cv.width, cv.height].join();
    if (key !== cacheKey) {
      cache ??= document.createElement('canvas');
      if (cache.width !== cv.width || cache.height !== cv.height) { cache.width = cv.width; cache.height = cv.height; }
      ground(cache.getContext('2d'), m, h.n, s.prev?.n, o.fade); cacheKey = key;
    }
    g.setTransform(1, 0, 0, 1, 0, 0); g.globalAlpha = 1; g.drawImage(cache, 0, 0); g.setTransform(dpr, 0, 0, dpr, 0, 0);
    const c = Math.cos(m.a), sn = Math.sin(m.a), S = p => { const x = p[0] - m.x, y = p[1] - m.y; return [W / 2 + (x * c + y * sn) * m.k, H / 2 + (y * c - x * sn) * m.k]; };
    const pin = S(h.pin), tee = S(h.tee), yd = YARD * m.k, open = o.fade * (1 - o.close);
    for (const q of D.others) disc(q.n, S(q.green), 8 * z, 0.4, C.dark);
    for (const q of D.holes) if (q.n !== h.n) disc(q.n, S(q.pin), 8 * z, 0.4, C.purple);
    // Distance arcs from the pin, every 50 yards.
    const back = Math.atan2(tee[1] - pin[1], tee[0] - pin[0]), length = dist(h.tee, h.pin) / YARD;
    if (open > 0.02) for (let y = 100; y <= 300 && y < length - 40; y += 50) {
      const r = y * yd, half = Math.asin(Math.min(1, 62 / y));
      g.globalAlpha = open * 0.9; g.strokeStyle = C.arc; g.lineWidth = 1.3 * z; g.setLineDash([7 * z, 5 * z]); g.beginPath(); g.arc(...pin, r, back - half, back + half); g.stroke(); g.setLineDash([]);
      const e = [-1, 1].map(d => [pin[0] + Math.cos(back + d * half) * r, pin[1] + Math.sin(back + d * half) * r]).sort((a, b) => b[0] - a[0])[0];
      if (e[1] < H - 8) label(y, e[0] + 7 * z, e[1] + 5 * z, 14 * z, C.arc);
    }
    for (const t2 of h.tees) {
      const p = S(t2), e = 2.7 * z; g.globalAlpha = o.fade; g.lineWidth = 1.2 * z; g.strokeStyle = C.purple; g.fillStyle = dist(t2, h.tee) < 0.5 ? C.purple : C.paper;
      for (const d of [-6 * z, 6 * z]) { g.beginPath(); g.rect(p[0] + d - e, p[1] - e, 2 * e, 2 * e); g.fill(); g.stroke(); }
    }
    if (!o.close) disc(h.n, [tee[0], tee[1] + 21 * z], 10 * z, o.fade, C.purple);
    // The line of play, faint, then the shots so far.
    g.globalAlpha = 0.55 * open; g.strokeStyle = '#7f8078'; g.lineWidth = 1.3 * z; g.beginPath(); h.route.forEach((p, i) => i ? g.lineTo(...S(p)) : g.moveTo(...S(p))); g.stroke();
    const line = (a, b, alpha) => { g.globalAlpha = alpha; g.strokeStyle = C.ink; g.lineWidth = 2.1 * z; g.lineCap = 'round'; g.beginPath(); g.moveTo(...S(a)); g.lineTo(...S(b)); g.stroke(); };
    const worn = s.prev ? 0 : mix(1, 0.35, o.close);
    w.shots.forEach((q, i) => {
      if (i >= s.n) return;
      line(q.from, q.finish, worn);
      if (i < w.shots.length - 1) { g.lineWidth = 1.9 * z; g.beginPath(); g.arc(...S(q.finish), 4.6 * z, 0, 7); g.stroke(); }
    });
    if (s.s) line(s.s.from, o.ball, 1);
    g.lineWidth = 1.8 * z; g.strokeStyle = '#fff'; g.globalAlpha = 0.95;
    w.putts.forEach((p, i) => {
      const rolling = s.k === 'putt' && i === s.pi, upTo = rolling ? o.rolled : i < (s.pi ?? 0) ? Infinity : 0;
      if (!upTo) return;
      g.beginPath(); for (let j = 0; 2 * j < p.path.length && j <= upTo; j++) { const q = S([p.path[2 * j], p.path[2 * j + 1]]); j ? g.lineTo(...q) : g.moveTo(...q); }
      if (rolling) g.lineTo(...S(o.ball)); g.stroke();
    });
    // The flag.
    const fh = mix(30, 54, o.close) * z; g.globalAlpha = 1; g.fillStyle = C.greenEdge; g.beginPath(); g.ellipse(...pin, mix(2, 4.4, o.close) * z, mix(2, 3.6, o.close) * z, 0, 0, 7); g.fill();
    g.strokeStyle = C.greenEdge; g.lineWidth = 1.8 * z; g.beginPath(); g.moveTo(...pin); g.lineTo(pin[0], pin[1] - fh); g.stroke();
    g.fillStyle = C.purple; g.beginPath(); g.moveTo(pin[0], pin[1] - fh); g.lineTo(pin[0] + fh * 0.45, pin[1] - fh * 0.86); g.lineTo(pin[0], pin[1] - fh * 0.72); g.fill();
    // The ball, larger as it climbs, its shadow falling away from it.
    if (o.ball && !s.prev && !s.gone) {
      const b = S(o.ball), r = (4.2 + o.up * 0.26) * z;
      if (o.up > 0.3) { g.globalAlpha = 0.2; g.fillStyle = '#2a2418'; g.beginPath(); g.arc(b[0] + o.up * 0.5 * z, b[1] + o.up * 0.62 * z, r * 0.86, 0, 7); g.fill(); }
      g.globalAlpha = 1; g.fillStyle = '#fff'; g.strokeStyle = C.ink; g.lineWidth = 1.8 * z; g.beginPath(); g.arc(...b, r, 0, 7); g.fill(); g.stroke();
    }
    if (s.said != null) {
      const q = w.shots[s.said], p = S(q.finish), left = p[0] > W * 0.62, on = q.on.toLowerCase(); g.globalAlpha = ease(o.u * 4);
      chip(p[0] + (left ? -14 : 14) * z, p[1], z, `${q.club} ${q.carry}`, q.total - q.carry > 7 ? `runs to ${q.total}, ${on}` : on, left ? 'right' : 'left');
    }
    if (s.done) { g.globalAlpha = ease(o.u * 4); chip(W / 2, H * 0.13, z, w.putts.length ? w.score : 'Not on the green yet', `${w.strokes} strokes`, 'centre', [32, 16]); }
    g.globalAlpha = 1; scale(m, z); panel(o, t);
  }
  function scale(m, z) {   // north and a scale bar
    const x = 30 * z, y = H - 30 * z, r = 14 * z, a = -m.a, P = (l, c) => [x + Math.sin(a) * l + Math.cos(a) * c, y - Math.cos(a) * l + Math.sin(a) * c];
    g.strokeStyle = C.ink; g.lineWidth = z; g.beginPath(); g.arc(x, y, r, 0, 7); g.stroke(); g.fillStyle = C.dark; g.beginPath(); g.moveTo(...P(r * 1.35, 0)); g.lineTo(...P(0, 3.4 * z)); g.lineTo(...P(0, -3.4 * z)); g.fill();
    const n = P(r * 1.95, 0); label('N', n[0], n[1] + 4 * z, 11 * z, C.ink, 'center', 'italic');
    const yards = [100, 50, 10].find(v => m.k * YARD * v < W * 0.34) || 10; g.fillStyle = C.dark; g.fillRect(x + r + 26 * z, y + 8 * z, yards * YARD * m.k, 3 * z); label(`${yards} yards`, x + r + 26 * z, y + 3 * z, 13 * z, C.ink);
  }

  // ---- the panel: the hole, its height profile, and the way it is being played ----
  let panelKey = '';
  const say = (id, t) => { if ($(id).textContent !== t) $(id).textContent = t; };
  function along(h, p) {   // how far along the line of play a point lies, 0 to 1
    let best = Infinity, at = 0, sum = 0; const all = h.route.slice(1).reduce((a, q, i) => a + dist(q, h.route[i]), 0);
    for (let i = 1; i < h.route.length; i++) {
      const a = h.route[i - 1], b = h.route[i], l = Math.max(dist(a, b), 1e-6), t = clamp(((p[0] - a[0]) * (b[0] - a[0]) + (p[1] - a[1]) * (b[1] - a[1])) / l / l, 0, 1), d = dist(p, between2(a, b, t));
      if (d < best) { best = d; at = (sum + t * l) / all; } sum += l;
    }
    return at;
  }
  function panel(o, t) {
    const { h, w, s } = o, key = h.n + w.letter;
    if (key !== panelKey) {
      panelKey = key; say('num', String(h.n)); say('name', h.name); say('meta', `Par ${h.par} · ${h.yards} yards`); say('title', w.title); say('text', w.text);
      say('clubs', w.shots.map(q => `${q.club} ${q.carry}`).join(' · ')); $('ways').classList.toggle('one', h.ways.length < 2);
      $('letters').replaceChildren(...h.ways.map((q, i) => { const b = document.createElement('button'); b.textContent = q.letter; b.setAttribute('aria-pressed', q === w); b.onclick = () => { way[h.n] = i; plan(); panelKey = ''; goHole(s.hi); setPlaying(true); }; return b; }));
    }
    const ball = s.done ? h.pin : o.ball || h.tee, u = along(h, ball), z = h.profile, i = u * (z.length - 1), under = mix(z[i | 0], z[Math.min(z.length - 1, (i | 0) + 1)], i % 1), end = z[z.length - 1];
    profile(z, u, under, o.up);
    // Feet above or below the tee, from the ground under the ball itself (the profile is the line of play's).
    const feet = groundFeet(ball) - groundFeet(h.tee), r = Math.round(feet);
    say('ground', s.done || s.start || s.prev ? (Math.abs(end) < 1.5 ? 'Tee and green at the same height' : `${Math.abs(Math.round(end))} ft ${end < 0 ? 'downhill' : 'uphill'} from tee to green`)
      : s.close ? (first => `Putting from ${first < 1.5 ? 'a foot' : Math.round(first) + ' feet'}`)(w.putts[0].feet) : `Ground under the ball ${r === 0 ? 'level with' : `${Math.abs(r)} ft ${r < 0 ? 'below' : 'above'}`} the tee`);
    if (!scrubbing) $('seek').value = t / total * 1000;
  }
  function profile(z, u, under, up) {
    const w = pc.clientWidth, h = pc.clientHeight; if (pc.width !== Math.round(w * dpr) || pc.height !== Math.round(h * dpr)) { pc.width = Math.round(w * dpr); pc.height = Math.round(h * dpr); }
    pg.setTransform(dpr, 0, 0, dpr, 0, 0); pg.clearRect(0, 0, w, h);
    const lo = Math.min(...z), hi = Math.max(...z), span = Math.max(20, hi - lo), base = (hi + lo) / 2 - span / 2, X = v => 7 + v * (w - 14), Y = v => h - 8 - (v - base) / span * (h - 34);
    const ridge = () => z.forEach((v, i) => i ? pg.lineTo(X(i / (z.length - 1)), Y(v)) : pg.moveTo(X(0), Y(v)));
    pg.beginPath(); ridge(); pg.lineTo(X(1), h - 1); pg.lineTo(X(0), h - 1); pg.fillStyle = 'rgba(91,63,140,.13)'; pg.fill();
    pg.beginPath(); ridge(); pg.strokeStyle = C.purple; pg.lineWidth = 1.8; pg.lineJoin = 'round'; pg.stroke();
    pg.fillStyle = C.ink; for (const [x, v] of [[0, z[0]], [1, z[z.length - 1]]]) { pg.beginPath(); pg.arc(X(x), Y(v), 3.5, 0, 7); pg.fill(); }
    const x = X(u), y = Y(under), top = Math.max(7, y - up * 0.75);
    pg.strokeStyle = C.ink; pg.lineWidth = 1; pg.setLineDash([2, 3]); pg.beginPath(); pg.moveTo(x, y); pg.lineTo(x, top); pg.stroke(); pg.setLineDash([]);
    pg.fillStyle = '#fff'; pg.lineWidth = 1.8; pg.beginPath(); pg.arc(x, top, 5.5, 0, 7); pg.fill(); pg.stroke();
  }

  // ---- sound: the drone playthrough's recorded strikes, putt and cup ----
  let ac = null, soundOn = true; const recorded = {};
  function audio() {
    if (!ac) {
      try { ac = new AudioContext(); } catch (e) { return null; }
      for (const [k, url] of Object.entries(SOUNDS)) fetch(url).then(r => r.arrayBuffer()).then(b => ac.decodeAudioData(b)).then(b => { recorded[k] = b; }).catch(() => { });
    }
    if (ac.state !== 'running') ac.resume().catch(() => { });
    return ac;
  }
  const strike = (to, buffer, gain, when) => { if (!buffer) return; const s = to.createBufferSource(), a = to.createGain(); s.buffer = buffer; a.gain.value = gain; s.connect(a).connect(to.destination); s.start(when); };
  function cues() {   // [seconds, recording, loudness]
    return steps.flatMap(s => s.k === 'fly' ? [[s.t, /driver|wood/i.test(s.s.club) ? 'driver' : 'iron', s.s.kind === 'Chip' ? 0.5 : 1]]
      : s.k === 'putt' ? [[s.t, 'putt', clamp(0.45 + s.p.feet / 30, 0.45, 1)], ...(s.p.holed ? [[s.t + s.d - 0.05, 'cup', 1]] : [])] : []);
  }

  // ---- playing it ----
  let last = 0, loop = 0, scrubbing = false, filmScale = 0;   // filmScale: video pixels per page pixel while an MP4 is made
  function size() {
    const r = $('map').getBoundingClientRect(); W = r.width; H = r.height; dpr = filmScale || Math.min(devicePixelRatio || 1, 2);
    cv.width = Math.round(W * dpr); cv.height = Math.round(H * dpr); const part = total ? T / total : 0; cacheKey = ''; plan(); T = part * total; draw(T);
  }
  function tick(now) {
    loop = 0; if (!playing) return;
    const from = T; T += Math.min(0.1, (now - last) / 1000); last = now;
    if (soundOn && ac?.state === 'running') for (const [t, k, gain] of cues()) if (t >= from && t < T) strike(ac, recorded[k], gain, ac.currentTime);
    if (T >= total) { T = total - 0.001; setPlaying(false); }
    draw(T); if (playing) loop = requestAnimationFrame(tick);
  }
  function setPlaying(on) {
    playing = on; say('play', on ? 'Pause' : 'Play');
    if (on) { if (soundOn) audio(); if (!loop) { last = performance.now(); loop = requestAnimationFrame(tick); } }
  }
  const goHole = i => { const s = steps.find(x => x.hi === i && x.start); if (s) { T = s.t; draw(T); } };
  const restart = () => { T = 0; setPlaying(true); };
  $('play').onclick = () => !playing && T >= total - 0.05 ? restart() : setPlaying(!playing);
  $('seek').oninput = e => { scrubbing = true; T = e.target.value / 1000 * total * 0.9999; draw(T); scrubbing = false; };
  $('relief').onclick = () => { showRelief = !showRelief; $('relief').setAttribute('aria-pressed', showRelief); draw(T); };
  $('sound').onclick = () => { soundOn = !soundOn; $('sound').setAttribute('aria-pressed', soundOn); if (soundOn && playing) audio(); };
  $('prev').onclick = () => goHole(Math.max(0, state(T).s.hi - 1)); $('next').onclick = () => goHole(Math.min(D.holes.length - 1, state(T).s.hi + 1));
  $('ways').hidden = D.holes.every(h => h.ways.length < 2);   // else a hole with one way keeps the row's space, so nothing below it moves
  if (D.holes.length < 2) $('prev').style.display = $('next').style.display = 'none';
  addEventListener('keydown', e => { if (e.key === ' ' && e.target.tagName !== 'BUTTON') { e.preventDefault(); $('play').click(); } });

  // ---- MP4 export: Studio drives this in a hidden browser, the same way as the drone playthrough's (PlaythroughVideo) ----
  // Every frame is drawn at its own moment of the clip and encoded by the browser's own H.264 and AAC encoders; Studio
  // collects the pieces a batch at a time (step) and writes the file.
  const exporter = (() => {
    let video = null, film = null, q = null, still = null, stillKey = '', fps = 30, frames = 0, next = 0, videoConfig = null, audioConfig = null, failed = null; const pictures = [], sounds = [];
    const base64 = bytes => new Promise(r => { const f = new FileReader(); f.onload = () => r(f.result.slice(f.result.indexOf(',') + 1)); f.readAsDataURL(new Blob([bytes])); });
    const bytesOf = chunk => { const b = new Uint8Array(chunk.byteLength); chunk.copyTo(b); return b; };
    // The panel is page text: paint each box, then its words line by line where the page laid them out.
    function paint(el, to) {
      const cs = getComputedStyle(el); if (cs.display === 'none' || cs.visibility === 'hidden' || el.tagName === 'CANVAS') return;
      const r = el.getBoundingClientRect(); if (!r.width || !r.height) return;
      const fill = (colour, x, y, w, h) => { if (w > 0 && h > 0 && !/^rgba\(.*,\s*0\)$|^transparent$/.test(colour)) { to.fillStyle = colour; to.fillRect(x, y, w, h); } };
      const [bt, br, bb, bl] = ['Top', 'Right', 'Bottom', 'Left'].map(s => parseFloat(cs[`border${s}Width`]) || 0);
      fill(cs.backgroundColor, r.left, r.top, r.width, r.height);
      fill(cs.borderTopColor, r.left, r.top, r.width, bt); fill(cs.borderBottomColor, r.left, r.bottom - bb, r.width, bb); fill(cs.borderLeftColor, r.left, r.top, bl, r.height); fill(cs.borderRightColor, r.right - br, r.top, br, r.height);
      for (const n of el.childNodes) if (n.nodeType === 1) paint(n, to); else if (n.nodeType === 3 && n.data.trim()) words(n, cs, to);
    }
    function words(node, cs, to) {
      to.fillStyle = cs.color; to.font = `${cs.fontStyle} ${cs.fontWeight} ${cs.fontSize} ${cs.fontFamily}`; to.textAlign = 'left'; to.textBaseline = 'alphabetic'; to.letterSpacing = cs.letterSpacing === 'normal' ? '0px' : cs.letterSpacing;
      const range = document.createRange(); let line = '', x = 0, top = null, bottom = 0;
      const flush = () => { if (line.trim()) { const m = to.measureText(line), a = m.fontBoundingBoxAscent, d = m.fontBoundingBoxDescent; to.fillText(line, x, top + (bottom - top - a - d) / 2 + a); } line = ''; };
      for (let i = 0; i < node.data.length; i++) {
        range.setStart(node, i); range.setEnd(node, i + 1); const b = range.getBoundingClientRect(); if (!b.width && !b.height) continue;
        if (top === null || Math.abs(b.top - top) > 2) { flush(); x = b.left; top = b.top; bottom = b.bottom; }
        line += node.data[i];
      }
      flush();
    }
    // One whole frame: the map, the panel (repainted only when its words change) and the profile.
    function compose(t) {
      draw(t);
      const k = film.width / innerWidth, m = cv.getBoundingClientRect(), p = pc.getBoundingClientRect(), key = $('panel').innerText;
      if (key !== stillKey) {
        stillKey = key; const to = still.getContext('2d'); to.setTransform(1, 0, 0, 1, 0, 0); to.fillStyle = getComputedStyle(document.body).backgroundColor; to.fillRect(0, 0, still.width, still.height); to.scale(k, k); paint($('panel'), to);
      }
      q.drawImage(still, 0, 0); q.drawImage(cv, m.left * k, m.top * k, m.width * k, m.height * k); q.drawImage(pc, p.left * k, p.top * k, p.width * k, p.height * k);
    }
    async function soundtrack(seconds) {
      const off = new OfflineAudioContext(2, Math.ceil(seconds * 48000), 48000), got = {};
      for (const [k, url] of Object.entries(SOUNDS)) got[k] = await off.decodeAudioData(await (await fetch(url)).arrayBuffer());
      for (const [t, k, gain] of cues()) strike(off, got[k], gain, Math.max(0, t));
      return off.startRendering();
    }
    function begin(o) {
      setPlaying(false); fps = o?.fps || 30; next = 0; pictures.length = sounds.length = 0; failed = videoConfig = audioConfig = null; stillKey = '';
      document.body.classList.add('film'); if (o?.width) filmScale = o.width / innerWidth; size();
      film = document.createElement('canvas'); film.width = (o?.width || Math.round(innerWidth * devicePixelRatio)) & ~1; film.height = (o?.height || Math.round(innerHeight * devicePixelRatio)) & ~1; q = film.getContext('2d');
      still = document.createElement('canvas'); still.width = film.width; still.height = film.height;
      frames = Math.ceil(total * fps) + Math.round(fps * 0.8);   // a moment on the last score
      return { width: film.width, height: film.height, fps, frames, audio: false };
    }
    return {
      begin, still: t => { compose(t); return film; },   // begin and still draw frames without an encoder, for checks
      async start(o) {
        const about = begin(o);
        video = new VideoEncoder({ output: (c, meta) => { if (meta?.decoderConfig?.description && !videoConfig) videoConfig = new Uint8Array(meta.decoderConfig.description); pictures.push([c.type === 'key', c.timestamp, bytesOf(c)]); }, error: e => { failed = 'video: ' + e.message; } });
        video.configure({ codec: 'avc1.640028', width: film.width, height: film.height, bitrate: o?.bitrate || 10e6, framerate: fps, latencyMode: 'quality', avc: { format: 'avc' } });
        try {
          const track = await soundtrack(frames / fps), L = track.getChannelData(0), R = track.getChannelData(1), step = 4800; let broken = null;
          const enc = new AudioEncoder({ output: (c, meta) => { if (meta?.decoderConfig?.description && !audioConfig) audioConfig = new Uint8Array(meta.decoderConfig.description); sounds.push(bytesOf(c)); }, error: e => { broken = e; } });
          enc.configure({ codec: 'mp4a.40.2', sampleRate: 48000, numberOfChannels: 2, bitrate: 160000 });
          for (let i = 0; i < track.length; i += step) {
            const n = Math.min(step, track.length - i), d = new Float32Array(n * 2); d.set(L.subarray(i, i + n), 0); d.set(R.subarray(i, i + n), n);
            const a = new AudioData({ format: 'f32-planar', sampleRate: 48000, numberOfFrames: n, numberOfChannels: 2, timestamp: Math.round(i / 48 * 1000), data: d }); enc.encode(a); a.close();
          }
          await enc.flush(); if (broken) throw broken; enc.close(); about.audio = true;
        } catch (e) { sounds.length = 0; audioConfig = null; }   // a computer that can't encode AAC gets a silent video
        return about;
      },
      async step(n) {
        if (failed) throw new Error(failed);
        for (const end = Math.min(frames, next + n); next < end; next++) {
          compose(Math.min(total - 0.001, next / fps));
          const f = new VideoFrame(film, { timestamp: Math.round(next * 1e6 / fps), duration: Math.round(1e6 / fps) }); video.encode(f, { keyFrame: next % (fps * 2) === 0 }); f.close();
          while (video.encodeQueueSize > 6) await new Promise(r => setTimeout(r, 2));
        }
        if (next >= frames) await video.flush();
        if (failed) throw new Error(failed);
        const v = [], a = []; for (const [key, ts, bytes] of pictures.splice(0)) v.push([key, ts, await base64(bytes)]); for (const bytes of sounds.splice(0)) a.push(await base64(bytes));
        return { done: next >= frames, at: next, frames, video: v, audio: a, videoConfig: videoConfig ? await base64(videoConfig) : null, audioConfig: audioConfig ? await base64(audioConfig) : null };
      },
      close() { try { video?.close(); } catch (e) { } video = film = q = still = null; },
    };
  })();

  size(); new ResizeObserver(() => { const r = $('map').getBoundingClientRect(); if (r.width !== W || r.height !== H) size(); }).observe($('map'));
  window.overheadPlaythrough = {
    get total() { return total; }, get timeline() { return steps.map(s => ({ hole: s.h.n, kind: s.k, t0: s.t, t1: s.t + s.d })); },
    draw: t => { setPlaying(false); T = clamp(+t, 0, total - 0.001); draw(T); }, play: () => setPlaying(true), pause: () => setPlaying(false), restart, exporter,
    state: () => ({ t: T, playing, total, hole: state(T).h.n, way: state(T).w.letter, sound: ac?.state === 'running' && soundOn }),
  };
  if (fixed !== null) overheadPlaythrough.draw(+fixed); else if (!matchMedia('(prefers-reduced-motion:reduce)').matches) setPlaying(true); else setPlaying(false);
  document.body.dataset.ready = '1';
})();
