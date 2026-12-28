shader_type spatial;
render_mode cull_disabled, diffuse_lambert_wrap;
uniform sampler2D branch : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
uniform bool outline_profile_capture = false;
instance uniform bool ink_mode = false;
void vertex() {
    vec3 p = (MODEL_MATRIX * vec4(VERTEX,1.0)).xyz;
    float wave = sin(TIME * 1.3 + dot(p.xz,vec2(1.05,.57))) + .42*sin(TIME * 2.31 - p.z * 2.2);
    float flex = (1.0 - UV.y) * min(VERTEX.y,0.7);
    VERTEX.xz += vec2(.027,.017)*wave*flex;
}
void fragment() {
    vec4 leaves = texture(branch, UV);
    if (leaves.a < .37) discard;
    vec3 tint = COLOR.rgb * (.36 + leaves.rgb*.87);
    if (ink_mode) {
        tint = mix(vec3(.024,.045,.056),vec3(.215,.291,.258),clamp(tint.g*2.15,0.0,1.0));
    }
    vec3 sky = normalize((VIEW_MATRIX * vec4(0.0,1.0,0.0,0.0)).xyz);
    NORMAL = normalize(mix(NORMAL,sky,.67));
    ALBEDO = outline_profile_capture ? vec3(0.0) : tint;
    EMISSION = outline_profile_capture ? vec3(.25,0.0,0.0) : tint * .17;
    ROUGHNESS = 1.0;
    SPECULAR = 0.0;
}
