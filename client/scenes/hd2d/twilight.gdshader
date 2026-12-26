shader_type canvas_item;
uniform sampler2D frame : hint_screen_texture, filter_nearest;
uniform float age = 99.;
uniform bool dawn;
uniform vec2 impact;

void fragment() {
	vec3 col = texture(frame,SCREEN_UV).rgb;
	float lum = dot(col,vec3(.24,.61,.15));
	vec3 warm = mix(vec3(.055,.024,.12),vec3(.74,.215,.27),smoothstep(.04,.44,lum));
	warm = mix(warm,vec3(1.,.69,.32),smoothstep(.35,.68,lum));
	warm = mix(warm,vec3(1.,.99,.83),smoothstep(.66,.96,lum));
	float radius = age*320. - length(SCREEN_UV*vec2(640.,360.)-impact);
	float blend = smoothstep(-38.,38.,radius);
	float change = dawn ? blend : 1.-blend;
	// Keep warm lanterns and crimson leaves legible across both palettes.
	vec3 dusk = mix(col,warm,clamp(.62+col.b-col.r,0.,.96));
	COLOR = vec4(mix(col,dusk,change)+vec3(.6,.48,.25)*exp(-abs(radius)*.12),1.);
}
