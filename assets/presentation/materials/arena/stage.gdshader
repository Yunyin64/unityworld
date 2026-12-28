shader_type canvas_item;
render_mode unshaded;

void fragment() {
    // 固定石台和两翼松崖。中心雾口透出远山，脚下交锋带随镜头一起移动。
    float wing = min(UV.x, 1.0 - UV.x);
    float extent = mix(0.285, 0.196, smoothstep(0.22, 0.42, UV.y));
    float valley = smoothstep(extent, extent + 0.066, wing);
    float floor_mask = smoothstep(0.495, 0.624, UV.y);
    COLOR.a *= 1.0 - valley * (1.0 - floor_mask) * 0.96;
}
