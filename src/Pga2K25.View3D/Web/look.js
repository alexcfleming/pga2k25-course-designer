  // ---- the natural look (7.1): sky, ground detail, leafy plants and native grass ----
  // Inserted into view3d.html's script, so it shares the page's scene, ground and helpers. Decoration only: heights,
  // surface edges, plant spots and shots all come from the course file and are the same with or without it.

  const HASH2 = 'float lHash(vec2 p) { vec3 q = fract(vec3(p.xyx) * 0.1031); q += dot(q, q.yzx + 33.33); return fract((q.x + q.y) * q.z); }\n'
    + 'float lNoise(vec2 p) { vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);\n'
    + '  return mix(mix(lHash(i), lHash(i + vec2(1.0, 0.0)), f.x), mix(lHash(i + vec2(0.0, 1.0)), lHash(i + vec2(1.0, 1.0)), f.x), f.y); }\n';

  // A clear sky with drifting-cloud shapes (they stand still) and the sun where the page's light comes from.
  // The colours are written straight to the screen, and the water reflects the same two (top, haze).
  function skyMaterial() {
    return new THREE.ShaderMaterial({
      side: THREE.BackSide, depthWrite: false, fog: false,
      uniforms: { top: { value: new THREE.Color(0x81b3df) }, haze: { value: HAZE }, low: { value: new THREE.Color(0xb7c6c4) }, sunAt: { value: new THREE.Vector3(0, 1, 0) }, finishOn },
      vertexShader: 'varying vec3 d; void main() { d = position; gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0); }',
      fragmentShader: 'uniform vec3 top, haze, low, sunAt; uniform float finishOn; varying vec3 d;\n' + HASH2 + `
        float lCloud(vec2 p) { float a = 0.5, s = 0.0; for (int i = 0; i < 6; i++) { s += a * lNoise(p); p = mat2(1.6, 1.2, -1.2, 1.6) * p; a *= 0.5; } return s; }
        void main() {
          vec3 v = normalize(d), to = normalize(sunAt); float y = v.y, s = max(dot(v, to), 0.0);
          vec3 c = y > 0.0 ? mix(haze, top, pow(y, 0.48)) : mix(haze, low, min(1.0, -y * 6.0));
          c += vec3(1.0, 0.86, 0.62) * (pow(s, 6.0) * 0.10 + pow(s, 60.0) * 0.18 + smoothstep(0.99985, 0.99995, s));
          if (y > 0.0) {
            vec2 p = v.xz / (y + 0.10) * 0.9 + 3.1;
            float k = lCloud(p), lit = k - lCloud(p + to.xz * 0.18);
            float cover = smoothstep(0.50, 0.74, k) * smoothstep(0.015, 0.16, y);
            c = mix(c, mix(vec3(0.72, 0.77, 0.83), vec3(1.0, 0.99, 0.96), clamp(0.55 + lit * 4.0, 0.0, 1.0)), cover * 0.86);
          }
          gl_FragColor = vec4(finishOn > 0.5 ? pow(c, vec3(2.2)) : c, 1.0);
        }`,
    });
  }

  // Ground detail, drawn by the ground's own shader over the draped picture. What each spot is comes from the surface
  // picture (red sand, green mown, dark green heavy rough, blue bare; black is native), not from guessing at colours. Every layer fades out
  // where a pixel covers more than the detail, so nothing shimmers from far off.
  function groundDetail(shader, kinds, texelsPerMetre) {
    Object.assign(shader.uniforms, { lKinds: { value: kinds }, lLod: { value: Math.max(0, Math.log2(1.4 * texelsPerMetre)) } });
    shader.vertexShader = 'varying vec2 lAt; varying vec3 lUp;\n' + shader.vertexShader.replace('#include <begin_vertex>', '#include <begin_vertex>\n lAt = position.xz; lUp = normal;');
    shader.fragmentShader = 'varying vec2 lAt; varying vec3 lUp; uniform sampler2D lKinds; uniform float lLod; vec2 lSlope = vec2(0.0);\n' + HASH2
      + 'float lTuft(vec2 p) { return lNoise(p * 1.1) * 0.5 + lNoise(p * 2.9 + 4.0) * 0.32 + lNoise(p * 7.1 + 9.0) * 0.18; }\n'
      + shader.fragmentShader.replace('#include <map_fragment>', `#include <map_fragment>
  {
    vec3 kind = texture2D(lKinds, vMapUv).rgb;
    float px = length(fwidth(lAt)), sand = kind.r, mown = kind.g * (1.0 - sand), bare = kind.b * (1.0 - sand) * (1.0 - mown);
    float open = (1.0 - sand) * (1.0 - mown) * (1.0 - bare), steep = smoothstep(0.80, 0.62, normalize(lUp).y), rock = open * steep, wild = open - rock;
    float f1 = 1.0 - smoothstep(0.03, 0.14, px), f2 = 1.0 - smoothstep(0.15, 0.8, px), f3 = 1.0 - smoothstep(1.0, 6.0, px);
    float t = lTuft(lAt), e = 0.12, blade = lNoise(lAt * 34.0) * 0.6 + lNoise(lAt * 71.0) * 0.4;
    vec2 rise = vec2(lTuft(lAt + vec2(e, 0.0)) - t, lTuft(lAt + vec2(0.0, e)) - t) / e;
    float broad = lNoise(lAt * 0.045) * 0.6 + lNoise(lAt * 0.13 + 5.0) * 0.4;
    vec3 base = diffuseColor.rgb;
    // Native: straw and green in drifts, tufty close to. Mown: fine blades. Sand: grain. Rock: bands along the height.
    vec3 w = mix(base, mix(vec3(0.148, 0.218, 0.056), vec3(0.547, 0.414, 0.148), smoothstep(0.30, 0.68, broad + (t - 0.5) * 0.7 * f3)), 0.62);
    w *= 1.0 + (t - 0.5) * 0.95 * f2 + (blade - 0.5) * 0.7 * f1;
    vec3 m = base * vec3(1.02, 0.97, 0.80) * (1.0 + (blade - 0.5) * 0.55 * f1 + (lNoise(lAt * 5.0) - 0.5) * 0.16 * f2 + (broad - 0.5) * 0.14);
    float band = lNoise(vec2(lElev * 1.9 + lNoise(lAt * 0.2) * 2.0, dot(lAt, vec2(0.05)))) * 0.6 + lNoise(lAt * 0.9 + lElev) * 0.4;
    vec3 k = mix(vec3(0.133, 0.106, 0.076), vec3(0.401, 0.325, 0.227), band);
    vec3 s = base * vec3(1.05, 1.0, 0.95) * (1.0 + (blade - 0.5) * 0.16 * f1 + (lNoise(lAt * 1.4) - 0.5) * 0.10 * f2);
    vec3 b = base * (1.0 + (blade - 0.5) * 0.12 * f1);
    vec3 c = w * wild + k * rock + m * mown + s * sand + b * bare;
    // Bunker lips: sand just inside a grass edge is in the lip's shade, and the grass just outside grows long.
    // Waste (sand and bare together) has no cut lip.
    vec3 round = textureLod(lKinds, vMapUv, lLod).rgb;
    float cut = 1.0 - smoothstep(0.2, 0.6, max(kind.b, round.b));
    c *= 1.0 - 0.42 * clamp((sand - round.r) * 1.7, 0.0, 1.0) * sand * f3 * cut;
    c *= 1.0 - 0.28 * clamp((round.r - sand) * 1.8, 0.0, 1.0) * (1.0 - sand) * f3 * cut;
    diffuseColor.rgb = c;
    lSlope = rise * (wild * 0.34 + mown * 0.04 + sand * 0.06 + rock * 0.5) * f2;
    lSlope.x += sand * f1 * 0.10 * cos((lAt.x + lNoise(lAt * 0.7) * 1.6) * 21.0);
  }`).replace('#include <normal_fragment_maps>', '#include <normal_fragment_maps>\n normal = normalize(normal + (viewMatrix * vec4(-lSlope.x, 0.0, -lSlope.y, 0.0)).xyz);');
    shader.fragmentShader = shader.fragmentShader.replace(/\blElev\b/g, 'vElev');   // the contour lines' own height
  }

  // The same made-up numbers every time the page opens.
  const lookRandom = seed => () => { seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0; return seed / 4294967296; };
  function sprite(size, paint) {
    const c = document.createElement('canvas'); c.width = c.height = size; paint(c.getContext('2d'), size);
    const t = new THREE.CanvasTexture(c); t.colorSpace = THREE.SRGBColorSpace; t.anisotropy = 4;
    return t;
  }

  // Plants as crossed cards of leaves round a crown. The stand-in sizes are the old ones: a broadleaf crown about 4 m
  // out and 11 m high at scale 1, a conifer 3 m and 13 m, a bush about 1.3 m and
  // 1.8 m in one of three shapes: spiky (gorse, heather), rounded, or open and twiggy. Each comes twice, the second
  // with a third of the cards, for plants far from the eye.
  function plantShapes() {
    const V = (x, y, z) => new THREE.Vector3(x, y, z);
    const build = (cards, trunk) => {
      const p = [], n = [], u = [], c = [], e = new THREE.Euler(0, 0, 0, 'YXZ'), X = V(), Y = V();
      for (const k of cards) {
        e.set(k.tilt, k.turn, 0); X.set(1, 0, 0).applyEuler(e).multiplyScalar(k.w); Y.set(0, 1, 0).applyEuler(e).multiplyScalar(k.h);
        const q = [[-1, -1], [1, -1], [1, 1], [-1, 1]].map(([a, b]) => k.at.clone().addScaledVector(X, a).addScaledVector(Y, b));
        for (const i of [0, 1, 2, 0, 2, 3]) {
          const m = q[i].clone().sub(k.core).normalize();   // lit as a round crown, not as flat cards
          p.push(q[i].x, q[i].y, q[i].z); n.push(m.x, m.y, m.z); u.push(i === 1 || i === 2 ? 1 : 0, i > 1 ? 1 : 0); c.push(k.s, k.s, k.s);
        }
      }
      if (trunk) {
        const t = trunk.toNonIndexed(), a = t.attributes.position, b = t.attributes.normal;
        for (let i = 0; i < a.count; i++) { p.push(a.getX(i), a.getY(i), a.getZ(i)); n.push(b.getX(i), b.getY(i), b.getZ(i)); u.push(0.5, 0.5); c.push(0.7, 0.5, 0.4); }
      }
      const geo = new THREE.BufferGeometry();
      for (const [name, v, size] of [['position', p, 3], ['normal', n, 3], ['uv', u, 2], ['color', c, 3]]) geo.setAttribute(name, new THREE.Float32BufferAttribute(v, size));
      return geo;
    };
    return [false, true].map(far => {
      const rnd = lookRandom(7), few = far ? 3 : 1, grow = far ? 1.55 : 1;
      const crown = (core, rx, ry, count, size, cut) => {
        const out = [], n = Math.ceil(count / few);
        for (let i = 0; i < n; i++) {
          const y = 1 - (i + 0.5) / n * cut, a = i * 2.39996 + rnd(), q = Math.sqrt(Math.max(0, 1 - y * y)), z = 0.72 + 0.22 * rnd();
          out.push({ at: V(core.x + Math.cos(a) * q * rx * z, core.y + y * ry * z, core.z + Math.sin(a) * q * rx * z), core: V(core.x, core.y - ry * 0.35, core.z),
            w: size * grow * (0.7 + 0.35 * rnd()), h: size * grow * (0.65 + 0.35 * rnd()), turn: rnd() * 6.283, tilt: (rnd() - 0.5) * 1.5, s: 0.62 + 0.45 * (y * 0.5 + 0.5) });
        }
        return out;
      };
      const broad = [[0, 8.3, 0, 2.7], [2, 7, 0.6, 2.3], [-1.6, 7.2, 1.5, 2.3], [-0.9, 6.6, -2, 2.3], [1.2, 6.3, -1.4, 2]].flatMap(([x, y, z, q]) => crown(V(x, y, z), q, q * 0.8, 16, 1.25, 1.8));
      const conifer = [], tiers = far ? 7 : 13, arms = far ? 4 : 7;
      for (let i = 0; i < tiers; i++) {
        const f = i / tiers, y = 2.2 + f * 11.2, q = 3.1 * (1 - f * 0.956);
        for (let j = 0; j < arms; j++) {
          const a = j / arms * 6.283 + i * 0.9;
          conifer.push({ at: V(Math.cos(a) * q * 0.55, y - q * 0.12, Math.sin(a) * q * 0.55), core: V(0, y - 1.6, 0), w: (q * 0.42 + 0.25) * grow, h: q * 0.55 + (far ? 0.7 : 0.35), turn: 1.5708 - a, tilt: -0.95, s: 0.65 + 0.4 * f });
        }
      }
      // Upright sprays from the ground, leaning out towards the edge; and a skirt of leaves that hides the foot.
      const spray = (count, radius, height, size, wild) => {
        const out = [], n = Math.ceil(count / few);
        for (let i = 0; i < n; i++) {
          const a = i * 2.39996 + rnd() * 0.5, q = Math.sqrt((i + 0.5) / n), r = radius * q * (0.8 + 0.35 * rnd()), tall = height * (1 - 0.42 * q * q) * (1 - wild / 2 + wild * rnd());
          out.push({ at: V(Math.cos(a) * r, tall * 0.5, Math.sin(a) * r), core: V(0, -height * 0.25, 0), w: size * grow * (0.8 + 0.4 * rnd()), h: tall * 0.53,
            turn: 1.5708 - a + (rnd() - 0.5) * 1.2, tilt: 0.18 + 0.4 * q * rnd(), s: 0.5 + 0.7 * rnd() });
        }
        return out;
      };
      const skirt = (radius, height, count, size) => {
        const out = [], n = Math.ceil(count / few);
        for (let i = 0; i < n; i++) {
          const a = i * 2.39996, r = radius * (0.75 + 0.3 * rnd());
          out.push({ at: V(Math.cos(a) * r, height * (0.12 + 0.3 * rnd()), Math.sin(a) * r), core: V(0, -0.3, 0), w: size * grow, h: size * grow * 0.8,
            turn: 1.5708 - a + (rnd() - 0.5) * 0.8, tilt: -0.25, s: 0.5 + 0.25 * rnd() });
        }
        return out;
      };
      const spiky = [...spray(46, 1.35, 1.75, 0.42, 0.35), ...skirt(1.35, 1.7, 26, 0.42)];
      const rounded = [...crown(V(0, 0.85, 0), 1.3, 1, 40, 0.42, 1.55), ...crown(V(0.6, 0.7, 0.45), 0.85, 0.85, 16, 0.36, 1.5),
        ...crown(V(-0.6, 0.65, -0.4), 0.8, 0.8, 16, 0.36, 1.5), ...skirt(1.15, 1.2, 18, 0.4)];
      const twiggy = spray(20, 1.35, 1.85, 0.7, 0.8);
      return [build(broad, new THREE.CylinderGeometry(0.22, 0.4, 6.4, far ? 4 : 7).translate(0, 3.2, 0)),
              build(conifer, new THREE.CylinderGeometry(0.1, 0.32, 11, far ? 3 : 6).translate(0, 5.5, 0)), build(spiky), build(rounded), build(twiggy)];
    });
  }

  // A bush's colour, by its name where it is known and by its shape where it isn't.
  function bushColour(name, shape) {
    const known = [['Gorse', 0.18, 0.42, 0.31], ['Nature Pack', 0.125, 0.5, 0.31], ['Heather', 0.9, 0.12, 0.34], ['Maple Red', 0.29, 0.4, 0.24], ['Winter', 0.09, 0.12, 0.36], ['Afghan', 0.095, 0.13, 0.4]];
    const [, h, s, l] = known.find(k => name.includes(k[0])) || (shape === 4 ? known[5] : shape === 2 ? known[0] : ['', 0.25, 0.33, 0.27]);
    return new THREE.Color().setHSL(h, s, l);
  }

  function plantMaterials() {
    const rnd = lookRandom(11);
    const leaves = sprite(256, (g, n) => {
      for (let i = 0; i < 520; i++) {
        const a = rnd() * 6.283, q = Math.sqrt(rnd()) * n * 0.43, y = n / 2 + Math.sin(a) * q, v = 120 + 120 * rnd() * (1 - 0.35 * y / n);
        g.save(); g.translate(n / 2 + Math.cos(a) * q, y); g.rotate(rnd() * 6.283);
        g.fillStyle = `rgb(${v * 0.97 | 0},${v | 0},${v * 0.86 | 0})`; g.beginPath(); g.ellipse(0, 0, 9 + 5 * rnd(), 4 + 2 * rnd(), 0, 0, 6.283); g.fill(); g.restore();
      }
    });
    const needles = sprite(256, (g, n) => {
      g.lineWidth = 2.4;
      for (let i = 0; i < 900; i++) {
        const y = rnd(), x = (rnd() - 0.5) * (0.25 + 0.75 * y), v = 105 + 130 * rnd(), X = n / 2 + x * n * 0.9, Y = y * n * 0.9;
        g.strokeStyle = `rgb(${v * 0.93 | 0},${v | 0},${v * 0.9 | 0})`; g.beginPath(); g.moveTo(X, Y); g.lineTo(X + (rnd() - 0.5 + x) * 34, Y + 10 + 22 * rnd()); g.stroke();
      }
    });
    const spikes = sprite(256, (g, n) => {
      g.lineWidth = 2.2;
      const line = (x, y, X, Y) => { g.beginPath(); g.moveTo(x, y); g.lineTo(X, Y); g.stroke(); };
      for (let i = 0; i < 260; i++) {
        const x = n * (0.2 + 0.6 * rnd()), y = n * (0.35 + 0.65 * rnd()), a = -1.57 + (rnd() - 0.5) * 1.5 + (x / n - 0.5) * 1.1, l = n * (0.1 + 0.16 * rnd()), v = 110 + 140 * rnd();
        g.strokeStyle = `rgb(${v | 0},${v | 0},${v * 0.9 | 0})`; line(x, y, x + Math.cos(a) * l, y + Math.sin(a) * l);
        for (let k = 0; k < 5; k++) {
          const t = l * (0.3 + 0.7 * rnd()), b = a + (rnd() - 0.5) * 2, X = x + Math.cos(a) * t, Y = y + Math.sin(a) * t;
          line(X, Y, X + Math.cos(b) * 9, Y + Math.sin(b) * 9);
        }
      }
    });
    const twigs = sprite(256, (g, n) => {
      const branch = (x, y, a, l, w, forks) => {
        const X = x + Math.cos(a) * l, Y = y + Math.sin(a) * l, v = 120 + 90 * rnd();
        g.strokeStyle = g.fillStyle = `rgb(${v | 0},${v * 0.94 | 0},${v * 0.86 | 0})`; g.lineWidth = w; g.beginPath(); g.moveTo(x, y); g.lineTo(X, Y); g.stroke();
        if (forks < 1) for (let i = 0; i < 4; i++) { g.beginPath(); g.ellipse(X + (rnd() - 0.5) * 12, Y + (rnd() - 0.5) * 12, 3.6, 2.2, rnd() * 3, 0, 6.283); g.fill(); }
        else for (let i = 0; i < 3; i++) branch(X, Y, a + (rnd() - 0.5) * 1.25, l * (0.62 + 0.25 * rnd()), Math.max(1.6, w * 0.68), forks - 1);
      };
      for (let i = 0; i < 7; i++) branch(n * (0.36 + 0.28 * rnd()), n * 0.99, -1.57 + (i - 3) * 0.2 + (rnd() - 0.5) * 0.2, n * 0.25, 4, 4);
    });
    // A tee or a green among trees would put the camera inside a crown: a tree is cut away within 20 m of the eye, a
    // bush within 3 m (they still cast their shadows). The last two are for buried trees, whose tops stand as low as a bush.
    return [[leaves, 20], [needles, 20], [spikes, 3], [leaves, 3], [twigs, 3], [leaves, 3], [needles, 3]].map(([map, clear]) => {
      const m = new THREE.MeshLambertMaterial({ vertexColors: true, map, alphaTest: 0.5, side: THREE.DoubleSide });
      m.onBeforeCompile = shader => {
        shader.fragmentShader = shader.fragmentShader
          .replace('#include <clipping_planes_fragment>', '#include <clipping_planes_fragment>\n if (length(vViewPosition) < ' + clear.toFixed(1) + ') discard;')
          .replace('#include <normal_fragment_begin>', 'vec3 normal = normalize(vNormal); vec3 nonPerturbedNormal = normal;');   // both sides of a card are lit alike
      };
      m.customProgramCacheKey = () => 'plant' + clear;
      return m;
    });
  }

  // Native grass close to the eye. The course file holds none, so it is made up: the same tufts in the same spots every
  // time, only on native ground and, shorter and greener, in heavy rough (never on a drawn surface, water, the shore or a steep face). The ground is cut into
  // tiles, each filled once when it first comes near; tufts thin out with distance and shrink away before the edge.
  function nativeGrass(kindsImage) {
    const TILE = 10, PER = 2200, REACH = 75, HIGH = 60, MAX = 60000, STRIDE = 8;
    const rnd = lookRandom(23), blades = sprite(128, (g, n) => {
      for (let i = 0; i < 46; i++) {
        const x = n * (0.25 + 0.5 * rnd()), v = 150 + 100 * rnd(), lean = (rnd() - 0.5) * n * 0.75, top = n * (0.03 + 0.5 * rnd());
        g.fillStyle = `rgb(${v | 0},${v | 0},${v * 0.9 | 0})`; g.beginPath(); g.moveTo(x - 2.2, n); g.quadraticCurveTo(x, n * 0.5, x + lean, top); g.quadraticCurveTo(x + 2, n * 0.5, x + 2.2, n); g.fill();
      }
    });
    const c = document.createElement('canvas'), W = c.width = Math.min(2048, kindsImage.width), Hh = c.height = Math.max(1, Math.round(kindsImage.height * W / kindsImage.width));
    const g2 = c.getContext('2d', { willReadFrequently: true }); g2.drawImage(kindsImage, 0, 0, W, Hh);
    const px = g2.getImageData(0, 0, W, Hh).data;
    // 1 on native ground, 0.6 (its tufts' height) in heavy rough, 0 anywhere else.
    const native = (x, zw) => {
      const i = (clamp((zw - G.minZ) / (maxZ - G.minZ) * Hh | 0, 0, Hh - 1) * W + clamp((x - G.minX) / (maxX - G.minX) * W | 0, 0, W - 1)) * 4;
      return px[i] > 49 || px[i + 2] > 49 ? 0 : px[i + 1] < 50 ? 1 : px[i + 1] > 74 && px[i + 1] < 106 ? 0.6 : 0;
    };
    // The game makes a green and a tee for a hole whose designer painted none, and nothing marks them on the pictures:
    // the grass keeps clear of a pin or tee that stands on native ground.
    const clearings = S.holes.flatMap(h => [...h.pins.map(p => [p, 18]), ...h.tees.map(t => [t, 7])]).filter(([p]) => native(p[0], p[1])).map(([p, r]) => [p[0], p[1], r]);
    const cleared = (x, zw) => clearings.some(([cx, cz, r]) => (cx - x) * (cx - x) + (cz - zw) * (cz - zw) < r * r);
    const p = [], u = [], n = [], ix = [];
    for (let j = 0; j < 3; j++) {
      const a = j * 1.0472, x = Math.cos(a) * 0.5, z = Math.sin(a) * 0.5, b = p.length / 3;
      p.push(-x, 0, -z, x, 0, z, x, 1, z, -x, 1, -z); u.push(0, 0, 1, 0, 1, 1, 0, 1); for (let i = 0; i < 4; i++) n.push(0, 1, 0); ix.push(b, b + 1, b + 2, b, b + 2, b + 3);
    }
    const geo = new THREE.InstancedBufferGeometry();
    geo.setAttribute('position', new THREE.Float32BufferAttribute(p, 3)); geo.setAttribute('uv', new THREE.Float32BufferAttribute(u, 2)); geo.setAttribute('normal', new THREE.Float32BufferAttribute(n, 3)); geo.setIndex(ix);
    const data = new THREE.InstancedInterleavedBuffer(new Float32Array(MAX * STRIDE), STRIDE);
    data.setUsage(THREE.DynamicDrawUsage);
    geo.setAttribute('gAt', new THREE.InterleavedBufferAttribute(data, 4, 0)); geo.setAttribute('gLook', new THREE.InterleavedBufferAttribute(data, 4, 4));
    geo.instanceCount = 0;
    const mat = new THREE.MeshLambertMaterial({ map: blades, alphaTest: 0.45, side: THREE.DoubleSide });
    mat.onBeforeCompile = shader => {
      // gAt: spot and turn. gLook: height, rank (0 stays longest), straw to green, lightness.
      shader.vertexShader = 'attribute vec4 gAt, gLook; varying vec3 gTint;\n' + shader.vertexShader.replace('#include <begin_vertex>', `
        float gGrow = clamp((pow(max(0.0, 1.0 - distance(cameraPosition, gAt.xyz) / ${REACH.toFixed(1)}), 0.6) * 1.12 - gLook.y) * 8.0, 0.0, 1.0) * gLook.x;
        vec3 transformed = vec3((position.x * cos(gAt.w) - position.z * sin(gAt.w)) * 1.5, position.y, (position.x * sin(gAt.w) + position.z * cos(gAt.w)) * 1.5) * gGrow + gAt.xyz;
        gTint = mix(vec3(0.80, 0.64, 0.27), vec3(0.50, 0.57, 0.17), gLook.z) * gLook.w;`);
      shader.fragmentShader = 'varying vec3 gTint;\n' + shader.fragmentShader
        .replace('#include <normal_fragment_begin>', 'vec3 normal = normalize(vNormal); vec3 nonPerturbedNormal = normal;')
        .replace('#include <map_fragment>', '#include <map_fragment>\n diffuseColor.rgb *= gTint * (0.55 + 0.6 * vMapUv.y);');
    };
    const mesh = new THREE.Mesh(geo, mat); mesh.frustumCulled = false; mesh.receiveShadow = true;

    const tiles = new Map();
    function tile(tx, tz) {
      const key = tx + ',' + tz, known = tiles.get(key);
      if (known) return known;
      const close = clearings.some(([cx, cz, r]) => Math.abs(cx - (tx + 0.5) * TILE) < r + TILE && Math.abs(cz - (tz + 0.5) * TILE) < r + TILE);
      const r = lookRandom((Math.imul(tx, 73856093) ^ Math.imul(tz, 19349663)) >>> 0), out = []; r(); r();
      for (let i = 0; i < PER; i++) {
        const x = (tx + r()) * TILE, zw = (tz + r()) * TILE, turn = r() * 6.283, a = r(), b = r(), d = r(), f = r();
        if (!inside(x, zw) || (close && cleared(x, zw))) continue;
        const tall = native(x, zw); if (!tall) continue;
        const y = ground(x, zw); if (S.sea != null && y < S.sea + 1.2) continue;
        const gx = (ground(x + 0.7, zw) - y) / 0.7, gz = (ground(x, zw + 0.7) - y) / 0.7; if (gx * gx + gz * gz > 0.4) continue;
        const patch = 0.5 + 0.5 * Math.sin(x * 0.21 + Math.sin(zw * 0.17) * 2) * Math.sin(zw * 0.19 + 1); if (f > 0.25 + 0.75 * patch) continue;
        out.push(x, y - 0.03, -zw, turn, (0.32 + 0.4 * a) * (0.65 + 0.5 * patch) * tall, i / PER, tall < 1 ? 0.6 + 0.4 * b : b, 0.7 + 0.6 * d);
      }
      const made = new Float32Array(out);
      if (tiles.size > 900) tiles.clear();
      tiles.set(key, made);
      return made;
    }
    const from = new THREE.Vector3(1e9, 0, 0), facing = new THREE.Vector3(), now = new THREE.Vector3();
    // Fills the mesh for an eye at `eye` looking at `look`; does nothing until the eye has moved or turned a little.
    mesh.userData.update = (eye, look) => {
      if (!mesh.visible) return;
      now.subVectors(look, eye).normalize();
      if (eye.distanceToSquared(from) < 2.25 && now.dot(facing) > 0.997) return;
      from.copy(eye); facing.copy(now);
      const up = inside(eye.x, -eye.z) ? eye.y - ground(eye.x, -eye.z) : 1e9;
      let count = 0;
      if (up < HIGH) {
        const flat = Math.hypot(now.x, now.z), dx = now.x / (flat || 1), dz = now.z / (flat || 1), R = Math.ceil(REACH / TILE), cx = Math.floor(eye.x / TILE), cz = Math.floor(-eye.z / TILE);
        const near = [];
        for (let tz = cz - R; tz <= cz + R; tz++) for (let tx = cx - R; tx <= cx + R; tx++) {
          const mx = (tx + 0.5) * TILE - eye.x, mz = -(tz + 0.5) * TILE - eye.z, d = Math.hypot(mx, mz), edge = Math.max(0, d - TILE * 0.75);
          if (edge > REACH || (d > 18 && flat > 0.5 && mx * dx + mz * dz < d * 0.5)) continue;
          // The share of a tile's tufts that can still show at its nearest edge; the shader thins the rest by the same curve.
          const share = Math.pow(Math.max(0, 1 - Math.hypot(edge, Math.max(0, up - 6)) / REACH), 0.6) * 1.12;
          if (share > 0) near.push([d, tx, tz, share]);
        }
        near.sort((a, b) => a[0] - b[0]);   // nearest first, so a full mesh runs out far off and not at your feet
        for (const [, tx, tz, share] of near) {
          const t = tile(tx, tz); let k = t.length;
          if (share < 1) { let lo = 0, hi = t.length / STRIDE; while (lo < hi) { const m = (lo + hi) >> 1; t[m * STRIDE + 5] < share ? lo = m + 1 : hi = m; } k = lo * STRIDE; }
          k = Math.min(k, (MAX - count) * STRIDE);
          data.array.set(k === t.length ? t : t.subarray(0, k), count * STRIDE); count += k / STRIDE;
        }
      }
      geo.instanceCount = count; data.needsUpdate = true;
    };
    mesh.userData.count = () => geo.instanceCount;
    mesh.userData.reset = () => from.set(1e9, 0, 0);
    return mesh;
  }
