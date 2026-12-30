shader_type spatial;
render_mode cull_disabled, diffuse_toon, specular_disabled;

uniform float night;

void fragment() {
    // Blender exports linear vertex colours. The compatibility renderer lights in display space.
    vec3 dye = OUTPUT_IS_SRGB ? pow(max(COLOR.rgb, vec3(0.)), vec3(.454545)) : COLOR.rgb;
    float paper = step(.8, UV.x);
    float pointer = step(.67, UV.x) - paper;
    ALBEDO = dye * (1. - .58 * paper);
    ROUGHNESS = .91;
    // Keep the dark frame and arrow legible even when the halo and pool reach full strength.
    float lamp = .34 + night * 1.16;
    EMISSION = dye * mix(.065 + night * (.11 + .44 * pointer), lamp, paper);
}
