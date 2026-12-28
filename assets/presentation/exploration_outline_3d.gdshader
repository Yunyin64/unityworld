shader_type spatial;
render_mode unshaded, fog_disabled, cull_disabled, depth_draw_never, depth_test_disabled;
uniform sampler2D outline_profiles : filter_nearest, repeat_disable;
uniform sampler2D scene_depth : hint_depth_texture, repeat_disable, filter_nearest;
uniform bool ink_mode = false;

void vertex() {
    POSITION = vec4(VERTEX.xy,1.0,1.0);
}
float view_z(vec2 p, mat4 projection_inverse) {
    float depth = texture(scene_depth,p).r;
    vec4 pos = projection_inverse * vec4(p*2.0-1.0,depth,1.0);
    return -pos.z/max(0.00001,pos.w);
}
void fragment(){
    vec2 step_uv = vec2(ink_mode ? 1.28 : 1.0)/VIEWPORT_SIZE;
    float label = texture(outline_profiles,SCREEN_UV).r;
    float z = view_z(SCREEN_UV,INV_PROJECTION_MATRIX);
    float edge = 0.0;
    for (int i=0;i<4;i++) {
        vec2 unit_dir = i==0 ? vec2(1,0) : i==1 ? vec2(0,1) : i==2 ? vec2(-1,0) : vec2(0,-1);
        vec2 p = SCREEN_UV+unit_dir*step_uv;
        float line = abs(texture(outline_profiles,p).r-label);
        // 透视远景的海面相邻像素也有很大的深度差，只保留跨轮廓的深度突变。
        float near_depth = view_z(SCREEN_UV-unit_dir*step_uv,INV_PROJECTION_MATRIX);
        float cliff = view_z(p,INV_PROJECTION_MATRIX)-z-abs(near_depth-z);
        float tolerance = PROJECTION_MATRIX[3][3] < .5 ? max(1.0,z*z*.008) : 1.0;
        edge = max(edge,max(smoothstep(.029,.083,line)*.72,smoothstep(.078,.23,cliff/tolerance)));
    }
    ALBEDO = ink_mode ? vec3(.017,.032,.045) : vec3(.010,.014,.026);
    float fade = PROJECTION_MATRIX[3][3] < .5 ? 1.0-smoothstep(13.0,38.0,z) : 1.0;
    ALPHA = edge*(ink_mode ? .64 : .42) * step(.032,label) * fade;
}
