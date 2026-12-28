shader_type canvas_item;
void fragment() {
    vec2 p = UV - vec2(.5);
    float r = length(p);
    float spin = atan(p.y,p.x)+TIME*.46+r*17.;
    float mist = pow(.5+.5*cos(spin*4.),3.)*.57;
    float line = 1.-smoothstep(.0,.016,abs(r-.31+.016*sin(spin*5.)));
    COLOR = vec4(mix(vec3(.29,.47,.86),vec3(.9,1.,.97),line), (1.-smoothstep(.25,.45,r))*mist+line*.78);
}
