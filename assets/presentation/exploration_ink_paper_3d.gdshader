shader_type canvas_item;
uniform sampler2D fibers : repeat_enable, filter_linear;
void fragment() {
    vec3 fiber = texture(fibers,UV*vec2(3.5,1.97)).rgb;
    COLOR = vec4(mix(vec3(.14,.18,.22),vec3(.79,.86,.84),fiber.r),.061+.04*(1.0-fiber.g));
}
