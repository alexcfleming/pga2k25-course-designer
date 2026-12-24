  // ---- the finish: a soft tone curve, contact shade, a faint glow, colour and corner shade over the drawn picture ----
  // (7.3) Put inside view3d.html's script. Looks only: heights, edges, plants and shots are the same with or without it. The greens book's greens keep their own colours, so they still match their key.
  const finish = (() => {
    const T = THREE, vs = 'varying vec2 u; void main() { u = uv; gl_Position = vec4(position.xy, 0.0, 1.0); }';
    const v = value => ({ value }), quad = new T.Mesh(new T.PlaneGeometry(2, 2)), room = new T.Scene(), eye = new T.OrthographicCamera(-1, 1, 1, -1, 0, 1);
    quad.frustumCulled = false; room.add(quad);
    const pass = (body, uniforms) => new T.ShaderMaterial({ vertexShader: vs, fragmentShader: 'varying vec2 u;\n' + body, uniforms, depthTest: false, depthWrite: false });
    const bright = pass(`uniform sampler2D t; uniform vec2 px;
      void main() { vec3 c = vec3(0.0); for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) { vec4 s = texture2D(t, u + vec2(i, j) * px * 1.5); c += min(s.rgb, vec3(4.0)) * s.a; }
        c /= 9.0; gl_FragColor = vec4(c * smoothstep(0.85, 1.4, max(c.r, max(c.g, c.b))), 1.0); }`, { t: v(null), px: v(new T.Vector2()) });
    const blur = pass(`uniform sampler2D t; uniform vec2 d;
      void main() { vec3 c = vec3(0.0); float w = 0.0; for (int i = -12; i <= 12; i++) { float k = exp(-float(i * i) / 60.0); c += texture2D(t, u + d * float(i)).rgb * k; w += k; } gl_FragColor = vec4(c / w, 1.0); }`, { t: v(null), d: v(new T.Vector2()) });
    // Contact shade: how much of the half-dome over each spot is filled by things close by, from the depth alone.
    const contact = pass(`uniform sampler2D z; uniform mat4 back, fore; uniform vec2 px;
      vec3 at(vec2 q) { vec4 c = back * vec4(q * 2.0 - 1.0, texture2D(z, q).x * 2.0 - 1.0, 1.0); return c.xyz / c.w; }
      void main() {
        if (texture2D(z, u).x >= 0.99999) { gl_FragColor = vec4(1.0); return; }
        vec3 p = at(u), a = at(u + vec2(px.x, 0.0)) - p, a2 = p - at(u - vec2(px.x, 0.0)), b = at(u + vec2(0.0, px.y)) - p, b2 = p - at(u - vec2(0.0, px.y));
        vec3 n = normalize(cross(abs(a.z) < abs(a2.z) ? a : a2, abs(b.z) < abs(b2.z) ? b : b2));
        float r = clamp(-p.z * 0.03, 1.5, 9.0), turn = fract(52.9829189 * fract(dot(gl_FragCoord.xy, vec2(0.06711056, 0.00583715)))), o = 0.0;
        vec3 t = normalize(abs(n.y) < 0.9 ? cross(n, vec3(0.0, 1.0, 0.0)) : cross(n, vec3(1.0, 0.0, 0.0))), s = cross(n, t);
        for (int i = 0; i < 16; i++) {
          float f = (float(i) + 0.5) / 16.0, th = float(i) * 2.39996 + turn * 6.2832, g = sqrt(1.0 - f * f);
          vec3 q = p + n * r * 0.03 + (t * cos(th) * g + s * sin(th) * g + n * f) * r * mix(0.15, 1.0, fract(float(i) * 0.618 + turn));
          vec4 c = fore * vec4(q, 1.0); float there = at(c.xy / c.w * 0.5 + 0.5).z;
          o += step(q.z + r * 0.04, there) * smoothstep(0.0, 1.0, r / max(abs(p.z - there), 0.001));
        }
        gl_FragColor = vec4(vec3(1.0 - o / 16.0 * (1.0 - smoothstep(250.0, 700.0, -p.z))), 1.0);   // too coarse to trust far off
      }`, { z: v(null), back: v(new T.Matrix4()), fore: v(new T.Matrix4()), px: v(new T.Vector2()) });
    const last = pass(`uniform sampler2D t, b, a, z; uniform vec2 px, lens;
      void main() {
        vec4 s = texture2D(t, u); vec3 c = s.rgb, plain = pow(max(c, 0.0), vec3(1.0 / 2.2)); float o = 0.0;
        for (int i = -2; i <= 1; i++) for (int j = -2; j <= 1; j++) o += texture2D(a, u + (vec2(i, j) + 0.5) * px * 2.0).r;
        c = c * mix(vec3(0.12, 0.14, 0.20), vec3(1.0), pow(o / 16.0, 1.25)) + texture2D(b, u).rgb * 0.35;
        float far = lens.x * lens.y / (lens.y - texture2D(z, u).x * (lens.y - lens.x));   // metres; the lift fades out with distance, so haze and sky stay as they are
        c *= mix(1.25, 1.0, smoothstep(300.0, 1200.0, far)); float m = max(c.r, max(c.g, c.b));
        if (m > 0.72) { float n = 1.0 - 0.0784 / (m - 0.44); c = mix(c * n / m, vec3(n), 1.0 - 1.0 / (0.15 * (m - n) + 1.0)); }
        c = pow(max(c, 0.0), vec3(1.0 / 2.2)); c = mix(vec3(dot(c, vec3(0.2126, 0.7152, 0.0722))), c, 1.08); c = (c - 0.5) * 1.05 + 0.5;
        c *= 1.0 - 0.16 * smoothstep(0.25, 0.95, length((u - 0.5) * 1.25));
        gl_FragColor = vec4(mix(plain, c, s.a), 1.0);
      }`, { t: v(null), b: v(null), a: v(null), z: v(null), px: v(new T.Vector2()), lens: v(new T.Vector2()) });
    let full, near, glowA, glowB;
    const run = (m, to) => { quad.material = m; renderer.setRenderTarget(to); renderer.render(room, eye); };
    function fit() {
      const z = renderer.getDrawingBufferSize(new T.Vector2());
      if (full && full.width === z.x && full.height === z.y) return z;
      for (const old of [full, near, glowA, glowB]) if (old) { if (old.depthTexture) old.depthTexture.dispose(); old.dispose(); }
      const half = { type: T.HalfFloatType };
      full = new T.WebGLRenderTarget(z.x, z.y, { ...half, samples: 4, depthTexture: new T.DepthTexture(z.x, z.y, T.UnsignedIntType) });
      near = new T.WebGLRenderTarget(Math.ceil(z.x / 2), Math.ceil(z.y / 2));
      glowA = new T.WebGLRenderTarget(Math.ceil(z.x / 4), Math.ceil(z.y / 4), half); glowB = glowA.clone();
      return z;
    }
    // Graphics that can't hold brighter-than-white pictures go without the finish.
    const able = renderer.extensions.has('EXT_color_buffer_float') || renderer.extensions.has('EXT_color_buffer_half_float');
    return { on: false, able, draw() {
      if (!this.on) return renderer.render(scene, camera);
      const z = fit(), px = new T.Vector2(1 / z.x, 1 / z.y);
      renderer.setRenderTarget(full); renderer.render(scene, camera);
      bright.uniforms.t.value = full.texture; bright.uniforms.px.value.copy(px); run(bright, glowA);
      for (const k of [1, 2]) {
        blur.uniforms.t.value = glowA.texture; blur.uniforms.d.value.set(4 * k / z.x, 0); run(blur, glowB);
        blur.uniforms.t.value = glowB.texture; blur.uniforms.d.value.set(0, 4 * k / z.y); run(blur, glowA);
      }
      const c = contact.uniforms; c.z.value = full.depthTexture; c.back.value.copy(camera.projectionMatrixInverse); c.fore.value.copy(camera.projectionMatrix); c.px.value.copy(px); run(contact, near);
      const l = last.uniforms; l.t.value = full.texture; l.b.value = glowA.texture; l.a.value = near.texture; l.z.value = full.depthTexture; l.lens.value.set(camera.near, camera.far); l.px.value.copy(px); run(last, null);
    } };
  })();
