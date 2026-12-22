shader_type canvas_item;
render_mode unshaded, blend_add;

uniform vec4 tint : source_color = vec4(1.0);
// 每枚灵元传入独立的稳定种子（0..65535）。同一枚跨帧沿用它。
uniform float aura_seed = 0.0;
// 只由观察器的播放时钟驱动，暂停时保持原值。
uniform float playback_seconds = 0.0;
uniform float scan_light = 0.0;

varying vec4 shifts;
varying vec4 motion;

float sample_seed(float n) {
    float p = fract(n * 0.1031);
    p *= p + 33.33;
    return fract(2.0 * p * p);
}

void vertex() {
    float s = mod(floor(aura_seed), 65536.0);
    shifts = TAU * vec4(sample_seed(s + 1.0), sample_seed(s + 47.0),
                        sample_seed(s + 113.0), sample_seed(s + 191.0));
    motion = vec4(3.0 + floor(4.0 * sample_seed(s + 13.0)),
                  1.0 + floor(3.0 * sample_seed(s + 59.0)),
                  mix(0.74, 1.07, sample_seed(s + 229.0)),
                  mix(0.80, 1.17, sample_seed(s + 401.0)));
}

float cloud(vec2 p, vec2 center, vec2 axes) {
    vec2 d = (p - center) / axes;
    return exp(-2.2 * dot(d, d));
}

void fragment() {
    float base = playback_seconds * (TAU / 16.0);
    float slow = motion.y * base + shifts.y;
    float breath = motion.x * base + shifts.x + 0.53 * sin(slow);
    float drift = (motion.y + 1.0) * base + shifts.z + 0.37 * cos(breath);

    vec2 local = (UV - 0.5) * 2.0;
    float angle = shifts.w + 0.15 * sin(slow);
    vec2 p = mat2(vec2(cos(angle), sin(angle)), vec2(-sin(angle), cos(angle))) * local;
    vec2 flow = vec2(cos(drift), sin(drift + 0.38 * sin(slow)));
    vec2 bend = 0.075 * vec2(sin(5.5 * p.y + slow), cos(5.2 * p.x - drift));
    float mist = 0.62 * cloud(p + bend, vec2(-0.16, -0.09) + 0.22 * motion.w * flow, vec2(0.54, 0.37));
    mist += 0.51 * cloud(p - bend, vec2(0.20, 0.13) - 0.19 * flow.yx, vec2(0.49, 0.39));
    float inner = cloud(p, vec2(0.0), vec2(0.51));
    // 尖顶六边格的斜边限制雾光，避免照到相邻的错行格。
    float edge = max(abs(local.x), abs(local.y) + 0.5 * abs(local.x));
    float rim = 1.0 - smoothstep(0.72, 1.0, edge);
    float light = (0.33 * inner + 0.93 * mist) * (0.81 + 0.19 * sin(breath));
    COLOR = vec4(mix(tint.rgb, vec3(0.54, 0.88, 1.0), 0.45 * scan_light),
                 light * rim * motion.z * (1.0 + 0.5 * scan_light));
}
