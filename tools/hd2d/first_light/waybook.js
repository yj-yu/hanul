// Title furniture. A lacquered rail, gilded paper, a lowered lip and eleven ink cutouts.
// The controls, fonts, hover lift and language-dependent labels stay in Godot.
import {
    createApp, setFrame, setStyle, layerStack, bakeScene, keyLight, rampFrom, buildPalette, registerPalette,
} from './engine/pixelcore.js';

const W = 192, H = 96, seed = 809;
setFrame(W, H);
setStyle({ seed });
const stack = layerStack({ planes: 1, near: 0 });
const ink = {
    '#': 0x181224, u: 0x353044, b: 0x69332f, r: 0x942833, R: 0xd23c2e, o: 0xff7740,
    g: 0xb67232, G: 0xfeb337, y: 0xffdf88, w: 0xfff4c5, t: 0x21515b, j: 0x328984,
    J: 0x89d3ac, a: 0x4c6480, A: 0x93acc8, s: 0xc7dce2, S: 0xfffcf4,
};
const dusk = rampFrom([0x100f1d, 0x192032, 0x253342, 0x455165], 18);
const gilt = rampFrom([0x49303a, 0x78513c, 0xb47b43, 0xd7a560, 0xffce68, 0xffeba3, 0xfff6d9], 30);
registerPalette('lacquer', buildPalette({ colors: Object.values(ink), ramps: [dusk, gilt] }));
const env = stack.apply({
    palette: 'lacquer',
    ambient: { near: [.70,.74,.79], far: [.70,.74,.79] },
    ...keyLight({ azimuth: -48, elevation: 71, color: 0xfff3de, intensity: .40 }),
    rim: { gain: 0 }, bloom: { halo: 0 }, lights: { dither: 0 },
});

// Each mark fits twelve by twelve inside a one-pixel outline, including the hanging knot.
const marks = [
    [ // Continue. A sunrise behind a ferry.
        '.....G......','...GyyyG....','..GyywyyG...','..GyyyyyG...',
        '....#j......','....#wjj....','..j.#wwwj...','.jJ.#yyyjj..',
        '....#.......','bygGgGGGGygg','.bggggggggb.','..JttjtJtt..',
    ],
    [ // Set out. A route through the folded hills.
        '.......byy..','...yyb.ywgyb','yygwwyyyygwy','wyJyggwwgjwy',
        'yJtJggyJgjJy','yjjyggJJggRy','wywyygwwg#wy','yyrrygyrR#wy',
        'yRgyrr#wygyg','gggygggyyggg','bgbyyg..ggb.','...bb.......',
    ],
    [ // Maenaru. The knotted command tally.
        '....GGGG....','...gyyyyg...','....g##g....','..GyyyyyyG..',
        '.ggRRRRRRgg.','.ygRwwwwRgy.','.ygRwRRwRgy.','.ygRRwwRRgy.',
        '.ygRwRRwRgy.','.ggRRRRRRgg.','..gyyyyyyg..','....RGGR....',
    ],
    [ // Letters.
        '............','..gyyyyyyg..','.ywwwwwwwwy.','yyggwwwwggyy',
        'ywyyggggyywy','ywyyrRRryywy','ywwyRyoRywwy','ywygroorgywy',
        'yygggyygggyy','ggyyyyyyyygg','bbbbbbbbbbbb','............',
    ],
    [ // Load. A scroll with jade finials.
        '..J......J..','.tgyyyyyygt.','..gywwwwyg..','..gyttjjyg..',
        '..gywwwwyg..','..gytttJyg..','..gywwwwyg..','..gytJRRyg..',
        '..gywwRRyg..','..gyyyyyyg..','.jggGGGGggj.','..t......t..',
    ],
    [ // Skirmish. A short sabre with a vermilion cord.
        '..........sS','.........sSS','........sSSa','.......sSSa.',
        '......sSSa..','..G..sSSa...','..GGsSSa....','...GyAa.....',
        '...gGGG.....','..g#..GG....','.Go....G....','rR..........',
    ],
    [ // Great battle. Three banners.
        '.....y......','.....gyRRRR.','..y..gooRR..','..gyygRRRRR.',
        '..gGggRRRrr.','..gggg......','..gg.g..y...','..g..g..gJJJ',
        '..g..g..gjj.','..g..g..gjjJ','.gGggGggGg..','bgggggggggb.',
    ],
    [ // Annals. A gold crown on red silk.
        '.....G......','....Gyy.....','y....G....y.',
        'GG..GGG..GG.','GyGGyyGGGyG.','gGyggGggyyg.',
        '.ggGJjjgGg..','.gyyjJJyyg..','.gGgggggGg..',
        '.gRRRRRRRg..','..rRrrrRr...','..R.....R...',
    ],
    [ // World. A bound book.
        '............','.yyyy..yyyy.','ywwwwyywwwwy','wyggwywgggyw',
        'wwwwwygwwwww','wyggygywggww','wwwwwgywwwww','yggyygyyggwy',
        'yyyyygyyygyy','tgGGgggGGGgt','jjjjjtjjjjjj','.....R......',
    ],
    [ // Settings. A brass cog with a jade bearing.
        '.....yy.....','..G..yy..G..','.GyygGGgyyG.','..yGggggGy..',
        '..ggJJJJgg..','yGygJttJgyGy','yGGgJttJgGGy','..ggJJJJgg..',
        '..GGggggGG..','.gGGgGGgGGg.','..g..GG..g..','.....gg.....',
    ],
    [ // Exit. The gate beyond the last courtyard.
        '....GyyG....','...gJjjJg...','gjJJjjjjJJjg','.ggyyyyyygg.',
        '..grRRRRrg..','..goR##Rog..','..gr#..#rg..','..gr#..#rg..',
        '..gr#..#rg..','..gg#..#gg..','.aAAsAAAsAa.','aAAsSSSSsAAa',
    ],
];

