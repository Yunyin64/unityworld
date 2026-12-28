shader_type spatial;
render_mode cull_disabled, diffuse_burley, specular_schlick_ggx;
uniform sampler2D shale : repeat_enable, filter_linear_mipmap_anisotropic;
uniform bool horizon = false;
varying vec3 place;
varying vec3 normal_w;

void vertex() {
    place = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    normal_w = normalize(MODEL_NORMAL_MATRIX * NORMAL);
}

void fragment() {
    vec3 n = normalize(normal_w);
    float steep = 1.0 - smoothstep(0.47, 0.89, n.y);
    vec2 plane = place.xz + vec2(0.17, -0.33) * place.y;
    vec2 cliff = vec2(dot(place.xz, vec2(0.57,0.63)), place.y * 0.49);
    vec3 strata = texture(shale, mix(plane * 0.75, cliff, steep)).rgb;
    vec3 close = texture(shale, plane * 3.2).rgb;
    float fissure = min(strata.g, close.g + 0.17);
    float moss = smoothstep(0.41, 0.82, strata.b + 0.3 * close.r) * smoothstep(0.29, 0.85, n.y);
    vec3 rock = mix(vec3(0.047, 0.062, 0.084), vec3(0.205, 0.241, 0.255), strata.r);
    rock = mix(rock, vec3(0.108, 0.161, 0.074), 0.47 * moss);
    vec3 local = COLOR.rgb * (0.89 + 0.24 * close.b);
    float trail = horizon ? 0.0 : UV2.x;
    float snow = horizon ? 0.0 : smoothstep(0.31, 0.86, UV.y + strata.b * 0.22);
    vec3 terrain = mix(local, rock, clamp(steep * 0.93 + UV.x * 0.37 - trail, 0.0, 1.0));
    terrain = mix(terrain, vec3(0.69, 0.76, 0.8), snow * smoothstep(0.25, 0.77, n.y));
    terrain *= (0.80 + 0.22 * strata.r + 0.16 * close.r) * mix(0.73, 1.0, fissure);
    ALBEDO = horizon ? mix(COLOR.rgb, terrain, 0.48) : terrain;
    float wet = horizon ? 0.07 : smoothstep(-0.13, -0.021, UV2.y);
    ROUGHNESS = 0.76 - steep * 0.21 - wet * 0.26;
    SPECULAR = 0.21 + wet * 0.19;
    EMISSION = horizon ? vec3(0.066, 0.094, 0.110) : vec3(0.0);
}
