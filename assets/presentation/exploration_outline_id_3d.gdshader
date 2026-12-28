shader_type spatial;
render_mode unshaded, cull_disabled, fog_disabled;
uniform bool from_terrain = false;
uniform int profile_id = 0;
void fragment() {
    float id = from_terrain && UV.x > .49 ? 1.0 : float(profile_id);
    ALBEDO = vec3(id*.125,0.0,0.0);
}
