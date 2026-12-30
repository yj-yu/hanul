// Seamless grass for the field underneath a battle. Seeded hillocks, flattened swathes and
// folded blades are painted once in world pixels. The game adds trampling, ruts, cloud and snow.
import {
    createApp, setFrame, setStyle, layerStack, bakeScene, keyLight, rampFrom, valueNoise,
    buildPalette, registerPalette,
} from './engine/pixelcore.js';

const size = 256, seed = 421;
setFrame(size, size);
setStyle({ seed });
const stack = layerStack({ planes: 1, near: 0 });
const grass = rampFrom([0x1e363d, 0x325345, 0x527044, 0x80934c, 0xacac59, 0xdec974, 0xffde92], 32);
const loam = rampFrom([0x392e38, 0x65483c, 0x806048, 0xa88459, 0xd8bd85, 0xffdfa5], 15);
registerPalette('pasture', buildPalette({ ramps: [grass, loam] }));
const env = stack.apply({
    palette: 'pasture',
    ambient: { near: [.26, .33, .41], far: [.30, .32, .40] },
    ...keyLight({ azimuth: -36, elevation: 44, color: 0xfff2ce, intensity: 1.09 }),
    rim: { gain: 0 }, bloom: { halo: 0 }, lights: { dither: 0 },
});
const mix = (a, b, t) => a * (1 - t) + b * t;
function tiled(x, y, span, k) {
    const sx = x * x * (3 - 2*x), sy = y * y * (3 - 2*y);
    const n = (u,v) => valueNoise(u * span, v * span, k + seed);
    return mix(mix(n(x,y), n(x-1,y), sx), mix(n(x,y-1), n(x-1,y-1), sx), sy);
}

function paint({ layers: { surface: pb } }) {
    const turf = [0x344841,0x435942,0x506341,0x607947,0x77854b,0x8c934d,0x999d53];
    const relief = new Float32Array(size * size);
    const index = (x,y) => (y & 255) * size + (x & 255);
    const hill = (x,y) => relief[index(x,y)];
    let state = seed;
    function random(n) {
        state = (Math.imul(1664525, state) + 1013904223) >>> 0;
        return Math.floor(state / 4294967296 * n);
    }
    for (let y = 0; y < size; y++) for (let x = 0; x < size; x++) {
        const u = x / size, v = y / size;
        const a = tiled(u, v, 6, 4), b = tiled(u, v, 15, 7);
        const c = tiled(u, v, 37, 2), d = tiled(u, v, 105, 41);
        relief[index(x,y)] = .46*a + .28*b + .17*c + .09*d;
    }
    pb.brush({ z: .46, occ: 0, mat: null, ztest: false });
    for (let y = 0; y < size; y++) for (let x = 0; x < size; x++) {
        const nx = (hill(x-2,y) - hill(x+2,y)) * 3.52;
        const ny = (hill(x,y-2) - hill(x,y+2)) * 3.52;
        const length = Math.hypot(nx, ny, 1);
        pb.brush({ nx: Math.round(nx / length * 5) / 5, ny: Math.round(ny / length * 5) / 5 });
        const swathe = Math.floor((hill(x,y) - .47) * 8.8 + 3.5);
        pb.put(x, y, turf[Math.min(6, Math.max(0, swathe))]);
    }
    const mark = (x, y, c) => pb.put(x & 255, y & 255, c);
    // Clover, pebbles and trampled spots. Offsets wrap onto the opposite side of the page.
    for (let i = 0; i < 43; i++) {
        const x = random(size), y = random(size);
        for (let k = 0; k < 4 + random(7); k++) {
            const a = x + random(19), b = y + random(9), w = random(5) + 1;
            pb.brush({ nx: .33, ny: .19 });
            for (let j = 0; j < w; j++) mark(a+j, b, 0x634a35);
            pb.brush({ nx: -.23, ny: -.46 });
            mark(a, b-1, w === 2 ? 0xddad62 : 0x9b814a);
        }
    }
    for (let i = 0; i < 117; i++) {
        const u = random(size), v = random(size), count = 2 + random(8);
        const bent = random(3) - 1;
        for (let j = 0; j < count; j++) {
            const x = u + random(23), y = v + random(13);
            const h = 2 + random(4), bright = hill(x,y) + random(3)*.06 > .62;
            pb.brush({ nx: .2, ny: .51 });
            for (let a = 0; a < 4; a++) mark(x+a, y, 0x425344);
            for (let t = 0; t < 3; t++) {
                const height = h + (t === 1 ? 1 : -1 - random(2));
                const colour = bright ? (t === 0 ? 0xcebc62 : 0x92984a) : (t === 2 ? 0x526e3d : 0x84934c);
                pb.brush({ nx: (t-1)*.54, ny: -.23 });
                for (let a = 0; a < height; a++) {
                    mark(x + t + Math.round(a * (.27 * (t-1) + .21 * bent)), y - a - 1, colour);
                }
            }
            if (j < 2 && i % 11 === 0) {
                pb.brush({ nx: -.27, ny: -.47 });
                mark(x+1, y-h, 0xffeda3);
                mark(x+2, y-h, 0xfacd69);
            }
        }
    }
}

const scene = app => ({
    camera: { x: 0, y: 0 },
    enter() {
        app.renderer.setEnvironment(env);
        app.renderer.preloadPalette('pasture');
        app.setLayers(bakeScene({
            seed, view: [size,size], size: [size,size], layers: stack.layers,
            stages: [{ name: 'meadow', paint }],
        }).layers);
    },
    render() {},
});
const app = await createApp({
    width: size, height: size, seed, canvas: document.getElementById('view'),
    rendererOptions: { depth: stack.depth }, scenes: { main: scene }, initial: 'main',
});
app.start();
