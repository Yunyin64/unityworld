shader_type fog;
void fog() {
    vec3 p = WORLD_POSITION;
    float stream = sin(.91*p.x + .67*p.z + TIME*.073) + .4*sin(2.15*p.z + p.x*.41 - TIME*.13);
    float height = UVW.y+.069*stream;
    float layer = (1.0-smoothstep(.28,.73,height))*smoothstep(.0,.23,height);
    float soft_x = 1.0 - smoothstep(.47,.98,abs(UVW.x*2.0-1.0));
    float soft_z = 1.0 - smoothstep(.45,.97,abs(UVW.z*2.0-1.0));
    DENSITY = layer * soft_x * soft_z * (.109+.028*stream);
    ALBEDO = vec3(.69,.79,.83);
    EMISSION = vec3(.043,.057,.069)*layer;
}
