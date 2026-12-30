// Three staggered courses of bound reed. X repeats across the roof, Y runs down to the eaves.
// The straw is lit in PixelCore before the town adds its own pigment, snow and moving sun.
import {
    createApp, setFrame, setStyle, layerStack, bakeScene, keyLight, rampFrom, valueNoise,
    buildPalette, registerPalette,
} from './engine/pixelcore.js';

const W = 192, H = 96, seed = 408;
setFrame(W, H);
setStyle({ seed });
const stack = layerStack({ planes: 1, near: 0 });
const straw = rampFrom([0x231e35, 0x47364a, 0x78615b, 0xb2946b, 0xd1b37d, 0xefd39c, 0xffedbb], 22);
registerPalette('sheaves', buildPalette({ ramps: [straw] }));
const env = stack.apply({
    palette: 'sheaves',
    ambient: { near: [.41, .39, .40], far: [.41, .39, .40] },
    ...keyLight({ azimuth: -33, elevation: 48, color: 0xffedcf, intensity: .95 }),
    rim: { gain: 0 }, bloom: { halo: 0 }, lights: { dither: 0 },
});
const mod = (x, n) => (x % n + n) % n;
const grain = (x, y, k) => valueNoise(mod(x, W), y, seed + k);

function paint({ layers: { surface: pb } }) {
    pb.brush({ z: .46, occ: 0, mat: null, ztest: false });
    // Work back from the last course. Individual reeds break the edge over the next row.
    for (let row = 2; row >= 0; row--) {
        for (let x = 0; x < W; x++) {
            const u = mod(x + row * 7, W);
            const i = Math.floor(u / 16);
            const sheaf = grain(i, row, 1);
            const stem = grain(u, row, 4);
            const end = 32 + Math.floor(3 * stem + 2 * sheaf);
            for (let k = 0; k < end; k++) {
                const y = k + row * 32;
                if (y >= H) break;
                const chord = (u % 16 + .5) / 8 - 1;
                const split = Math.floor(grain(u, Math.floor(k / 8), 5) * 3);
                const spine = Math.min(1, Math.abs(chord) + (k < 4 ? .12 : 0));
                const h = stem * 2 + sheaf + split * .35 - spine * 1.85 + k / 26;
                const pigment = [0x77544d,0x9b734e,0xb59565,0xd8ae72,0xe8c680,0xffdf95];
                const c = Math.max(0, Math.min(5, Math.floor(h + 1.85)));
                const tip = k >= end - 2;
                const shadow = k < 5 && row !== 0;
                pb.brush({ nx: .55 * chord, ny: tip ? .79 : shadow ? .38 : -.23 });
                pb.put(x, y, tip ? 0x61443e : shadow ? 0x80583c : pigment[c]);
            }
        }
    }
    // Twisted binding and its shadow. The ridge knots line up with the hand-laid lashings.
    function cord(x, y, shade, ny) {
        if (y < 0 || y >= H) return;
        pb.brush({ nx: 0, ny });
        pb.put(mod(x, W), y, shade);
    }
    for (let x = 0; x < W; x++) {
        for (let row = 0; row < 3; row++) {
            const y = 10 + row * 32 + Math.round(Math.sin(x * Math.PI / 24 + row) * .8);
            cord(x, y + 3, 0x553538, .65);
            cord(x, y + 2, 0x785038, .33);
            cord(x, y + 1, x % 5 < 3 ? 0xd59451 : 0xa76537, -.1);
            cord(x, y, x % 5 < 3 ? 0xffcb76 : 0xd69d5c, -.69);
        }
    }
    for (let x = 0; x < W; x += 48) {
        for (let y = 0; y < H; y++) {
            const a = x + Math.round(Math.sin(y * .14 + x) * .85);
            cord(a + 2, y, 0x654434, .38);
            cord(a + 1, y, 0xb67b57, .12);
            cord(a, y, y % 4 < 2 ? 0xe2ad6d : 0xfdd28f, -.34);
            if (y % 32 >= 9 && y % 32 < 14) {
                for (let i = -2; i <= 3; i++) {
                    cord(a + i, y, (y + i) % 3 === 0 ? 0xffde84 : 0xc87838, -.5);
                }
            }
        }
    }
}

const scene = app => ({
    camera: { x: 0, y: 0 },
    enter() {
        app.renderer.setEnvironment(env);
        app.renderer.preloadPalette('sheaves');
        app.setLayers(bakeScene({
            seed, view: [W, H], size: [W, H], layers: stack.layers,
            stages: [{ name: 'bind', paint }],
        }).layers);
    },
    render() {},
});
const app = await createApp({
    width: W, height: H, seed, canvas: document.getElementById('view'),
    rendererOptions: { depth: stack.depth }, scenes: { main: scene }, initial: 'main',
});
app.start();
