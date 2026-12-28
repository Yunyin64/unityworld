shader_type canvas_item;
render_mode unshaded, blend_mix;

uniform float seed = 0.0;
uniform float progress : hint_range(0.0, 1.0) = 0.0;

float grain(vec2 p) {
    vec3 q = fract(vec3(p.xyx) * vec3(0.1031, 0.1030, 0.0973) + fract(seed * 0.0023));
    q += dot(q, q.yzx + 33.33);
    return fract((q.x + q.y) * q.z);
}

// 按图集像素分块，直接保留输入纹理的透明边。首帧完整，末帧消失。
void fragment() {
    vec2 texel = UV / TEXTURE_PIXEL_SIZE;
    float fleck = grain(floor(texel / 22.0)) * 0.68 + grain(floor(texel / 8.0)) * 0.32;
    float distance_to_edge = fleck - mix(-0.2, 1.2, progress);
    float left = smoothstep(-0.04, 0.04, distance_to_edge);
    float rim = 1.0 - smoothstep(0.01, 0.15, abs(distance_to_edge));
    COLOR.rgb = mix(COLOR.rgb, vec3(1.0, 0.956, 0.84), 0.73 * rim);
    COLOR.a *= left;
}
