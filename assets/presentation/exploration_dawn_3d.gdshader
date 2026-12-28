shader_type sky;
uniform sampler2D vapor : repeat_enable, filter_linear_mipmap;
void sky() {
    vec3 v = normalize(EYEDIR);
    vec2 uv = v.xz / (.21 + max(v.y,0.0));
    vec3 clouds = texture(vapor, uv * vec2(.22,.17)).rgb;
    vec3 pale = vec3(.49,.62,.66);
    vec3 blue = vec3(.087,.133,.202);
    float t = smoothstep(-.05,.51,v.y);
    vec3 air = mix(pale,blue,t);
    air = mix(air,vec3(.71,.76,.79),smoothstep(.29,.87,clouds.r)*.64);
    vec3 sun = normalize(vec3(.22,.089,-1.0));
    float proximity = max(dot(v,sun),0.0);
    float opening = smoothstep(.16,.65,.55*clouds.g+.45*clouds.r);
    vec3 beam = vec3(.85,.47,.17)*pow(proximity,24.0)*(.32 + .64*opening);
    beam += vec3(1.0,.73,.48)*pow(proximity,560.0)*opening;
    COLOR = air + beam;
}
