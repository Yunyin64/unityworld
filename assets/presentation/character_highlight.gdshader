shader_type canvas_item;

// 只沿修士的透明轮廓描光。保留父场景的淡入淡出与立绘自身颜色。
varying vec4 tint;
void vertex() {
    tint = COLOR;
}

void fragment() {
    vec4 body = texture(TEXTURE, UV);
    vec2 pixel = vec2(length(dFdx(UV)), length(dFdy(UV)));
    float pulse = 0.5 + 0.5 * sin(TIME * 2.4);
    float edge = 0.0;
    float glow = 0.0;
    for (int i = 0; i < 8; i++) {
        float angle = float(i) * 0.78539816;
        vec2 step_uv = vec2(cos(angle), sin(angle)) * pixel;
        edge = max(edge, texture(TEXTURE, UV + step_uv * 1.8).a);
        glow += texture(TEXTURE, UV + step_uv * (4.5 + pulse * 2.0)).a;
    }
    float halo = (1.0 - body.a) * min(1.0, edge * 0.88 + glow * (0.065 + pulse * 0.055));
    float alpha = body.a + halo;
    vec3 color = (body.rgb * body.a + vec3(1.0, 0.88, 0.47) * halo) / max(alpha, 0.0001);
    COLOR = vec4(color, alpha) * tint;
}
