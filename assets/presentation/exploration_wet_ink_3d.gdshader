shader_type spatial;
render_mode unshaded, fog_disabled, cull_disabled, depth_draw_never, depth_test_disabled;
uniform sampler2D fiber : filter_linear_mipmap, repeat_enable;
void vertex() {
    POSITION = vec4(VERTEX.xy,1.0,1.0);
}
void fragment() {
    vec2 p = SCREEN_UV-.5;
    float grain = texture(fiber,SCREEN_UV*vec2(2.0,1.15)).g;
    ALBEDO = vec3(.011,.022,.037);
    ALPHA = smoothstep(.11,.5,dot(p,p))*(.16+(1.0-grain)*.11);
}
