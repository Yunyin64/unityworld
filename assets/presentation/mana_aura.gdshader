shader_type canvas_item;
render_mode unshaded, blend_mix;

uniform float aura_seed = 0.0;
uniform vec4 tint : source_color = vec4(0.75, 0.86, 1.0, 1.0);
uniform float scan_light : hint_range(0.0, 1.0) = 0.0;
uniform float playback_seconds = 0.0;

// 使用战斗时钟。每格的初相保留到该枚灵元被移除。
void fragment() {
    vec2 point = (UV - 0.5) * vec2(2.0, 2.3094);
    float phase = playback_seconds * 1.72 + fract(aura_seed * 0.0067) * 6.28318;
    float breath = sin(phase) * 0.5 + 0.5;
    float radius = length(point);
    float wind = sin(point.y * 6.0 + phase) * sin(5.0 * point.x - 0.73 * phase);
    float falloff = 1.0 - smoothstep(0.16, 0.89, radius - 0.05 * wind);
    float veil = falloff * (0.23 + 0.07 * breath + 0.22 * scan_light);
    float wake = 1.0 - smoothstep(0.0, 0.075, abs(radius - 0.64 - wind * 0.045));
    float shine = wake * (0.09 + scan_light * 0.33) * smoothstep(-0.7, 0.75, wind);
    COLOR *= vec4(mix(tint.rgb, vec3(1.0), scan_light * 0.22), tint.a * (veil + shine));
}
