shader_type canvas_item;
render_mode unshaded;

// 640 × 360 logical pixels. The origin editor looks through a narrower window at the same pass.
uniform vec4 disc;   // sun x, y, radius, dusk
uniform vec2 travel; // camera yaw from the first bearing, seconds under camera motion settings
uniform float climate;
varying vec2 pixel;

void vertex() {
    pixel = VERTEX;
}

float hash(vec2 p) {
    vec3 q = fract(p.xyx * vec3(.1031, .11369, .13787));
    q += dot(q, q.yzx + 19.19);
    return fract((q.x + q.y) * q.z);
}

float gauze(vec2 p) {
    vec2 f = fract(p);
    vec2 i = floor(p);
    f = f * f * (3. - 2. * f);
    return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x),
               mix(hash(i + vec2(0, 1)), hash(i + vec2(1)), f.x), f.y);
}

vec3 sky_at(vec2 p, vec2 sun, vec2 moon, float dusk) {
    float h = p.y / disc.y;
    vec3 apex = mix(vec3(.082, .107, .251), vec3(.023, .038, .122), dusk);
    vec3 middle = mix(vec3(.58, .33, .48), vec3(.08, .146, .33), dusk);
    vec3 rim = mix(vec3(1., .651, .398), vec3(.26, .43, .61), dusk);
    vec3 sky = mix(apex, middle, smoothstep(-.11, .78, h));
    sky = mix(sky, rim, smoothstep(.38, 1.28, h));
    vec2 v = p - sun;
    float star = step(.998, hash(p)) * (1. - smoothstep(.2, .92, h));
    sky += vec3(1., .93, .74) * star * .52;
    float dawn = 1. - smoothstep(0., .70, dusk);
    float rising = smoothstep(.19, 1., dusk);
    float ds = length(v);
    float dm = distance(p, moon);
    sky += vec3(.34, .19, .063) * dawn * exp2(-ds * .014);
    sky += vec3(.047, .23, .36) * rising * exp2(-dm * .024);
    sky += vec3(.31, .195, .01) * dawn * exp2(-abs(ds - disc.z) * .055);
    sky = mix(sky, vec3(1., .963, .734), step(ds, disc.z) * dawn);
    sky = mix(sky, vec3(.875, .975, 1.), step(dm, 12.) * rising);
    return sky;
}

// Long cloud shelves with short broken ends. Whole-pixel drift only.
float vapour(vec2 p) {
    float low = gauze(p * vec2(.016, .092));
    float high = gauze(p * vec2(.047, .35));
    float f = low * .72 + high * .28;
    return step(.56, f) * .21 + step(.65, f) * .33 + step(.74, f) * .38;
}

// Three distant birds share a thermal. Snap each joint to a sky pixel so the wing tips
// travel one stair at a time even on a scaled or fractional window.
float wing(vec2 v, float phase, float span) {
    float t = abs(v.x) / span;
    float shoulder = -1. - round(.54 * cos(phase));
    float tip = round(-.51 * span * cos(phase - .57));
    float rise = t < .54 ? mix(0., shoulder, t / .54) : mix(shoulder, tip, (t - .54) / .46);
    return step(t, 1.) * step(abs(v.y - round(rise)), .1);
}

float flight(vec2 p, float time) {
    float run = mod(time * 8. + 41., 224.) - 105.;
    vec2 group = vec2(run, -20. + sin(run * .023) * 6.);
    vec2 v = floor(p) - floor(group);
    if (abs(v.x + 9.) > 17. || abs(v.y) > 10.) return 0.;
    float a = time * 3.7;
    float birds = wing(v, a, 5.);
    birds += wing(v + vec2(12., -5.), a + .86, 4.);
    birds += wing(v + vec2(20., 3.), a + 2.1, 3.);
    return birds * (1. - smoothstep(69., 101., abs(run)));
}

void fragment() {
    vec2 p = floor(pixel) + .5;
    float dusk = disc.w;
    vec2 sun = disc.xy + vec2(0., floor(61. * smoothstep(0., .7, dusk)));
    vec2 moon = vec2(466., 85. - floor(47. * smoothstep(.19, 1., dusk)));
    vec3 sky = sky_at(p, sun, moon, dusk);
    vec2 wind = vec2(floor(travel.y * 2.), 0.);
    float cloud = vapour(p * vec2(.89, 1.91) - wind);
    vec3 high = mix(vec3(.99, .61, .51), vec3(.30, .50, .73), dusk);
    vec3 colour = mix(sky, high + sky * .26, .44 * cloud);
    if (p.y < 99. && dusk < .6) {
        float flock = flight(p - disc.xy, travel.y);
        colour = mix(colour, vec3(.258,.143,.244), .85 * flock * (1. - smoothstep(.0,.6,dusk)));
    }
    vec2 beam = (p - mix(sun, moon, dusk)) * vec2(.65, 1.);
    float warm = exp2(-.016 * length(beam));
    float horizon = smoothstep(20., 138., p.y);
    vec3 mist = mix(vec3(.86, .57, .62), vec3(.20, .32, .52), dusk);
    mist += warm * mix(vec3(.35, .35, .18), vec3(.18, .30, .39), dusk);
    float veil = vapour(p * vec2(.78, 1.38) - floor(wind * .5) + vec2(133., 16.));
    for (int i = 0; i < 4; ++i) {
        float band = float(i);
        float u = p.x + 524. - disc.x - round(travel.x * (1.2 + .85 * band));
        // The last sliver can come into view during the journey's full-width reveal.
        u = 896. - abs(896. - u);
        vec4 rock = texture(TEXTURE, vec2(u, p.y + band * 224.) / 896.);
        vec3 tone = rock.rgb;
        tone *= vec3(1. + .12 * climate, 1., 1. - .13 * climate);
        vec3 night = tone * vec3(.16, .31, .57) + vec3(.015, .042, .094);
        tone = mix(tone, night, dusk);
        float settles = smoothstep(39. + 22. * band, 94. + 22. * band, p.y);
        float scatter = (settles * .66 + warm * .54 + .12 * veil) * (1. - .21 * band);
        tone = mix(tone, mist, clamp(scatter, 0., .93));
        colour = mix(colour, tone, rock.a);
    }
    colour = mix(colour, mist, horizon * veil * .34);
    COLOR = vec4(colour, 1.);
}
