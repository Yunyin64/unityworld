shader_type canvas_item;
render_mode unshaded;

uniform float progress : hint_range(0.0, 1.0);

// 卡面由六边形、文字和贴图共同构成，按屏幕位置让三者沿同一条边缘消散。
float grain(vec2 point) {
    return fract(sin(dot(floor(point), vec2(127.1, 311.7))) * 4375.5453);
}

void fragment() {
    float noise_value = grain(FRAGCOORD.xy / 5.0) * 0.65 + grain(FRAGCOORD.xy / 2.0) * 0.35;
    float edge = noise_value - mix(-0.16, 1.04, progress);
    COLOR.rgb = mix(vec3(0.70, 1.0, 0.83), COLOR.rgb, smoothstep(0.0, 0.15, edge));
    COLOR.a *= smoothstep(0.0, 0.04, edge);
}
