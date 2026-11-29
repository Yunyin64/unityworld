shader_type canvas_item;
render_mode unshaded;
uniform float progress : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
varying vec4 modulation;
void vertex() {
    modulation = COLOR;
}
float hash21(vec2 p) {
    return fract(sin(dot(p, vec2(127.1, 311.7))) * 4375.5453);
}
float grain(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash21(i), hash21(i + vec2(1.0, 0.0)), f.x),
               mix(hash21(i + vec2(0.0, 1.0)), hash21(i + vec2(1.0)), f.x), f.y);
}
void fragment() {
    float t = clamp(progress, 0.0, 1.0);
    vec2 offset = vec2(fract(seed * 0.137) * 39.0, fract(seed * 0.253) * 41.0);
    float curl = grain(UV * 3.7 + offset);
    float side = 2.0 * fract(seed * 0.193) - 1.0;
    vec2 drift = vec2(side * 0.085 + 0.16 * (curl - 0.5), -0.11 - 0.10 * curl);
    vec2 uv = UV - t * t * drift;
    vec4 icon = texture(TEXTURE, clamp(uv, vec2(0.0), vec2(1.0)));
    float patches = 0.67 * grain(uv * 6.5 + offset) + 0.33 * grain(uv * 17.0 - offset);
    float mask = smoothstep(t * 1.15 - 0.14, t * 1.15 + 0.01, patches);
    float rim = (1.0 - mask) * 0.38;
    COLOR = vec4(mix(icon.rgb, min(vec3(1.0), icon.rgb * 1.18 + 0.06), rim),
                 icon.a * mask * (1.0 - smoothstep(0.64, 1.0, t))) * modulation;
}
