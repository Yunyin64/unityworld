shader_type canvas_item;
void fragment() {
    vec2 step_uv = TEXTURE_PIXEL_SIZE * 3.5;
    float edge = 1.0 - min(texture(TEXTURE, UV + vec2(step_uv.x,0.0)).a, texture(TEXTURE, UV - vec2(0.0,step_uv.y)).a);
    COLOR.rgb += edge * vec3(0.39,0.29,0.18) * COLOR.a;
}
