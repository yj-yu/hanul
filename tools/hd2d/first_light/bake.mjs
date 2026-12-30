// Offline only. Use PixelCore's reference renderer so even headless art machines can rebuild the atlas.
import { copyFileSync, cpSync, mkdtempSync, mkdirSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const source = process.argv[2];
if (!source) throw new Error('Usage: node bake.mjs path/to/pixelcore/skills/pixelcore [output folder]');
const root = resolve(source);
const output = resolve(process.argv[3] ?? join(here, '../../../client/assets/hd2d/journey'));
const { openScene, previewFrame } = await import(pathToFileURL(join(root, 'scripts/preview.mjs')));
const { encodePNG } = await import(pathToFileURL(join(root, 'scripts/lib/png.mjs')));

const dir = mkdtempSync(join(tmpdir(), 'hanul-art-'));
try {
    cpSync(join(root, 'assets/engine'), join(dir, 'engine'), { recursive: true });
    await render('peaks.js', 'dawn_pass.png', ['bg3', 'bg2', 'bg1', 'surface']);
    await render('reeds.js', 'reed_rows.png', ['surface']);
    await render('meadow.js', 'meadow.png', ['surface']);
    await render('waybook.js', 'waybook.png', ['surface']);
} finally {
    rmSync(dir, { recursive: true, force: true });
}

async function render(input, file, names) {
    const page = join(dir, input);
    copyFileSync(join(here, input), page);
    const scene = await openScene(page, { t: 0 });
    try {
        const { W: width, H } = scene;
        const height = H * names.length;
        const data = new Uint8Array(width * height * 4);
        names.forEach((name, index) => {
            const layer = scene.layers.find(l => l.name === name);
            if (layer?.width !== width || layer.height !== H || layer.x || layer.y) {
                throw new Error('Unexpected layer bounds for ' + name);
            }
            const pass = previewFrame(scene, { layers: [name] });
            // Sky has no geometry. Use the depth buffer for coverage, including single-pixel eaves.
            const first = index * H * width * 4;
            for (let i = 0; i < pass.data.length; i += 4) {
                if (!layer.aux[i]) continue;
                data[first + i] = pass.data[i];
                data[first + i + 1] = pass.data[i + 1];
                data[first + i + 2] = pass.data[i + 2];
                data[first + i + 3] = 255;
            }
        });
        mkdirSync(output, { recursive: true });
        const path = join(output, file);
        writeFileSync(path, encodePNG({ width, height, data }));
        writeFileSync(path + '.import', '[remap]\n\nimporter="keep"\n');
        console.log('Wrote', path, width, height);
    } finally {
        await scene.stop();
    }
}
