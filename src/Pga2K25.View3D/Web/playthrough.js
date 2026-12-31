  // ---- drone playthrough (the hole sim's best plan, played once and filmed) ----
  // Inserted into view3d.html's script, so it shares the page's scene, ground and camera. It runs only when the page
  // carries a plan (#play). The camera is a pure function of the clip's time, so any moment can be drawn on its own
  // (the scrub bar and Studio's checks use that).
  /*{{SOUNDS}}*/
  const PLAY = JSON.parse(($('play') && $('play').textContent) || 'null');
  if (PLAY && PLAY.shots && PLAY.shots.length) startPlaythrough(PLAY);

  function startPlaythrough(D) {
    const T = THREE, YD = 0.9144;
    document.body.classList.add('playing');
    routes.visible = false; labels.visible = false;
    contour.step.value = 1 / FT; contour.every.value = 5; contour.on.value = 1; $('tContours').checked = true;
    // The hole's model ends a little past play: haze hides its edges.
    scene.fog = new T.FogExp2(FAR, 0.0009);

    // ---- small helpers in game X/Z ----
    const sub = (a, b) => [a[0] - b[0], a[1] - b[1]], len = v => Math.hypot(v[0], v[1]);
    const nrm = v => { const l = len(v) || 1; return [v[0] / l, v[1] / l]; };
    const add = (a, v, k) => [a[0] + v[0] * k, a[1] + v[1] * k], right = v => [v[1], -v[0]];
    const mix = (a, b, k) => [a[0] + (b[0] - a[0]) * k, a[1] + (b[1] - a[1]) * k];
    const ss = e => { e = clamp(e, 0, 1); return e * e * (3 - 2 * e); };
    const flat = d => new T.Vector3(d[0], 0, -d[1]);
    const UP = new T.Vector3(0, 1, 0);
    const yds = (a, b) => len(sub(a, b)) / YD;

    // On a green the ball sits on the greens book's own surface when it is shown (it is finer than the map's ground).
    const ray = new T.Raycaster(), DOWN = new T.Vector3(0, -1, 0), probe = new T.Vector3();
    function surface(x, zw) {
      for (const m of greenSets) {
        if (!m.group.visible || Math.hypot(m.centre.x - x, m.centre.z + zw) > m.radius + 2) continue;
        ray.set(probe.set(x, 3000, -zw), DOWN);
        const hit = ray.intersectObject(m.group.children[0], false)[0];
        if (hit) return hit.point.y;
      }
      return ground(x, zw);
    }
    const on = (p, lift) => new T.Vector3(p[0], surface(p[0], p[1]) + (lift || 0), -p[1]);

    // ---- the clip's timeline ----
    const shots = D.shots, putts = D.putts || [];
    const CLIP = []; let clock = 0;
    const seg = (name, dur, data) => { CLIP.push({ name, t0: clock, t1: clock + dur, ...data }); clock += dur; };
    shots.forEach((s, i) => {
      s.dir = nrm(sub(s.land, s.from)); if (!isFinite(s.dir[0])) s.dir = [0, 1];
      s.k = clamp(s.carry / 300, 0.3, 1);
      s.roll = len(sub(s.finish, s.land));
      if (i === 0) seg('address', 2.2, { s: 0 });
      seg('flight', Math.max(1.2, s.hang), { s: i });
      seg('roll', 0.9 + Math.min(2.2, s.roll / 10), { s: i });
      seg('move', i + 1 < shots.length ? 2.2 : 2.5, { s: i, to: i + 1 });
    });
    putts.forEach((p, i) => {
      p.pts = []; for (let k = 0; k + 1 < p.path.length; k += 2) p.pts.push([p.path[k], p.path[k + 1]]);
      if (i > 0) seg('wait', 0.8, { p: i });
      seg('putt', Math.max(0.6, (p.pts.length - 1) * p.step), { p: i });
    });
    seg('end', 3.6, {});
    const TOTAL = clock;
    const segAt = t => CLIP.find(s => t < s.t1) || CLIP[CLIP.length - 1];
    const flightOf = i => CLIP.find(x => x.name === 'flight' && x.s === i), puttOf = i => CLIP.find(x => x.name === 'putt' && x.p === i);
    const cup = putts.length ? putts[putts.length - 1].pts.at(-1) : shots.at(-1).finish;

    // ---- the ball's path ----
    // Each shot carries its flight curve: share of the carry and share of the peak at equal steps of time, so the ball
    // rushes out, peaks past half way and drops in steeply. flightPt takes the share of the shot's time in the air.
    function flightPt(s, e) {
      const c = s.curve, n = c.length / 2 - 1, k = clamp(e, 0, 1) * n, i = Math.min(n - 1, Math.floor(k)), f = k - i;
      const u = c[2 * i] + (c[2 * i + 2] - c[2 * i]) * f, h = c[2 * i + 1] + (c[2 * i + 3] - c[2 * i + 1]) * f;
      const a = on(s.from, 0.03), b = on(s.land, 0.03);
      const p = new T.Vector3().lerpVectors(a, b, u); p.y += s.apex * h; return p;
    }
    function rollPt(s, e) {   // a hop, a smaller one, then a roll that slows to a stop
      const h1 = Math.min(0.55, s.roll > 0 ? s.hop / Math.max(s.roll, 0.01) : 0), h2 = h1 * 0.35;
      const hh = Math.min(2, s.hop * 0.35);
      const g = (k, y) => on(mix(s.land, s.finish, k), 0.03 + y);
      if (s.roll < 0.3) return g(1, 0);
      if (e < 0.3) { const k = e / 0.3; return g(h1 * k, hh * 4 * k * (1 - k)); }
      if (e < 0.45) { const k = (e - 0.3) / 0.15; return g(h1 + h2 * k, hh * 0.25 * 4 * k * (1 - k)); }
      const k = (e - 0.45) / 0.55; return g(h1 + h2 + (1 - h1 - h2) * (1 - (1 - k) * (1 - k)), 0);
    }
    function puttPt(p, e) {
      const f = clamp(e, 0, 1) * (p.pts.length - 1), i = Math.min(p.pts.length - 2, Math.floor(f));
      if (p.pts.length < 2) return p.pts[0];
      return mix(p.pts[i], p.pts[i + 1], f - i);
    }
    function ballAt(t) {
      const s = segAt(t), e = clamp((t - s.t0) / (s.t1 - s.t0), 0, 1);
      if (s.name === 'address') return on(shots[0].from, 0.03);
      if (s.name === 'flight') return flightPt(shots[s.s], e);
      if (s.name === 'roll') return rollPt(shots[s.s], e);
      if (s.name === 'move') return on(shots[s.s].finish, 0.03);
      if (s.name === 'wait') return on(putts[s.p - 1].pts.at(-1), 0.03);
      if (s.name === 'putt') {
        const p = putts[s.p], at2 = puttPt(p, e), b = on(at2, 0.03);
        if (p.holed && e > 0.97) b.y -= (e - 0.97) * 3;
        return b;
      }
      return on(cup, -0.1);
    }

    // ---- what is drawn: ball, tracers, target rings, putt lines ----
    const FX = new T.Group(); scene.add(FX);
    const ball = new T.Mesh(new T.SphereGeometry(1, 20, 14), new T.MeshLambertMaterial({ color: 0xffffff, emissive: 0x555555 }));
    ball.renderOrder = 20; FX.add(ball);
    const tracer = shots.map(() => ({
      core: new T.Mesh(new T.BufferGeometry(), new T.MeshBasicMaterial({ color: 0xff4422, fog: false, transparent: true })),
      glow: new T.Mesh(new T.BufferGeometry(), new T.MeshBasicMaterial({ color: 0xff8855, fog: false, transparent: true, opacity: 0.28, depthWrite: false, blending: T.AdditiveBlending })),
    }));
    tracer.forEach(tr => { tr.core.renderOrder = tr.glow.renderOrder = 18; FX.add(tr.core, tr.glow); });
    const puttLines = putts.map(() => { const m = new T.Mesh(new T.BufferGeometry(), new T.MeshBasicMaterial({ color: 0xffffff, transparent: true, opacity: 0.9, fog: false })); FX.add(m); return m; });
    function tube(mesh, pts, r) {
      mesh.geometry.dispose();
      mesh.geometry = pts.length < 2 ? new T.BufferGeometry() : new T.TubeGeometry(new T.CatmullRomCurve3(pts), Math.max(2, pts.length * 2), r, 8, false);
    }
    function ring(centre, r0, r1) {   // a target ring draped on the ground
      const geo = new T.RingGeometry(r0, r1, 72, 1).rotateX(-Math.PI / 2), p = geo.attributes.position;
      for (let i = 0; i < p.count; i++) { const x = centre[0] + p.getX(i), z = centre[1] - p.getZ(i); p.setXYZ(i, x, ground(x, z) + 0.3, -z); }
      const m = new T.Mesh(geo, new T.MeshBasicMaterial({ color: 0xffe066, transparent: true, opacity: 0.85, depthWrite: false, side: T.DoubleSide, fog: false }));
      m.renderOrder = 17; FX.add(m); return m;
    }
    const rings = shots.map(s => { const r = clamp(s.carry * 0.03, 2, 9); return ring(s.land, r * 0.82, r); });

    // Where each shot would land played many times (the simulator's), shown as the ball comes down to it.
    // Lifted clear of the native grass, which would swallow the lines; a chip's sits low, as the drone is close.
    const patterns = shots.map(s => { const g = s.pattern ? landingPattern(s.pattern, s.kind === 'Chip' ? 0.12 : 0.45, len(sub(s.land, cup)) / YD > 40) : null; if (g) { setPatternFade(g, 0); FX.add(g); } return g; });
    function patternAt(i, t) {   // 0 to 1: fades in over the last second of the flight, out as the drone leaves for the next shot
      const fl = flightOf(i), mv = CLIP.find(x => x.name === 'move' && x.s === i);
      return patterns[i] ? clamp((t - fl.t1 + 1) / 0.6, 0, 1) * clamp((mv.t0 + 1 - t) / 0.6, 0, 1) : 0;
    }

    // ---- the drone ----
    function addressCam(s) {
      const back = 6 + 10 * s.k, up = 1.8 + 2.4 * s.k, d = s.dir;
      return { p: on(s.from, up).addScaledVector(flat(d), -back).addScaledVector(flat(right(d)), 1 + 2 * s.k), l: on(add(s.from, d, 40 + 120 * s.k), 4 * s.k) };
    }
    function chaseCam(s, t0, t) {
      const hang = Math.max(1.2, s.hang), u = clamp((t - t0) / hang, 0, 1);
      const lag = flightPt(s, clamp((t - 0.5 - t0) / hang, 0, 1));
      const p = lag.clone().addScaledVector(flat(s.dir), -(8 + 18 * s.k)).addScaledVector(UP, 2 + 3.5 * s.k).addScaledVector(flat(right(s.dir)), 1 + 2 * s.k);
      const floor = surface(p.x, -p.z) + 2; if (p.y < floor) p.y = floor;
      return { p, l: flightPt(s, u).addScaledVector(flat(s.dir), 10 + 20 * s.k) };
    }
    function watchCam(s) {   // the drone peels off and waits beside the landing area
      const side = right(s.dir), spot = add(add(s.land, side, 12 + 34 * s.k), s.dir, -(10 + 24 * s.k));
      const p = on(spot, 0); p.y = Math.max(p.y, surface(s.land[0], s.land[1])) + 5 + 14 * s.k; return p;
    }
    function puttCam(p, back) {
      // A putt from beside the hole has no line of its own: look along the putt before it (or the last shot) instead.
      const a = p.pts[0], dist = len(sub(cup, a)), i = putts.indexOf(p);
      const d = dist > 0.4 ? nrm(sub(cup, a)) : i > 0 ? puttCam(putts[i - 1]).d : shots.at(-1).dir;
      const b = back == null ? clamp(dist * 0.3 + 1.6, 1.8, 5) : back;
      return { p: on(a, 0.8 + b * 0.12).addScaledVector(flat(d), -b).addScaledVector(flat(right(d)), -0.35), l: on(mix(cup, a, 0.15), -0.1), d };
    }
    function endCam() {
      const last = putts.length ? puttCam(putts[putts.length - 1]) : { d: shots.at(-1).dir };
      return { p: on(cup, 20).addScaledVector(flat(last.d), -32).addScaledVector(flat(right(last.d)), 10), l: on(cup, 0) };
    }
    function camAt(t) {
      const s = segAt(t), e = clamp((t - s.t0) / (s.t1 - s.t0), 0, 1), b = ballAt(t);
      if (s.name === 'address') return addressCam(shots[0]);
      if (s.name === 'flight') {
        const sh = shots[s.s], c = chaseCam(sh, s.t0, t), w = ss((e - 0.5) / 0.32);
        if (e < 0.05) { const a = addressCam(sh), k = ss(e / 0.05); c.p.lerpVectors(a.p, c.p, k); c.l.lerpVectors(a.l, c.l, k); }
        return { p: c.p.lerp(watchCam(sh), w), l: c.l.lerp(b, w) };
      }
      if (s.name === 'roll') { const p = watchCam(shots[s.s]); return { p: p.lerp(b, 0.08 * e), l: b }; }
      if (s.name === 'move') {
        const from = { p: watchCam(shots[s.s]).lerp(on(shots[s.s].finish, 0), 0.08), l: on(shots[s.s].finish, 0) };
        const to = s.to < shots.length ? addressCam(shots[s.to]) : putts.length ? puttCam(putts[0]) : endCam(), k = ss(e);
        const p = new T.Vector3().lerpVectors(from.p, to.p, k); p.y += Math.sin(Math.PI * k) * (4 + 6 * shots[s.s].k);
        return { p, l: new T.Vector3().lerpVectors(from.l, to.l, k) };
      }
      if (s.name === 'putt' || s.name === 'wait') {
        const p = putts[s.name === 'wait' ? s.p - 1 : s.p], c = puttCam(p), k = s.name === 'wait' ? 1 : ss(e);
        const ballNow = s.name === 'wait' ? p.pts.at(-1) : puttPt(p, e);
        const follow = on(ballNow, 0.7).addScaledVector(flat(c.d), -1.8);
        const cam = { p: c.p.clone().lerp(follow, 0.5 * k), l: c.l };
        if (s.name === 'wait') {   // swing round behind the next putt
          const n = puttCam(putts[s.p]), q = ss(e);
          return { p: cam.p.lerp(n.p, q), l: cam.l.lerp(n.l, q) };
        }
        return cam;
      }
      const last = putts.length ? puttPt(putts[putts.length - 1], 1) : shots.at(-1).finish;
      const startCam = putts.length ? (() => { const c = puttCam(putts[putts.length - 1]); return { p: c.p.clone().lerp(on(last, 0.7).addScaledVector(flat(c.d), -1.8), 0.5), l: c.l }; })() : watchCam(shots.at(-1));
      const from = startCam.p || startCam, look = startCam.l || on(cup, 0), to = endCam(), k = ss(e);
      return { p: new T.Vector3().lerpVectors(from, to.p, k), l: new T.Vector3().lerpVectors(look, to.l, k) };
    }

    // ---- the heads-up display ----
    const css = document.createElement('style');
    css.textContent = `
    .playing #left, .playing #panel, .playing #holes, .playing #read { display: none !important; }
    .hud { position: fixed; background: var(--glass); border: 1px solid var(--line); border-radius: 10px; backdrop-filter: blur(8px); color: var(--ink); }
    #hHead { left: 14px; top: 14px; padding: 10px 14px; max-width: 340px; }
    #hHead b { font-size: 17px; font-weight: 600; } #hHead div { color: var(--dim); font-size: 12px; margin-top: 2px; }
    #hPlan { right: 14px; top: 14px; padding: 8px 10px; width: 270px; }
    #hPlan .st { display: grid; grid-template-columns: 22px 1fr; gap: 0 8px; padding: 5px 4px; border-radius: 7px; opacity: .55; }
    #hPlan .st.on { opacity: 1; background: rgba(232,196,104,.16); } #hPlan .st.done { opacity: .85; }
    #hPlan .n { grid-row: span 2; width: 22px; height: 22px; border-radius: 50%; background: rgba(255,255,255,.1); display: grid; place-items: center; font-weight: 600; font-size: 12px; }
    #hPlan .st.on .n { background: var(--gold); color: #1d2420; } #hPlan .st.done .n { background: #5fae6a; color: #fff; }
    #hPlan .w { color: var(--dim); font-size: 12px; }
    #hRead { left: 50%; bottom: 64px; transform: translateX(-50%); padding: 8px 18px; display: flex; gap: 22px; align-items: baseline; font-variant-numeric: tabular-nums; }
    #hRead .k { color: var(--dim); font-size: 11px; text-transform: uppercase; letter-spacing: .06em; } #hRead .v { font-size: 20px; font-weight: 600; }
    #hEnd { left: 50%; top: 42%; transform: translate(-50%,-50%); padding: 16px 30px; text-align: center; display: none; }
    #hEnd b { font-size: 30px; color: var(--gold); display: block; } #hEnd span { color: var(--dim); } #hEnd small { display: block; margin-top: 8px; color: var(--dim); font-size: 10px; opacity: 0.8; }
    #hBar { left: 14px; right: 14px; bottom: 14px; padding: 6px 10px; display: flex; gap: 10px; align-items: center; }
    #hBar input[type=range] { flex: 1; accent-color: var(--gold); } #hTime { color: var(--dim); font-variant-numeric: tabular-nums; min-width: 84px; text-align: right; }
    #hKey { left: 14px; bottom: 66px; padding: 8px 14px; font-size: 12.5px; line-height: 1.75; display: none; }
    #hNote { left: 14px; top: 104px; padding: 5px 10px; color: var(--dim); font-size: 11px; max-width: 340px; }
    .playing #greenKey { bottom: 62px; }
    @media (max-width: 760px) { #hPlan, #hNote { display: none; } #hKey { bottom: 132px; } }`;
    document.head.appendChild(css);
    const esc = s => String(s).replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));
    const div = (id, html) => { const d = document.createElement('div'); d.id = id; d.className = 'hud'; d.innerHTML = html; document.body.appendChild(d); return d; };
    div('hHead', `<b>${esc(D.course)} · Hole ${D.hole}</b><div>Par ${D.par} · ${D.yards} yds · ${esc(D.tee)} · pin ${D.pin} · ${esc(D.player)} · ${esc(D.condition)}</div><div>Drone playthrough of the hole sim's best plan</div>`);
    const steps = shots.map(s => [`${s.kind} · ${s.club}`, `${s.note}<br>${Math.round(s.carry)} carry · ${Math.round(s.total)} total · finishes in ${s.finishesOn.toLowerCase()}`]);
    if (putts.length) steps.push([`Putts · ${putts.length}`, putts.map(p => `${p.feet < 3 ? p.feet.toFixed(1) : Math.round(p.feet)} ft`).join(', then ')]);
    const plan = div('hPlan', steps.map((s, i) => `<div class="st"><div class="n">${i + 1}</div><div>${esc(s[0])}</div><div class="w">${s[1]}</div></div>`).join(''));
    const key = div('hKey', `<b>Where this shot lands</b><br>${PATTERN_KEY}`);
    const read = div('hRead', '');
    const end = div('hEnd', `<b>${esc(D.score)} ${D.strokes}</b><span>The sim expects ${D.expected.toFixed(2)} from this tee · its best plan shown</span>${SOUNDS ? '<small>Cup sound: “Drop ball in cup-1” by AGFX, freesound.org, CC BY 4.0</small>' : ''}`);
    div('hNote', esc(D.placeholders || '') + (D.notes && D.notes.length ? ' ' + esc(D.notes.join(' ')) : ''));
    div('hBar', `<button id="hPlay" title="Play or pause (Space)">❚❚</button><button id="hAgain" title="Play again">↺</button><input id="hScrub" type="range" min="0" max="${TOTAL}" step="0.01" value="0"><span id="hTime"></span><button id="hSpeed" title="Speed">1×</button><button id="hSound" title="Turn the sound off">🔊 Mute</button>`);

    // ---- sound: recorded strikes, putt and cup (SOUNDS, packed in the page at the top), a made-up chime; made-up stand-ins until they're decoded ----
    let ac = null, soundOn = true, T0 = 0; const played = new Set(), REC = {};   // T0: start offset, for the export's soundtrack
    function audio() {
      if (!ac) {
        try { ac = new AudioContext(); } catch (e) { soundOn = false; }
        if (ac && typeof SOUNDS === 'object') for (const [k, url] of Object.entries(SOUNDS))
          fetch(url).then(r => r.arrayBuffer()).then(b => ac.decodeAudioData(b)).then(buf => { REC[k] = buf; }).catch(() => {});
      }
      if (ac && soundOn && ac.state !== 'running') ac.resume().catch(() => {});   // muted stays quiet
      return ac;
    }
    function rec(k, g, t) { if (!REC[k]) return false; const s = ac.createBufferSource(), a = ac.createGain(); s.buffer = REC[k]; a.gain.value = g; s.connect(a).connect(ac.destination); s.start((ac.currentTime + T0) + (t || 0)); return true; }
    function tone(f, t, d, g) { const o = ac.createOscillator(), a = ac.createGain(); o.frequency.value = f; a.gain.setValueAtTime(g, (ac.currentTime + T0) + t); a.gain.exponentialRampToValueAtTime(1e-4, (ac.currentTime + T0) + t + d); o.connect(a).connect(ac.destination); o.start((ac.currentTime + T0) + t); o.stop((ac.currentTime + T0) + t + d + 0.05); }
    function noise(t, d, g, f) { const n = ac.createBuffer(1, Math.ceil(ac.sampleRate * d), ac.sampleRate), c = n.getChannelData(0); for (let i = 0; i < c.length; i++) c[i] = (Math.random() * 2 - 1) * Math.pow(1 - i / c.length, 3); const s = ac.createBufferSource(), b = ac.createBiquadFilter(), a = ac.createGain(); s.buffer = n; b.type = 'bandpass'; b.frequency.value = f; a.gain.value = g; s.connect(b).connect(a).connect(ac.destination); s.start((ac.currentTime + T0) + t); }
    const SFX = {
      // Woods get the driver's crack; irons, wedges and chips the iron strike (chips softer).
      strike: s => {
        const wood = /driver|wood/i.test(s.club || ''), chip = s.kind === 'Chip';
        if (!rec(wood ? 'driver' : 'iron', chip ? 0.5 : 1)) { noise(0, 0.08, chip ? 0.8 : 1.6, wood ? 2600 : 2000); tone(180, 0, 0.12, 0.25); }
      },
      // A tap-in is struck softer than a long putt.
      putt: p => { const g = clamp(0.45 + p.feet / 30, 0.45, 1); if (!rec('putt', g)) noise(0, 0.04, 0.6 * g, 1800); },
      cup: () => {
        if (!rec('cup', 1)) { [0, 0.07, 0.13, 0.17].forEach((t, i) => noise(t, 0.05, 0.9 - i * 0.15, 1400 + i * 300)); tone(140, 0.2, 0.25, 0.35); }
        tone(784, 0.9, 0.9, 0.08); tone(1175, 0.97, 1.1, 0.06);
      },
    };
    const cues = CLIP.filter(x => x.name === 'flight').map(x => [x.t0, 'strike', shots[x.s]]).concat(CLIP.filter(x => x.name === 'putt').map(x => [x.t0, 'putt', putts[x.p]]));
    if (putts.length && putts[putts.length - 1].holed) cues.push([puttOf(putts.length - 1).t1 - 0.05, 'cup']);
    function cue(t) {
      for (const [ct, n, what] of cues) {
        const id = n + ct; if (t < ct || played.has(id)) continue;
        played.add(id);
        if (soundOn && t - ct < 0.3 && audio() && ac.state === 'running') SFX[n](what);
      }
    }
    // Sound is on unless muted. Studio's web view lets it play straight away; a browser that wants a click first gets
    // its sound back on the first click or key anywhere on the page, and the button says so meanwhile.
    const soundLabel = () => {
      const b = $('hSound'), blocked = soundOn && ac && ac.state !== 'running';
      b.textContent = !soundOn ? '🔇 Muted' : blocked ? '🔈 Click for sound' : '🔊 Mute';
      b.title = !soundOn ? 'Turn the sound back on' : blocked ? 'This browser plays sound after a click' : 'Turn the sound off';
    };
    $('hSound').onclick = e => {
      e.stopPropagation();
      if (soundOn && ac && ac.state !== 'running') audio();   // the click that lets the browser play: keep the sound on
      else { soundOn = !soundOn; if (soundOn) audio(); else if (ac) ac.suspend().catch(() => {}); }
      setTimeout(soundLabel, 80);
    };
    const wake = () => { if (soundOn) { audio(); setTimeout(soundLabel, 80); } };
    window.addEventListener('pointerdown', wake, { once: true }); window.addEventListener('keydown', wake, { once: true });

    // ---- drawing one moment ----
    function draw(t) {
      const s = segAt(t), b = ballAt(t);
      const close = s.name === 'putt' || s.name === 'wait' || s.name === 'end' || (s.name === 'move' && s.to >= shots.length && t > s.t0 + 1);
      if (camera.near !== (close ? 0.08 : 1.0)) { camera.near = close ? 0.08 : 1.0; camera.updateProjectionMatrix(); }
      const c = camAt(t);
      // The ball: true size up close, grown with distance so it stays in sight from the drone.
      const dist = c.p.distanceTo(b), r = Math.max(0.0214, dist * 0.0042);
      ball.scale.setScalar(r); ball.position.copy(b).setY(b.y + r); ball.visible = s.name !== 'end';
      shots.forEach((sh, i) => {
        const fl = flightOf(i), u = t < fl.t0 ? 0 : clamp((t - fl.t0) / (fl.t1 - fl.t0), 0, 1);
        const pts = []; if (u > 0.002) for (let k = 0; k <= 60; k++) pts.push(flightPt(sh, (k / 60) * u));
        const radius = clamp(0.06 + 0.1 * sh.k, 0.06, 0.16);
        tube(tracer[i].core, pts, radius); tube(tracer[i].glow, pts, radius * 3);
        tracer[i].core.material.opacity = t > fl.t1 + 2 ? 0.55 : 1;
        rings[i].visible = t <= fl.t1 + 0.6 && (i === 0 || t >= CLIP.find(x => x.name === 'move' && x.to === i).t0) && !(patternAt(i, t) > 0);
        if (patterns[i]) setPatternFade(patterns[i], patternAt(i, t));
      });
      const keyed = Math.max(0, ...shots.map((_, i) => patternAt(i, t)));
      key.style.display = keyed > 0.01 ? 'block' : 'none'; key.style.opacity = keyed;
      putts.forEach((p, i) => {
        const seg2 = puttOf(i);
        if (t <= seg2.t0) return tube(puttLines[i], [], 0.01);
        const e = clamp((t - seg2.t0) / (seg2.t1 - seg2.t0), 0, 1), n = Math.max(2, Math.ceil(e * (p.pts.length - 1)));
        const pts = []; for (let k = 0; k < n; k++) pts.push(on(p.pts[k], 0.025));
        pts.push(on(puttPt(p, e), 0.025)); tube(puttLines[i], pts, 0.012);
      });
      // The plan card and the readout.
      const shotNow = s.name === 'address' ? 0 : s.name === 'flight' || s.name === 'roll' ? s.s : s.name === 'move' ? Math.min(s.to, shots.length) : shots.length;
      const stepNow = s.name === 'end' ? steps.length : shotNow;
      plan.querySelectorAll('.st').forEach((el, i) => { el.className = 'st' + (i === stepNow ? ' on' : i < stepNow ? ' done' : ''); });
      const cell = (k, v) => `<div><div class="k">${k}</div><div class="v">${v}</div></div>`;
      const at2 = [b.x, -b.z], left = l => l * YD < 30 ? `${Math.round(len(sub(l, cup)) * 3.28084)} ft` : '';
      if (s.name === 'address') { const f = shots[0]; read.innerHTML = cell('Club', esc(f.club)) + cell('To the landing', `${Math.round(f.carry)} yds`) + cell('To the pin', `${Math.round(yds(f.from, cup))} yds`); }
      else if (s.name === 'flight') { const f = shots[s.s]; read.innerHTML = cell('Club', esc(f.club)) + cell('Carry', `${Math.round(yds(f.from, at2))} yds`) + cell('Height', `${Math.max(0, Math.round((b.y - surface(b.x, -b.z)) * 3.28084))} ft`); }
      else if (s.name === 'roll' || s.name === 'move') { const f = shots[s.s], d = len(sub(at2, cup)); read.innerHTML = cell(esc(f.club), `${Math.round(yds(f.from, at2))} yds`) + cell('Carry', `${Math.round(f.carry)} yds`) + cell('Left', d < 27 ? `${Math.round(d * 3.28084)} ft` : `${Math.round(d / YD)} yds`); }
      else if (s.name === 'putt' || s.name === 'wait') { const i = s.name === 'wait' ? s.p - 1 : s.p; read.innerHTML = cell('Putt', `${i + 1} of ${putts.length}`) + cell('Left', `${(Math.round(len(sub(at2, cup)) * 32.8084) / 10).toFixed(1)} ft`) + cell('Green', 'greens book'); }
      read.style.display = s.name === 'end' ? 'none' : 'flex';
      end.style.display = s.name === 'end' && t > s.t0 + 0.4 ? 'block' : 'none';
      $('hTime').textContent = `${t.toFixed(1)} / ${TOTAL.toFixed(1)} s`; $('hScrub').value = t;
      driveTo(c.p, c.l);
    }
    // Puts the camera exactly here and draws now: no easing, the clip has its own.
    function driveTo(p, l) {
      anim = null; coast = null; if (walk) endWalk(false);
      P.copy(p); TP.copy(P); L.copy(l); TL.copy(L); VP.set(0, 0, 0); VL.set(0, 0, 0);
      camera.position.copy(P); camera.lookAt(L); sky.position.copy(P);
      greensNear(); dress(P, L); shade(); renderer.shadowMap.needsUpdate = true; renderer.render(scene, camera);
    }

    // ---- playing ----
    let t = 0, playing = !calm.matches, speed = 1, last = 0, loop = 0;
    const speeds = [1, 0.5, 0.25, 2];
    const setPlaying = v => { playing = v; $('hPlay').textContent = playing ? '❚❚' : '▶'; if (playing) { audio(); setTimeout(soundLabel, 80); kick(); } };
    const restart = () => { t = 0; played.clear(); setPlaying(true); };
    $('hPlay').onclick = () => { if (t >= TOTAL) return restart(); setPlaying(!playing); };
    $('hAgain').onclick = restart;
    $('hSpeed').onclick = () => { speed = speeds[(speeds.indexOf(speed) + 1) % speeds.length]; $('hSpeed').textContent = speed + '×'; };
    $('hScrub').oninput = e => { t = +e.target.value; played.clear(); for (const [ct, n] of cues) if (ct < t) played.add(n + ct); draw(t); };
    window.addEventListener('keydown', e => { if (e.key === ' ' || e.code === 'Space') { e.preventDefault(); $('hPlay').onclick(); } });
    function tick(now) {
      loop = 0;
      const dt = last ? Math.min(0.05, (now - last) / 1000) : 0; last = now;
      if (!playing) { last = 0; return; }
      t = Math.min(TOTAL, t + dt * speed);
      cue(t); draw(t);
      if (t >= TOTAL) { setPlaying(false); return; }
      kick();
    }
    function kick() { if (!loop) loop = requestAnimationFrame(tick); }
    const fixed = new URLSearchParams(location.search).get('t');
    window.dronePlaythrough = {
      total: TOTAL, timeline: CLIP.map(x => ({ name: x.name, t0: x.t0, t1: x.t1 })), draw: x => { setPlaying(false); t = clamp(+x, 0, TOTAL); draw(t); },
      play: () => setPlaying(true), pause: () => setPlaying(false), restart, state: () => ({ t, playing, total: TOTAL, sound: !!(ac && ac.state === 'running'), recorded: Object.keys(REC) }),
    };
    // ---- MP4 export (6.0): Studio drives this in a hidden browser, one hole per run ----
    // Every frame is drawn at its own moment of the clip (not recorded off the screen, so the video is smooth on any
    // computer), the panels are painted over it, and the browser's own encoders make H.264 video and AAC sound.
    // Studio collects the encoded pieces a batch at a time (step) and writes the MP4 itself, so little is held here.
    dronePlaythrough.exporter = (() => {
      let venc = null, aenc = null, comp = null, g = null, fps = 30, frames = 0, next = 0, vcfg = null, acfg = null, err = null;
      const vout = [], aout = [];
      const b64 = bytes => new Promise(r => { const f = new FileReader(); f.onload = () => r(f.result.slice(f.result.indexOf(',') + 1)); f.readAsDataURL(new Blob([bytes])); });
      const bytesOf = chunk => { const b = new Uint8Array(chunk.byteLength); chunk.copyTo(b); return b; };
      // The panels (title, plan, readout, note, end card) are page elements, not part of the 3D picture: paint each
      // box's background and border, then its text line by line where the page laid it out.
      const PANELS = ['hHead', 'hPlan', 'hRead', 'hKey', 'hNote', 'hEnd'];
      function paintBox(el, alpha, k) {
        const cs = getComputedStyle(el);
        if (cs.display === 'none' || cs.visibility === 'hidden') return;
        const a = alpha * +cs.opacity; if (a <= 0.01) return;
        const r = el.getBoundingClientRect(); if (!r.width || !r.height) return;
        const rad = Math.min(parseFloat(cs.borderTopLeftRadius) || 0, r.width / 2, r.height / 2) * k;
        g.globalAlpha = a;
        if (!/rgba\(.*,\s*0\)|transparent/.test(cs.backgroundColor)) { g.fillStyle = cs.backgroundColor; g.beginPath(); g.roundRect(r.left * k, r.top * k, r.width * k, r.height * k, rad); g.fill(); }
        const bw = parseFloat(cs.borderTopWidth) || 0;
        if (bw > 0 && cs.borderTopStyle !== 'none') { g.strokeStyle = cs.borderTopColor; g.lineWidth = bw * k; g.beginPath(); g.roundRect((r.left + bw / 2) * k, (r.top + bw / 2) * k, (r.width - bw) * k, (r.height - bw) * k, rad); g.stroke(); }
        for (const n of el.childNodes) {
          if (n.nodeType === 1) paintBox(n, a, k);
          else if (n.nodeType === 3 && n.data.trim()) paintText(n, cs, a, k);
        }
      }
      function paintText(node, cs, a, k) {
        const s = cs.textTransform === 'uppercase' ? node.data.toUpperCase() : node.data;
        g.globalAlpha = a; g.fillStyle = cs.color; g.textBaseline = 'alphabetic';
        g.font = `${cs.fontStyle} ${cs.fontWeight} ${parseFloat(cs.fontSize) * k}px ${cs.fontFamily}`;
        const range = document.createRange();
        let line = '', x = 0, top = null, bottom = 0;
        const flush = () => {
          if (!line.trim()) { line = ''; return; }
          const m = g.measureText(line), asc = m.fontBoundingBoxAscent, desc = m.fontBoundingBoxDescent;
          g.fillText(line, x * k, top * k + ((bottom - top) * k - (asc + desc)) / 2 + asc); line = '';
        };
        for (let i = 0; i < node.data.length; i++) {
          range.setStart(node, i); range.setEnd(node, i + 1);
          const b = range.getBoundingClientRect(); if (!b.width && !b.height) continue;
          if (top === null || Math.abs(b.top - top) > 2) { flush(); x = b.left; top = b.top; bottom = b.bottom; }
          line += s[i];
        }
        flush();
      }
      async function soundtrack(seconds) {
        const off = new OfflineAudioContext(2, Math.ceil(seconds * 48000), 48000), recs = {};
        for (const [k2, url] of Object.entries(SOUNDS)) recs[k2] = await off.decodeAudioData(await (await fetch(url)).arrayBuffer());
        const was = ac, wasRec = { ...REC };
        ac = off; Object.assign(REC, recs);
        try { for (const [ct, n, what] of cues) { T0 = ct; SFX[n](what); } } finally { T0 = 0; ac = was; for (const k2 of Object.keys(recs)) delete REC[k2]; Object.assign(REC, wasRec); }
        return off.startRendering();
      }
      return {
        async start(opts) {
          fps = opts?.fps || 30; next = 0; vout.length = 0; aout.length = 0; err = null; vcfg = null; acfg = null;
          // The video's own size, whatever the screen's scaling.
          if (opts?.width) { renderer.setPixelRatio(opts.width / innerWidth); renderer.setSize(innerWidth, innerHeight, false); }
          const src = renderer.domElement, W = (opts?.width || src.width) & ~1, H = (opts?.height || src.height) & ~1;
          frames = Math.ceil(TOTAL * fps) + Math.round(fps * 1.5);   // a moment on the end card
          comp = document.createElement('canvas'); comp.width = W; comp.height = H; g = comp.getContext('2d');
          venc = new VideoEncoder({ output: (c, meta) => { if (meta?.decoderConfig?.description && !vcfg) vcfg = new Uint8Array(meta.decoderConfig.description); vout.push([c.type === 'key', c.timestamp, bytesOf(c)]); }, error: e => { err = 'video: ' + e.message; } });
          venc.configure({ codec: 'avc1.640028', width: W, height: H, bitrate: opts?.bitrate || 10e6, framerate: fps, latencyMode: 'quality', avc: { format: 'avc' } });
          let audio = false;
          try {
            const buf = await soundtrack(frames / fps);
            aenc = new AudioEncoder({ output: (c, meta) => { if (meta?.decoderConfig?.description && !acfg) acfg = new Uint8Array(meta.decoderConfig.description); aout.push(bytesOf(c)); }, error: e => { err = 'audio: ' + e.message; } });
            aenc.configure({ codec: 'mp4a.40.2', sampleRate: 48000, numberOfChannels: 2, bitrate: 160000 });
            const L = buf.getChannelData(0), R = buf.getChannelData(1), step = 4800;
            for (let i = 0; i < buf.length; i += step) {
              const n = Math.min(step, buf.length - i), d = new Float32Array(n * 2); d.set(L.subarray(i, i + n), 0); d.set(R.subarray(i, i + n), n);
              const ad = new AudioData({ format: 'f32-planar', sampleRate: 48000, numberOfFrames: n, numberOfChannels: 2, timestamp: Math.round(i / 48 * 1000), data: d });
              aenc.encode(ad); ad.close();
            }
            await aenc.flush(); aenc.close(); audio = true;
          } catch (e) { err = null; aout.length = 0; audio = false; }
          return { width: W, height: H, fps, frames, audio };
        },
        async step(n) {
          if (err) throw new Error(err);
          const end = Math.min(frames, next + n), k = comp.width / innerWidth;
          for (; next < end; next++) {
            dronePlaythrough.draw(Math.min(TOTAL, next / fps));
            g.globalAlpha = 1; g.drawImage(renderer.domElement, 0, 0, comp.width, comp.height);
            for (const id of PANELS) if ($(id)) paintBox($(id), 1, k);
            g.globalAlpha = 1;
            const f = new VideoFrame(comp, { timestamp: Math.round(next * 1e6 / fps), duration: Math.round(1e6 / fps) });
            venc.encode(f, { keyFrame: next % (fps * 2) === 0 }); f.close();
            while (venc.encodeQueueSize > 6) await new Promise(r => setTimeout(r, 2));
          }
          if (next >= frames) await venc.flush();
          if (err) throw new Error(err);
          const video = [];
          for (const [key, ts, bytes] of vout.splice(0)) video.push([key, ts, await b64(bytes)]);
          const audio = [];
          for (const bytes of aout.splice(0)) audio.push(await b64(bytes));
          return { done: next >= frames, at: next, frames, video, audio, videoConfig: vcfg ? await b64(vcfg) : null, audioConfig: acfg ? await b64(acfg) : null };
        },
        close() { try { venc?.close(); } catch (e) { } venc = null; comp = null; g = null; },
      };
    })();
    soundLabel();
    if (fixed !== null) { setPlaying(false); t = clamp(+fixed, 0, TOTAL); draw(t); }
    else { draw(0); if (playing) { audio(); setTimeout(soundLabel, 80); kick(); } }
    document.body.dataset.ready = '1';
  }