function paint({ layers: { surface: pb } }) {
    pb.brush({ z: .48, occ: 0, mat: null, ztest: false });
    for (let state = 0; state < 3; state++) {
        const y0 = 1 + state * 24;
        const put = (x, y, colour) => pb.put(x + 1, y + y0, colour);
        const active = state !== 0;
        const low = state === 2 ? 4 : 0;
        for (let y = 0; y < 22; y++) {
            for (let x = 0; x < 150; x++) {
                const i = Math.min(x, 149-x), j = Math.min(y, 21-y);
                if (i+j < 4) continue;
                const n = ((x*431+y*173+x*y*13) % 53);
                const corner = i+j === 4;
                let c = active ? gilt[24 - Math.floor(y/6) - low] : dusk[8 - Math.floor(y/5)];
                if (n < 8 && active && (x > 104 || x < 24)) c = gilt[22-low];
                if (j === 0 || i === 0 || corner) c = 0x150f20;
                else if (j === 1 || i === 1 || i+j === 5) {
                    c = active ? gilt[y < 12 ? 29 : 12] : i < 16 ? gilt[y < 12 ? 14 : 9] : dusk[y < 12 ? 17 : 11];
                } else if (y === 19) c = active ? gilt[16 - low] : dusk[1];
                else if (x === 22 && j > 4) c = active ? gilt[17-low] : dusk[15];
                else if (x === 23 && j > 4) c = active ? gilt[27-low] : dusk[2];
                put(x, y, c);
            }
        }
        // Two low ridges run under the enamel at the far end, clear of both translations.
        for (let x = 105; x < 147; x++) {
            const rise = Math.max(0, 5 - Math.abs(x-118), 9 - Math.ceil(Math.abs(x-130)*.7), 6 - Math.abs(x-145));
            for (let y = 19 - rise; y < 19; y++) {
                put(x,y,active ? gilt[(y === 19-rise ? 20 : 19) - low] : dusk[y === 19-rise ? 10 : 7]);
            }
        }
        for (let y = -4; y <= 4; y++) for (let x = -4; x <= 4; x++) {
            let d = Math.abs(x) + Math.abs(y);
            if (d === 4 || d <= 1) put(138+x,10+y,active ? ink.r : gilt[d === 4 ? 10 : 17]);
            if (d === 3) put(138+x,10+y,active ? ink.y : dusk[5]);
        }
        for (let k = 0; k <= 1; k++) for (let n = 0; n <= 1; n++) {
            const dot = (x,y,c) => put(k ? 149-x : x, n ? 21-y : y,c);
            dot(4, 2, active ? ink.g : ink.G);
            dot(3, 3, active ? ink.b : ink.g);
            dot(2, 4, active ? ink.g : ink.G);
            dot(5, 3, active ? ink.g : gilt[10]);
            dot(3, 5, active ? ink.g : gilt[10]);
        }
    }
    marks.forEach((glyph, index) => {
        const pixel = (x,y) => ink[glyph[y]?.[x]];
        if (glyph.some(row => row.length !== 12)) throw Error('Bad width at mark ' + index);
        for (let y = -1; y < 13; y++) for (let x = -1; x < 13; x++) {
            let value = pixel(x,y);
            if (!value && (pixel(x-1,y) || pixel(x+1,y) || pixel(x,y-1) || pixel(x,y+1))) value = ink['#'];
            if (value) pb.put(index * 16 + 2 + x, 75 + y, value);
        }
    });
}

const scene = app => ({
    camera: { x: 0, y: 0 },
    enter() {
        app.renderer.setEnvironment(env);
        app.renderer.preloadPalette('lacquer');
        app.setLayers(bakeScene({
            seed, view: [W,H], size: [W,H], layers: stack.layers, stages: [{ name: 'ink', paint }],
        }).layers);
    },
    render() {},
});
const app = await createApp({
    width: W, height: H, seed, canvas: document.getElementById('view'),
    rendererOptions: { depth: stack.depth }, scenes: { main: scene }, initial: 'main',
});
app.start();
