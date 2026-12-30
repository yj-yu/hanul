shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled, fog_disabled;

// The UV strip distinguishes trunk, needles and flowering tips on one surface.
uniform float climate;
uniform vec2 weather; // seconds with camera motion enabled, dusk
varying vec3 world;
varying vec3 dye;
varying float sun;
varying float side;
varying vec3 branch;

void vertex() {
    // The title uses the windswept crown even in high country.
    if (UV.x > .37 && UV.x < .43) VERTEX = vec3(0.);
    vec3 origin = MODEL_MATRIX[3].xyz;
    world = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz;
    vec3 normal = normalize(mat3(MODEL_MATRIX) * NORMAL);
    vec3 key = normalize(vec3(.7, .88, -.48));
    sun = dot(normal, key);
    branch = VERTEX;
    side = normal.x;
    dye = pow(max(vec3(0.), COLOR.rgb), vec3(.454545));
    if (UV.x > .25 && UV.x < .65) {
        float wind = sin(weather.x * 1.4 + origin.x * .027 + world.z * .06);
        float sway = wind * .047 * smoothstep(2., 10., VERTEX.y);
        VERTEX.x += sway;
    }
}

float speck(vec2 p) {
    vec3 q = fract(p.xyx * vec3(.1031, .11369, .13787));
    q += dot(q, q.yzx + 19.19);
    return fract((q.x + q.y) * q.z);
}

void fragment() {
    float light = smoothstep(-.34, .9, sun);
    float ray = world.x + .63 * world.z - 26.;
    float crest = sin(.047 * ray + sin(ray * .022) * .95) + .39 * sin(.12 * ray);
    float clearing = smoothstep(-.34, .32, crest - .17 + world.y * .048);
    float near = smoothstep(118., 246., world.z);
    vec3 value = dye;
    if (UV.x > .25 && UV.x < .65) {
        value = mix(value, vec3(.78, .39, .19) * (.42 + .58 * light), max(0., climate) * .8);
        value = mix(value, vec3(.76,.81,.93), max(0., -climate) * (.18 + .72 * light));
    }
    float rim = step(.76, sun) * clearing;
    vec3 shaded = value * vec3(.59,.63,.89);
    vec3 lit = value * vec3(1.16,1.,.88) + vec3(.17,.086,.022) * rim;
    vec3 colour = mix(shaded, lit, (.44 + .56 * clearing) * light);
    if (UV.x > .25 && UV.x < .65) {
        // Broken clusters are anchored to each bough. Nothing crawls over the petals as the eye pans.
        vec2 uv = branch.xy + branch.z * vec2(.33, -.49);
        vec2 cluster = floor(uv * vec2(2.35, 3.10));
        float fleck = speck(cluster) * .67 + speck(floor(uv * vec2(5., 6.))) * .33;
        if (UV.x > .5 && climate >= 0.) {
            float crown = clamp(.5 * light + .33 * dye.r + .15 * side - .06 + .68 * (fleck - .43), .0, 1.);
            vec3 petals = mix(vec3(.35,.105,.266), vec3(.71,.205,.338), smoothstep(.0,.34,crown));
            petals = mix(petals, vec3(.995,.46,.52), smoothstep(.33,.56,crown));
            petals = mix(petals, vec3(1.,.79,.613), smoothstep(.61,.92,crown));
            colour = mix(colour, petals, .84);
        } else {
            colour *= 1.1 + step(.68, fleck) * .27;
            colour += vec3(.20, .153, .016) * step(.84, fleck) * light;
        }
    }
    colour *= 1. - near * .095;
    colour = mix(colour, vec3(.65,.45,.48), .32 * smoothstep(30.,120.,-world.z));
    vec3 night = value * vec3(.26,.38,.64) * (.68 + .44 * light) + vec3(.013,.036,.076);
    colour = mix(colour, night, weather.y);
    if (UV.x > .67 && UV.x < .71) {
        // Wildflowers and their frost caps, brighter where the sun reaches the clumps.
        vec3 bloom = climate < 0. ? vec3(.76,.9,1.) : value;
        colour = mix(bloom * (1.12 + .26 * light), night, weather.y);
    }
    if (UV.x > .8) {
        colour = mix(value, vec3(1., .59, .16) + .4 * value, weather.y);
        colour += vec3(.24, .10, .035);
    }
    ALBEDO = OUTPUT_IS_SRGB ? colour : pow(colour, vec3(2.2));
}
