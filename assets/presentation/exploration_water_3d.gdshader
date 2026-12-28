shader_type spatial;
render_mode cull_disabled, diffuse_burley;
uniform sampler2D ripples : repeat_enable, filter_linear_mipmap;
uniform bool ocean = false;
varying vec3 field;
void vertex() {
    field = (MODEL_MATRIX * vec4(VERTEX,1.0)).xyz;
    NORMAL = vec3(0.0,1.0,0.0);
}
void fragment() {
    vec2 p = field.xz;
    vec3 a = texture(ripples, p*0.32 + vec2(TIME*0.012, -TIME*0.013)).rgb;
    vec3 b = texture(ripples, p*0.17 + vec2(TIME*-0.009, TIME*0.021)).rgb;
    float depth = ocean ? 1.0 : max(0.0,UV.x);
    float glint = smoothstep(0.71,0.91,a.g*0.76 + b.b*0.24);
    float shore = 1.0-smoothstep(0.004,0.031,depth + (a.r-0.5)*0.018);
    vec3 water = mix(vec3(0.087,0.227,0.235),vec3(0.019,0.07,0.103),smoothstep(0.01,0.47,depth));
    water *= 0.78 + 0.28*a.r + 0.19*b.r;
    vec3 n = normalize(vec3((a.b-.5)*.29,1.0,(b.g-.5)*.077));
    NORMAL = normalize((VIEW_MATRIX*vec4(n,0.0)).xyz);
    float fresnel = pow(1.0-clamp(dot(NORMAL,VIEW),0.0,1.0),3.0);
    ALBEDO = mix(water,vec3(.31,.42,.46),fresnel*.58);
    EMISSION = vec3(.36,.46,.5)*(glint*.55+shore*(.41+.25*a.b)+fresnel*.28);
    ROUGHNESS = .31;
    SPECULAR = .44;
}
