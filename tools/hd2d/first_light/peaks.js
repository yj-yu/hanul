// A relief painting for the road to Heavenspire. This module runs in PixelCore 0.4.0.
// All measurements are at the game's logical resolution, including the camera overscan.
import {
    createApp, setFrame, setStyle, layerStack, bakeScene, keyLight, withUrlEnv, rampFrom,
    buildPalette, registerPalette, hexToLinear, valueNoise, shapePoly, formPlane, paintSurface,
} from './engine/pixelcore.js';

const W = 896, H = 224, seed = 107;
setFrame(W, H);
setStyle({ seed });
const stack = layerStack({
    planes: 3, near: 0,
    haze: { color: 0xffb28b, from: 0.045, to: 0.45, daylight: false },
});

// The gap below the sun continues the axis of the palace roof. Avoid tangents with the
// pagoda to its left, the centre of the logo and the right-hand column of controls.
const ranges = [
    { name: 'bg3', z: 0.92, stone: 0xcb879e, needles: 0xca8a9c, fault: 4, crest: [
        [0,24],[50,40],[91,17],[141,54],[179,29],[227,49],[292,30],[314,20],[326,23],[339,40],
        [357,54],[382,65],[399,54],[415,66],[427,57],[443,68],[462,80],[476,77],[488,86],
        [506,87],[527,94],[563,79],[572,76],[592,55],[604,60],[614,39],[642,74],[696,30],
        [725,42],[752,19],[787,32],[823,16],[864,36],[896,22],
    ] },
    { name: 'bg2', z: 0.80, stone: 0xac7c9b, needles: 0x9b738f, fault: 4, crest: [
        [0,41],[53,67],[106,33],[141,47],[163,43],[182,60],[202,51],[225,87],[259,44],[306,83],
        [320,63],[342,55],[357,76],[374,71],[390,99],[407,78],[417,78],[428,99],[444,91],
        [466,109],[495,99],[517,116],[548,105],[558,105],[565,93],[586,82],[597,93],[627,65],
        [638,61],[667,39],[685,57],[720,78],[762,46],[795,33],[818,72],[846,63],[871,39],[896,52],
    ] },
    { name: 'bg1', z: 0.68, stone: 0x766290, needles: 0x66537d, fault: 5, crest: [
        [0,54],[36,92],[68,86],[82,46],[92,45],[99,73],[119,67],[150,106],[185,82],[189,65],
        [198,63],[200,70],[211,61],[217,90],[231,81],[242,49],[250,40],[257,39],[260,58],[266,59],[270,82],
        [277,63],[285,66],[296,96],[311,87],[340,118],[351,102],[362,100],[373,114],[397,103],
        [415,113],[427,137],[485,129],[506,138],[542,110],[550,118],[578,95],[593,108],
        [609,78],[623,84],[642,68],[647,61],[654,62],[662,83],[675,83],[694,53],[697,32],[701,28],[710,30],[720,65],[728,70],
        [736,54],[758,80],[766,102],[803,73],[818,38],[827,34],[832,60],[846,61],[871,88],[896,79],
    ] },
    { name: 'surface', z: 0.46, stone: 0x475477, needles: 0x27445e, fault: 3, crest: [
        [0,90],[38,113],[64,97],[95,120],[141,98],[153,93],[180,125],[199,137],[227,111],[241,116],
        [249,130],[272,122],[285,101],[311,144],[327,135],[361,120],[420,154],[461,159],[516,148],
        [553,149],[591,136],[617,138],[640,130],[661,105],[684,96],[690,102],[708,106],[736,124],
        [782,98],[817,118],[845,92],[857,111],[876,109],[896,117],
    ] },
];

const ink = rampFrom([0x14233d, 0x293959, 0x494671, 0x80618c, 0xb57b99, 0xe7998d, 0xffc283, 0xffefb5], 54);
const jade = rampFrom([0x102134, 0x214055, 0x4d6278, 0xba8990, 0xe9b18c, 0xffda9c], 26);
const quartz = rampFrom([0x242443, 0x67445f, 0xba6c75, 0xfd9d68, 0xffcd79, 0xffedac], 36);
registerPalette('pass', buildPalette({ ramps: [ink, jade, quartz] }));
const env = withUrlEnv(stack.apply({
    palette: 'pass',
    sky: { top: hexToLinear(0x2c305f), bottom: hexToLinear(0xffb976),
        glow: { x: 524 / W, y: 66 / H, radius: .36, color: [1, .42, .12] } },
    ambient: { near: [.28, .34, .53], far: [.40, .35, .58] },
    ...keyLight({ azimuth: 28, elevation: 14, color: 0xffb96e, intensity: 1.03 }),
    rim: { plane: true, gain: .80 }, bloom: { halo: 0 }, lights: { dither: 0 },
}));

function noise(x, y, key) {
    return valueNoise(x, y, key + seed) * 2 - 1;
}

function skyline(range) {
    const ridge = [];
    let i = 1;
    for (let x = 0; x < W; x++) {
        while (range.crest[i][0] < x) i++;
        const [a, u] = range.crest[i - 1], [b, v] = range.crest[i];
        const chip = noise(x / 8, u, 3) + noise(x / 3.6, v, 5) * .64;
        ridge.push(Math.round(u + (v - u) * (x - a) / (b - a) + range.fault * chip * .67));
    }
    return ridge;
}

