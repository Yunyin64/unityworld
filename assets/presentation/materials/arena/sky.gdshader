shader_type canvas_item;
render_mode unshaded;

uniform float cloud_offset = 0.0;
uniform float upper_cloud_offset = 0.0;
varying vec4 modulation;

void vertex() {
    modulation = COLOR;
}

void fragment() {
    // 两条云带交替漂移，轻微缩进采样避免画面边缘露缝。
    vec2 uv = UV;
    float lower = smoothstep(0.11, 0.38, uv.y);
    uv.x = mix(0.023, 0.977, uv.x) + mix(upper_cloud_offset, cloud_offset, lower);
    COLOR = texture(TEXTURE, uv) * modulation;
}
