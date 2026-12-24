shader_type canvas_item;
render_mode unshaded;
void fragment() {
    float r = length(UV - vec2(0.5));
    float pulse = 0.55 + 0.45 * sin(TIME * 2.0 - 25.0 * r);
    float fade = 1.0 - smoothstep(0.05, 0.44, r);
    COLOR *= vec4(0.48, 0.86, 0.76, fade * pulse * 0.58);
}
