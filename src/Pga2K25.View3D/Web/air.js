  // ---- wind and sea while walking or flying: made in the page from noise, so no recordings (7.3) ----
  // For feel only: the wind isn't the course's. The sea is louder near the shore and silent past about 450 m.
  const air = (() => {
    let ctx, master, wind, windTone, surf, playing = false, on = true, due = 0, seen = 0;
    const shore = [];
    if (S.sea != null) for (let z = 0; z < NZ - 8; z += 8) for (let x = 0; x < NX - 8; x += 8) {
      const i = z * NX + x, wet = H[i] < S.sea; if (wet !== (H[i + 8] < S.sea) || wet !== (H[i + 8 * NX] < S.sea)) shore.push(G.minX + x * CELL, G.minZ + z * CELL);
    }
    const toShore = (x, zw) => { let d = Infinity; for (let i = 0; i < shore.length; i += 2) d = Math.min(d, (shore[i] - x) ** 2 + (shore[i + 1] - zw) ** 2); return Math.sqrt(d); };
    function make(c, out) {
      const rate = c.sampleRate, n = rate * 12, over = rate * 1, buf = c.createBuffer(2, n, rate);
      for (let ch = 0; ch < 2; ch++) {   // brown-ish noise whose end is blended into its start, so the loop has no seam
        const d = buf.getChannelData(ch), raw = new Float32Array(n + over); let y = 0;
        for (let i = 0; i < raw.length; i++) { y = y * 0.985 + (Math.random() * 2 - 1) * 0.17; raw[i] = y; }
        for (let i = 0; i < n; i++) { const k = i < over ? i / over : 1; d[i] = raw[i] * Math.sqrt(k) + (k < 1 ? raw[n + i] * Math.sqrt(1 - k) : 0); }
      }
      const noise = (at, speed) => { const s = c.createBufferSource(); s.buffer = buf; s.loop = true; s.playbackRate.value = speed; s.start(0, at); return s; };
      const filter = (type, f, q) => { const b = c.createBiquadFilter(); b.type = type; b.frequency.value = f; b.Q.value = q; return b; };
      const gain = g => { const x = c.createGain(); x.gain.value = g; return x; };
      const sway = (hz, amount, to) => { const o = c.createOscillator(), g = gain(amount); o.frequency.value = hz; o.connect(g).connect(to); o.start(); };
      windTone = filter('bandpass', 420, 0.6); wind = gain(0.5); const gust = gain(0.7);
      sway(0.09, 0.22, gust.gain); sway(0.23, 0.12, gust.gain); sway(0.13, 130, windTone.frequency);
      noise(0, 1).connect(windTone).connect(gust).connect(wind).connect(out);
      surf = gain(0); const swell = gain(0.5); sway(0.105, 0.34, swell.gain); sway(0.071, 0.12, swell.gain);
      noise(5, 0.8).connect(filter('lowpass', 900, 0.3)).connect(swell).connect(surf).connect(out);
    }
    const levels = (metres, high) => ({ surf: 0.75 * Math.pow(clamp(1 - metres / 450, 0, 1), 1.6), wind: 0.42 + 0.25 * clamp(high / 20, 0, 1) });
    function place() {
      if (!ctx) return; const l = levels(toShore(P.x, -P.z), P.y - ground(P.x, -P.z)), t = ctx.currentTime;
      surf.gain.setTargetAtTime(l.surf, t, 0.6); wind.gain.setTargetAtTime(l.wind, t, 0.6);
    }
    function hush() { playing = false; master.gain.setTargetAtTime(0, ctx.currentTime, 0.25); setTimeout(() => { if (!playing) ctx.suspend(); }, 1800); }
    return {
      make, levels, toShore, state: () => ({ playing, on, has: !!ctx }), set(v) { on = v; this.tell(); },
      tell() {   // called every drawn frame and on every change: sound only while a walk or flight is moving
        seen = performance.now();
        const want = on && !!walk && !walk.paused && !document.hidden;
        if (want && !ctx) { try { ctx = new AudioContext(); master = ctx.createGain(); master.gain.value = 0; master.connect(ctx.destination); make(ctx, master); } catch (e) { on = false; return; } }
        if (!ctx) return;
        // A page the host has put away may stop drawing without being told: no picture for a second and a half, no sound.
        if (want && !playing) { const beat = setInterval(() => { if (!playing) clearInterval(beat); else if (performance.now() - seen > 1500) { clearInterval(beat); hush(); } }, 500); }
        if (want && !playing) { playing = true; ctx.resume(); master.gain.setTargetAtTime(0.5, ctx.currentTime, 0.7); } else if (!want && playing) hush();
        const now = performance.now(); if (playing && now > due) { due = now + 200; place(); }
      },
    };
  })();
  document.addEventListener('visibilitychange', () => air.tell());
