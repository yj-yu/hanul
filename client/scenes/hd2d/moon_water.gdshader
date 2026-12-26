shader_type canvas_item;
uniform sampler2D scene : hint_screen_texture, filter_nearest, repeat_disable;
uniform float phase;
uniform float moon;
uniform vec2 impact;
uniform float age = 99.0;

float noise(vec2 p) {
	return fract(sin(dot(p,vec2(41.21,21.17))) * 4375.13);
}

void fragment(){
	vec2 p = floor(SCREEN_UV * vec2(640.,360.));
	float y = p.y - 198.;
	float d = y / 162.;
	float wave = sin(y*1.6 + phase*2. + p.x*.042) + sin(y*.76-phase*3. + p.x*.076);
	float n = noise(vec2(floor(p.x/9.+wave),p.y));
	vec2 offset = vec2(wave*2.,wave*3.+(n-.5)*9.) * (.22+d*1.7);
	vec3 ripple = vec3(0.);
	if (age >= 0. && age < 3.) {
		// Foreshorten rings on the lake, keeping their source in viewport pixels.
		vec2 delta = (p-impact)*vec2(1.,2.6);
		float radius = length(delta);
		float front = 92.*age - 10.*age*age;
		float lag = front-radius+wave*.8;
		float strength = (1.-smoothstep(.65,3.,age))*smoothstep(-5.,1.,lag)
			*(1.-smoothstep(4.,50.,lag));
		float crest = cos(lag*.44);
		offset += delta/max(radius,1.)*vec2(4.,7.)*strength*sin(lag*.44);
		vec3 tint = mix(vec3(.21,.97,1.),vec3(1.,.72,.27),smoothstep(7.,14.,lag));
		ripple = tint * strength * (.19 + .92*smoothstep(.77,.99,crest));
	}
	vec3 sky = texture(scene,(vec2(p.x,197.-y)+offset)/vec2(640.,360.)).rgb;
	vec3 col = mix(sky * vec3(.69,.86,.96), vec3(.016,.085,.17), .18+d*.62);
	float shine = exp(-abs(p.x-moon+wave*12.)/34.);
	col += vec3(.35,.88,1.) * (shine+.08) * smoothstep(1.,2.,wave+n) * .85;
	COLOR = vec4(col+ripple,1.);
}
