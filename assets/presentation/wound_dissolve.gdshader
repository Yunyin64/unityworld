shader_type canvas_item;
uniform float progress : hint_range(0.0,1.0) = 0.0;
void fragment() {
    float grain = fract(sin(dot(floor(UV*96.0),vec2(41.3,39.7)))*27283.7);
    float d = UV.y*.72 + grain*.22 + sin(UV.x*18.)*.03 - progress*1.22 + .1;
    COLOR.rgb = mix(COLOR.rgb,vec3(.68,1.,.89),1.0-smoothstep(.0,.065,d));
    COLOR.a *= smoothstep(.0,.025,d);
}
