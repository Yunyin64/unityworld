shader_type spatial;
render_mode unshaded, cull_disabled;
uniform int surface_kind = 0;
uniform vec4 paper : source_color;
uniform vec4 pigment : source_color;
uniform vec4 mineral : source_color;
uniform bool use_vertex_color = false;
uniform sampler2D cliff_brush : repeat_enable, filter_linear_mipmap, hint_default_white;
varying vec3 coord;
varying vec3 normal_w;

float fleck(vec2 cell) {
    vec3 p = fract(vec3(cell.xyx) * vec3(0.1191, 0.1031, 0.1379));
    p += dot(p, p.yzx + 19.19);
    return fract((p.x + p.y) * p.z);
}

float wash(vec2 point) {
    vec2 i = floor(point);
    vec2 t = smoothstep(vec2(0.0), vec2(1.0), fract(point));
    return mix(mix(fleck(i), fleck(i+vec2(1,0)), t.x),
               mix(fleck(i+vec2(0,1)), fleck(i+vec2(1,1)), t.x), t.y);
}

void vertex() {
    coord = (MODEL_MATRIX * vec4(VERTEX,1.0)).xyz;
    normal_w = normalize(MODEL_NORMAL_MATRIX*NORMAL);
}
void fragment() {
    if (surface_kind >= 3) {
        vec2 drift = vec2(.027, -.054) * TIME;
        vec2 p = coord.xz + drift;
        float current = wash(p*vec2(.39, .82) - drift*.64);
        vec2 ridge = vec2(1.65, 10.5) * (p + vec2(.24, .17) * current);
        float light = wash(ridge) * .71 + wash(ridge * 2.31 + drift) * .29;
        float coast = surface_kind == 3 ? 1.0-smoothstep(.002,.025,UV.x) : 0.0;
        float glint = smoothstep(.71,.94,light) * (1.0 - smoothstep(.45,1.1,fwidth(ridge.y)));
        float distance_fade = PROJECTION_MATRIX[3][3] < .5 ? smoothstep(14.0, 58.0, -VERTEX.z) : 0.0;
        vec3 lake = mix(pigment.rgb,mineral.rgb,.54 + current*.19);
        ALBEDO = mix(lake,paper.rgb,min(1.0,coast*.53 + glint*.34 + distance_fade));
    } else {
        vec3 n = normalize(normal_w);
        float light = .5 + .5 * dot(n,normalize(vec3(.76,.75,-.63)));
        float ink = .45*smoothstep(.12,.64,light)+.55*light;
        if (surface_kind == 2) {
            vec3 tint = use_vertex_color ? COLOR.rgb : mineral.rgb;
            ALBEDO = mix(pigment.rgb, (tint+mineral.rgb)*.5, .24+.76*ink);
        } else {
            vec2 st = vec2(dot(coord.xz,vec2(.88,.29)),coord.y*.71+coord.z*.37);
            vec3 brush = texture(cliff_brush,st).rgb;
            float value = ink * (.67 + .51*brush.r) + .093 * (brush.b-.5);
            vec3 diffuse = mix(pigment.rgb,mineral.rgb,smoothstep(.18,1.0,value));
            diffuse *= .82 +.18*brush.g;
            if (surface_kind==1) {
                ALBEDO = mix(diffuse,pigment.rgb,.26);
            } else {
                float snow = smoothstep(.46,.86,UV.y)*smoothstep(.45,.89,n.y);
                diffuse = mix(diffuse, COLOR.rgb, .25 + .32*UV2.x);
                ALBEDO = mix(diffuse,paper.rgb,snow*.78);
            }
        }
    }
}
