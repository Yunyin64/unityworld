shader_type canvas_item;
render_mode unshaded;

void fragment() {
    // 镜头抬亮湿石时，背包、姓名和战报下方共用一层冷墨压住透景。
    float ink = 1.0 - smoothstep(0.055, 0.16, max(abs(UV.x - 0.5), abs(UV.y - 0.5)) - 0.25);
    COLOR.rgb = mix(COLOR.rgb, vec3(0.063, 0.075, 0.118), 0.24 * ink);
}
