shader_type canvas_item;
render_mode unshaded;

uniform float panorama_offset = 0.0;
varying vec4 modulation;

void vertex() {
    modulation = COLOR;
}

void fragment() {
    // 一圈取两个屏宽。末段在薄雾中叠入开头的一小段画面，接缝两侧取样连续。
    float phase = fract(UV.x * 0.5 + panorama_offset);
    float x = 0.095 + 0.90 * phase;
    float overlap = smoothstep(0.905, 0.995, x);
    vec4 ridge = mix(texture(TEXTURE, vec2(x, UV.y)), texture(TEXTURE, vec2(x - 0.90, UV.y)), overlap);
    ridge.a *= smoothstep(0.02, 0.34, UV.y) * (1.0 - smoothstep(0.82, 1.0, UV.y));
    COLOR = ridge * modulation;
}
