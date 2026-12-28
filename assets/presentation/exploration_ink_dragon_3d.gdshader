shader_type spatial;
render_mode cull_disabled, diffuse_lambert_wrap;
uniform sampler2D fiber : repeat_enable, filter_linear_mipmap;
void fragment() {
    vec3 groove = texture(fiber,UV * vec2(1.2,1.6)).rgb;
    float rim = pow(1.0-clamp(dot(NORMAL,VIEW),0.0,1.0),3.0);
    float value = dot(COLOR.rgb,vec3(.25,.62,.13));
    vec3 pigment = mix(vec3(.014,.027,.05),vec3(.213,.306,.35),smoothstep(.035,.39,value));
    float edge = smoothstep(.34,.59,value) * smoothstep(.27,.66,groove.b);
    ALBEDO = mix(pigment,COLOR.rgb,edge)*(.76+.35*groove.r);
    EMISSION = COLOR.rgb*edge*.48 + rim * vec3(.04,.055,.072);
    ROUGHNESS = .61;
}