// A fault follows the brow down into the ravine. The long plates taper into
// small flakes at the shoulder. Both the talus and the lip have real normals.
function rock(pb, range, ridge, level) {
    const { z, stone } = range;
    const relief = new Float32Array(W * H);
    const at = (x, y) => relief[Math.min(H - 1, Math.max(0, y)) * W + Math.min(W - 1, Math.max(0, x))];
    for (let x = 0; x < W; x++) {
        const sweep = noise(x / 149, 8, level) * .32;
        for (let y = ridge[x]; y < H; y++) {
            const h = y - ridge[x];
            const joint = x + (y - 76) * sweep + Math.floor(noise(x / 44, y / 9, level) * 2);
            const mass = noise(joint / 32, y / 78, level);
            const ribs = Math.abs(noise(joint / 13, y / 47, 31));
            const flake = noise(joint / 3, Math.floor(y / 3) / 3, 45);
            const glancing = Math.min(h, 24) * .74 + Math.min(h, 5) * .48;
            relief[y * W + x] = glancing + (mass * 9 + ribs * 3.6 + flake * .6) * Math.min(1, h / 8);
        }
    }
    pb.brush({ z, occ: 0, emis: 0, mat: { gloss: .02 }, ztest: false });
    for (let x = 0; x < W; x++) {
        for (let y = ridge[x]; y < H; y++) {
            const h = y - ridge[x];
            const dx = (at(x - 2, y) - at(x + 2, y)) * [.074, .108, .17, .12][level];
            const dy = (at(x, y - 1) - at(x, y + 1)) * .22;
            const length = Math.hypot(1, dx, dy);
            pb.brush({ nx: Math.round(dx / length * 4) / 4, ny: Math.round(dy / length * 4) / 4 });
            pb.put(x, y, h < 1 && level < 1 ? 0xffd5b0 : stone);
        }
    }
}

function pine(pb, range, x, y, height, turn) {
    const h = Math.round(height);
    const k = turn * Math.ceil(h * .23);
    const crown = x + k;
    const z = range.z - .015;
    const wood = range.needles;
    pb.brush({ z, occ: 0, mat: null, nx: .4, ny: -.05, ztest: false });
    pb.line(x, y, crown, y - Math.ceil(h * .42), wood, h > 13 ? 2 : 1);
    pb.line(crown, y - Math.ceil(h * .42), crown - turn, y - h, wood);
    for (let i = 0; i < 4; i++) {
        const v = Math.round(y - h * (1 - i * .16));
        const skew = i % 2 ? -turn : turn;
        const width = Math.round(h * (.29 + .042 * i));
        const u = crown + Math.round(skew * i * h * .057);
        for (let j = -width; j <= width; j++) {
            const t = Math.abs(j) / width;
            const lip = Math.round(1 + Math.max(0, 1 - t) * h * .14 + noise((u + j) / 2.6, v, 41));
            pb.brush({ nx: j / width * .6, ny: -.72 });
            pb.rect(u + j, v - lip, 1, lip + 1, wood);
            pb.brush({ ny: .34 });
            pb.rect(u + j, v, 1, Math.round(1 + (1 - t) * h * .12), wood);
        }
    }
}

function monastery(pb, range, x, y, floors) {
    // Two small bell eaves and a needle cap above the mist.
    const z = range.z - .032;
    const roof = [0x423657, range.needles, range.stone];
    const clay = [0x7c4258, 0xb06464, 0xe2946a];
    function plate(points, ramp, pitch) {
        paintSurface(pb, shapePoly(points), formPlane({ pitch }), { ramp, body: 1, occ: 0 }, { z, ztest: false });
    }
    for (let i = 0; i < floors; i++) {
        const b = y - 5 * i, w = 9 - i;
        plate([x-w+4,b+1, x-w+4,b-4, x+w-4,b-4, x+w-4,b+1], clay, 0);
        plate([x-w,b-5, x-w+3,b-4, x-2,b-7, x+1,b-7, x+w-3,b-4, x+w,b-5, x+w-2,b-2, x-w+2,b-2], roof, 44);
    }
    pb.brush({ z, nx: .45, ny: -.12, mat: null, occ: 0, ztest: false });
    pb.line(x, y - floors * 5, x, y - floors * 5 - 6, range.needles);
}

function paint({ layers }) {
    ranges.forEach((range, i) => {
        const pb = layers[range.name], ridge = skyline(range);
        rock(pb, range, ridge, i);
        if (i < 1) return;
        for (let x = 3; x < W - 3; x += 3 + Math.floor(valueNoise(x, i, 4) * 4)) {
            const group = noise(x / 25, i, 1);
            if (group < (i === 3 ? -.65 : .14) || Math.abs(ridge[x + 2] - ridge[x - 2]) > 4) continue;
            const size = (i + 1) * (1.3 + 1.6 * valueNoise(x, 2, 21));
            pine(pb, range, x, ridge[x] + 1, size, group < 0 ? -1 : 1);
        }
        if (i === 2) {
            for (const [x, h, turn] of [[209, 12, -1], [243, 13, -1], [256, 8, 1], [286, 12, 1], [611, 9, -1], [656, 15, 1], [730, 13, -1]]) {
                pine(pb, range, x, ridge[x] + 2, h, turn);
            }
            monastery(pb, range, 321, ridge[321] + 2, 3);
        }
    });
}

const page = app => ({
    camera: { x: 0, y: 0 },
    enter() {
        const scene = bakeScene({
            seed, view: [W, H], size: [W, H], layers: stack.layers,
            stages: [{ name: 'divide', paint }],
        });
        app.renderer.setEnvironment(env);
        app.renderer.preloadPalette('pass');
        app.setLayers(scene.layers);
    },
    render() {},
});
const app = await createApp({
    width: W, height: H, seed, canvas: document.getElementById('view'),
    rendererOptions: { depth: stack.depth }, scenes: { main: page }, initial: 'main',
});
app.start();
