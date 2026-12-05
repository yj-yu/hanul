# Hanul HD-2D asset pipeline

User direction: compact expressive fantasy sprites, Octopath-inspired spatial depth and lighting, modern UI, lightweight rendering. Reference techniques only; never import proprietary Octopath art.

## Candidate intake (not downloaded or approved)
| Source | Candidate | License to verify on downloaded archive |
|---|---|---|
| https://quaternius.com/packs/medievalvillage.html | Modular village | CC0 |
| https://quaternius.com/packs/ultimatenature.html | Trees, rocks, plants | CC0 |
| https://github.com/KayKit-Game-Assets/KayKit-Medieval-Hexagon-Pack-1.0 | Strategy terrain and structures | CC0 |
| https://kenney.nl/assets/nature-kit | Low-poly nature | CC0 |
| https://polyhaven.com/ | Material textures | CC0 |
| https://ambientcg.com/ | Material textures | CC0 |

Use only verified commercial redistribution and modification rights; prefer CC0. Free price does not imply these rights. Record source URL, author, version, download hash, original license text, modifications, destination and attribution in THIRD_PARTY.md or linked manifest. Quarantine uncertain or mixed-license assets. No paid services without approval. Do not bulk import entire libraries into the shipped game.

## Conversion contract
Keep raw downloads outside runtime assets. Normalize scale, orientation and ground-contact pivots; remove duplicate geometry; use modular glTF meshes, culture-specific roof and ornament variants, and atlas materials. Use consistent NW key light, cool shadows, warm highlights, selective outlines for sprites, clustered pixel texture details and nearest filtering. Keep characters on a 40px atlas contract initially with 4–4.5-head proportions. Retain gear anchors and distinguish peaceful walk from combat.

Blender Python/headless conversion should be reproducible: input hash, tool version, parameters, output hash. Use original procedural recoloring, material changes and silhouette variations; retain source lineage. Do not train on assets without appropriate training rights. Optional Blender MCP/ComfyUI only after local setup; no assumption of access.

## Pilot and release gate
One town and adjoining field in optional Godot 3D presentation; orthographic camera, Sprite3D, depth and contact shadows, simple modular terrain. Existing deterministic 2D simulation coordinates, collision and save contracts remain authoritative. Existing renderer remains fallback. Compare 1x and enlarged screenshots, moving sprites, occlusion, day/night, picking and transitions. Benchmark frame time, memory and draw calls on low/standard modes before scaling. No claim of imported assets, tested visuals or playable HD-2D until actual verification.

## Broadleaf canopy atlas

ImageGen produced the four original oak, hornbeam and birch sprays in `client/assets/travel-vistas/broadleaf-sprays-2x2.png`. Each quadrant was cropped to its opaque content, scaled into a 256×256 cell and padded for mipmaps. The project uses the resulting 512×512 PNG directly. No third-party images are in the atlas.

Godot places the sprays along modeled branches using a shared curved mesh. Packing the tiles into one MultiMesh material keeps a group of trees in a single draw call for the sprays. The existing crown meshes remain the source of canopy volume and shadows. For checks, use both a forest field and a tree by a town path. Orbit the camera and confirm that the cutouts stay attached to the branches and leave openings between leaf groups.

## Conifer canopy atlas

ImageGen produced the original cedar, pine and spruce branch sprays in `client/assets/travel-vistas/conifer-sprays-2x2.png`. The game texture is a 512×512 PNG. Conversion removed the magenta key, suppressed spill along the needle edges and resized the atlas with alpha. The source SHA-256 is `9d613ff9fcd64e7282d4c4dcb5384c87307186cd0f061b6e7383c71407e4b61f`. The runtime PNG SHA-256 is `8264b25df537006e06a3351b5692be87bf87aff66589826f9aaf86e5463c9e55`.

Conifers use modeled trunks and branch tiers, curved bough meshes, and a single batched draw for the needle atlas. The canopy shapes cast shadows. Check a forest visit at multiple camera angles for magenta fringe and gaps between branch tiers.

## Environment review

For the HD-2D look, use a 3D environment with readable pixel characters, the approach described by the developers of Octopath Traveler II and Wandering Sword. Compare lighting consistency, foreground silhouettes and the separation between the play area and the far scenery. Use the reference screenshots to review composition and materials. Use original Hanul models and textures in the game. [Octopath Traveler II developer interview](https://www.unrealengine.com/developer-interviews/octopath-traveler-ii-builds-a-bigger-bolder-world-in-its-stunning-hd-2d-style) · [Wandering Sword developer description](https://store.steampowered.com/app/1876890/Wandering_Sword/)

Check a town street, an interior and a route in the normal and expanded views. Rotate and zoom during play, click an object or doorway, and capture the result at the same seed and tick. Compare the ground at the camera's far edge for crawling patterns, check that near trees leave a readable route, and make sure tiles and plants have a believable scale beside a 40-pixel character.

## Weeping willow sprays

The river view and waterside town trees share four original ImageGen willow sprays in `client/assets/travel-vistas/willow-sprays-2x2.png`. Each quadrant was resized to 256×256 with transparency and the saturated matte fringe was cleared. The trunk, branching crown, and drooping strips have distinct 3D geometry so the foliage remains layered when the camera turns.

Source SHA-256 `f0af2552d439dfb19212d1c629939f645a4c43159547ef384e1987ba894081fe`. Runtime PNG SHA-256 `406a97b82bac08a684855eb2c583c12cd0458c1be6f9d781de642be8523eac9c`.

## Regional horizon paintings

Four original 2×2 ImageGen atlas crops add humid jungle, dusty desert, alpine ridges, and steppe horizons. Each 704×396 JPEG is sampled behind 3D geometry as a gently shifting distant matte. The travel arrival card reuses the jungle, desert and steppe views, along with the existing wooded and hillside art. Mountain passes retain their dedicated cliff panorama.

The source atlas SHA-256 is `415b931eabb3cae8ea6139f0cfd964a0cd792b59582500ffb223d2487ec7cc8e`. Each tile was inset by four pixels on each edge before bicubic resizing and JPEG encoding at quality 88. Runtime files live under `client/assets/travel-vistas/regional/`. The atlas is original artwork created for Hanul.

ImageGen created the original Windpass ridge painting for mountain fields and passes. The source PNG SHA-256 is `9d02cf8c070d22908df41598ccce8822909314f6b3c9477e01e3f6ea8b7c3676`. The shipped `regional/windpass-ridges.jpg` is a 1536 × 512 RGB image saved at JPEG quality 89. Its SHA-256 is `fc079fd08856f19529dcb682507be13bcfda100b8c838e3bc15f02b51b78bac4`. The panorama uses the existing lighting and depth mask.
The inland river, sea channel, farming basin and karst foothills use a second original ImageGen 2×2 contact sheet. The river and sea receive distinct horizon paintings in town and field views. The arrival cards reuse each location's painting. The source SHA-256 is `f4e5fdbb525a316131f9666e6daf7ad8ed06dcc4919ce73e3c35f18841a42d72`. Each quadrant was trimmed at top and bottom by five pixels and center-cropped to 16:9 before bicubic resize to 704×396 and JPEG encoding at quality 88. No third-party game imagery was used.

## Working mills

The two original mill models in `client/assets/town/outdoors/` were built with Blender 5.3.0 and have separate axle-centred rotor meshes. To rebuild both, run `blender --background --factory-startup --python tools/hd2d/blender/working_mills.py -- <output-directory>`. The script also saves editable Blender scenes in the output directory.

The runtime tide mill has SHA-256 `9c55e7edda249ce6e466771809a6bacecb5ccb537fb763fbba9777db727fb369`. The windmill has SHA-256 `959d27def089abf4349604572c4686565002bcb9bd7ddb11a96899457a7b6b2c`. The town renderer rotates the wheels using visual time, with no influence on campaign production.

## Open land textures

An original ImageGen 2×2 sheet adds slate scree, windblown sand, dry steppe stubble, and meadow soil. Mountains, dunes, and the steppe each use a distinct cell. Hills and farming basins share the meadow cell. Close field and town-outskirts views blend these details over their terrain's existing ground colors.

Build the runtime sheet with `tools/hd2d/terrain-material-atlas.ps1 -Source <source.png> -OutputPath client/assets/travel-vistas/terrain-open-land-2x2.jpg -Grid 2 -CellSize 256`. The default four-by-four mode still produces the original format. The source SHA-256 is `3f850d5e0582aae1716b8c83658c75c512990ec740d8a9d6c8799c43d1a286c8`. The runtime JPEG SHA-256 is `832c31b2d0ac32dd1f32bfa2cac67ef6eb4002b8f605daa99119155852844057`.

## River plants

The original ImageGen two-by-two sheet contains cattails, golden rushes, irises and low sedge. The 1254×1254 source was split into four equal quadrants and bicubically resampled into 240×250 patches inside 256×256 cells. Eight transparent pixels at each side and three at the top and bottom separate the runtime cells. The river field and shallow travel channel place the cutouts on paired bent 3D planes and reuse the existing foliage wind shader.

The source PNG SHA-256 is `0d240805e28d3790fe5eea5ee5e95e1bc38fff649c8ae4643c33c53b62abf1b3`. The runtime `client/assets/travel-vistas/river-plants-2x2.png` SHA-256 is `9b0a3a49955dbd5636de88e716a9a79682bcf553f66d574956ce5933dc28b754`. The kept PNG is original artwork for Hanul.

## Waterline and woodland ground atlas

An original ImageGen 2×2 sheet adds coastal shell shingle, submerged shorebed sand, wet river silt, and temperate forest duff. The coastal terrain blends shingle into its ground mesh and samples the submerged material near the waterline. Walkable river banks use the silt. Temperate forests mix in duff and retain their existing broader ground colors. The original art uses no third-party game imagery.

Build with `tools/hd2d/terrain-material-atlas.ps1 -Source <source.png> -OutputPath client/assets/travel-vistas/terrain-waterline-2x2.jpg -Grid 2 -CellSize 256`. The 1254×1254 source is converted into a 512×512 JPEG with feathered cell edges. Source SHA-256 is `8a019a0899790d5212b10781ffb8fecf7cba7cdc788b0b59d98831ba87a93856`. Runtime JPEG SHA-256 is `50497a51004b80a68ef6813131217dcd13d7c53ee0026fe2da716d0c285a4350`.

ImageGen prompt

> Use case: stylized-concept. Asset type: 2×2 albedo material atlas for a 3D hand-painted historical-fantasy RPG. Produce an exactly square image of four perfectly equal square swatches, straight division at the exact center. Fill the image edge to edge with textures, no grid lines, borders, letters or objects crossing quadrants. Orthographic surface textures on neutral overcast lighting, matte, detailed but readable as small repeatable ground tiles. Contemporary hand-painted videogame environment material with restrained earthy palette and medium-to-small clustered brush shapes. Northwest: gray-ochre coastal shingle, tiny clumps of muted shell fragments and many small varied rounded silvery-gray pebbles, tawny sand in the gaps. Northeast: compact submerged shorebed albedo, translucent-looking drift patterns in subdued slate beige sand and tiny scattered small shell dust, no drawn foam or highlights. Southwest: muted gray-olive wet river silt with softly eroded fine-grained layers and sparse narrow dark granules, no vegetation clumps. Southeast: temperate pine-forest duff with a muted umber earth base, tiny copper pine needles at different angles, scattered dark-brown crumbly litter and a few subdued deep olive moss flecks. Each tile must look naturally distributed with no big objects, vignettes, strong light direction, hard cast shadows or focal composition. Original environment textures only, for direct projection on ground mesh.

## Cave stone atlas

An original ImageGen 2×2 stone sheet supplies eroded limestone for inland caves, wet basalt for sea grottoes, mossy karst for sinkholes and calcite for the ceiling stone. The cave previews use the materials on real 3D surfaces with the existing light rigs. Third-party game imagery is absent from the atlas.

Build with `tools/hd2d/terrain-material-atlas.ps1 -Source <source.png> -OutputPath client/assets/travel-vistas/terrain-cave-stone-2x2.jpg -Grid 2 -CellSize 256`. The 1254×1254 source becomes a 512×512 JPEG with feathered cell borders. Source SHA-256 is `4ef1a509ae7cd923e162120092dbc4e4ab3005e1e47bb045f89cb06e53e8f76c`. Runtime SHA-256 is `130c660c7cb767b5e77a5fecec17bda0d57edfbb7624cc33f7d78f4f1aff36e7`.

ImageGen prompt

> Original 2×2 material atlas for the playable cave walls of an original hand-painted historical fantasy RPG. Make one square image, four precisely equal square image tiles, hard quadrants separated exactly at half width and height. No gutters, lines, text, numbers, framing, legends, objects extending across quadrants, characters, cave compositions or camera perspective. Each cell edge-to-edge orthographic seamless-looking stone albedo on soft neutral ambient light, no dramatic lighting. Art direction: natural geological structure painted in visible medium texture strokes that survive at 256 pixels, desaturated with fine variation, no photoreal fine grains or pictorial objects. Top left fluted gray-brown limestone with faint warm umber water streaks and broad eroded gritty ribs. Top right cool obsidian tidal basalt, deep muted turquoise/charcoal subtle horizontal abrasion, scattered pale shell mineral pinpricks, wet color but no baked reflections. Bottom left light cool umber-gray karst with irregular restrained olive moss islands in a sediment crevice, enough bare sculptural rock at every edge. Bottom right honey-gray subtle calcite banding with fibrous earthen drips, pale mineral layers without a bright specular highlight. Keep all tiles naturally heterogeneous, with no visible graphic grid in surfaces, no hemispherical blobs, no flat color fields. Original albedo art, opaque full image.

## Quay cargo mesh

An original Blender mesh gives freight sampans a slatted crate, an open woven basket and a bound cargo roll. The mesh has a single vertex-colored primitive that the game batches across qualifying boats. Its ground-contact anchor sits at the deck. The source and runtime model use no third-party artwork.

Build with `blender --background --python tools/hd2d/blender/quay_cargo.py -- --out client/assets/town/outdoors/quay-cargo.glb`. Two Blender 5.3 exports produced the same SHA-256 `1071e565aa81438b1a26c7fe021539ea574c224ede831de6037821db7e0ce6c5`.

## Fujigama trail lanterns

One original Blender mesh gives the named Lantern Road of Mount Fujigama three basalt lanterns with amber paper panes. It uses the landmark's existing position and discovery rules. Its only glTF primitive has painted vertex colors and an embedded 4×4 emissive strip for the paper. There are no light nodes or third-party assets.

Build with `blender --background --factory-startup --python tools/hd2d/blender/fujigama_trail_lanterns.py -- --out client/assets/town/outdoors/fujigama-trail-lanterns.glb`. Use `--blend <path>` after the double dash to save the editable source scene as well. Blender 5.3.0 (`02f0899d78e3`) produced byte-identical 736-triangle GLBs in two exports. Generator SHA-256 `0dcf13a0a9c64fee7ec3a2552b4d9888e85ccdad44a83daa1bac662002a2dbbb`. Runtime SHA-256 `d2e4eab78169c3adb74ca41f38ca6bd702b5e5bd9bede9f9933e1f69bf36077a`.

## Greatwood herbalist stand

The original Greatwood market stall combines a cedar counter with a drying rail, tied herb bunches and wrapped packets. The front of the stand faces the customer. Blender exports a single vertex-colored surface with 814 triangles. The flat market uses a 48×29 cell with the feet anchored on its lower edge.

Run `blender --background --python tools/hd2d/blender/greatwood_herb_counter.py -- <output directory>` and then `python tools/hd2d/blender/pack_greatwood_herb_counter.py <output directory>`. The Blender 5.3 GLB SHA-256 is `7ca9f5ddaf2b0107c530bd421ce4ec50bef8a70edfe6055534958625f543d306`. The packed PNG SHA-256 is `478368830418fb7299976ccc830ec7c498bf68769933a6a2bfb16bfac352beca`.

## Tide Court temple fixtures

The Tide Court's temple altar and carved stele use original Blender meshes with vertex color and no external textures. The altar has 790 triangles and a matching 34×22 pixel sprite. The stele has 226 triangles and a 17×25 pixel sprite. Each model uses one material. Both renderers place two existing fixture lights at the altar's paper lamp panes and reuse the room's existing interactions.

Rebuild with `blender --background --factory-startup --python tools/hd2d/blender/haein_tidal_shrine.py -- <output-directory>` and `python tools/hd2d/blender/pack_haein_tidal_shrine.py <output-directory>`.

| Runtime file | SHA-256 |
| --- | --- |
| `haein-tidal-shrine.glb` | `5fdbbda8468450ab078ca16baf6bfb5a58986a86ae0d74917f552276968a6d0a` |
| `haein-tidal-stele.glb` | `cdba0c3f4f0fd35e19389f4fc204bc600a5efa7871cd3f1e494fc1b4e06cf9d4` |
| `haein-tidal-shrine.png` | `f86d0056e92882929aa40d8702e24a93bbf71909c98f86821830c1be33e90600` |

## Limewashed Tide Court interiors

The room wall sheet supplies four 16×40 cells for flat and spatial interiors. Pale coral limewash and sparse mineral marks balance the celadon and paper lamp colors. The same tiles preserve the posts, windows and scroll placement in both modes.

Rebuild with `python tools/townpaint/culture.py --only haein_tidecourt --walls-only`. The 68×41 PNG SHA-256 is `23539beeecf70a80d26743011e340f6e7b8a9287e605de3ce3792052ea6d0661`.

## Zaigan Salt Mirror

An original Blender mesh gives the Salt Mirror shallow blue brine, broken salt ledges and the stakes and sledge used by the salt workers. The mesh becomes visible through the existing landmark discovery action. A lightweight shader moves the reflection on the brine and shades the dry parts in the same surface.

Build with `blender --background --factory-startup --python tools/hd2d/blender/zaigan_salt_mirror.py -- --out client/assets/town/outdoors/zaigan-salt-mirror.glb`. Add `--blend <path>` to save the editable scene. Two Blender 5.3.0 exports produced the same 551-triangle GLB, SHA-256 `0155fe49692fd7b20f64fc977fd9fd15dbef43e0e97098ef8a718b13e55acfa4`. The asset uses no third-party artwork.

## Painted ground and shoreline atlas

The four cells in `client/assets/travel-vistas/terrain-painted-verges-2x2.jpg` are foothill turf, weathered limestone, river gravel and coastal shingle. The untouched source was created with built-in ImageGen for HEAVENSPIRE. Its SHA-256 is `3bf893a61ff5bb2c959cf19af95e6cafdc3357f4776c6dd4a936a469ab02c76a`. Run `tools/hd2d/terrain-material-atlas.ps1 -Source <source.png> -OutputPath client/assets/travel-vistas/terrain-painted-verges-2x2.jpg -Grid 2 -CellSize 256` to crop, feather the edges and build the shipped atlas. The runtime JPEG hash is `e209d029df7362e8f3d7907a298e0cffed8809ae7dfae3f12fc43e4085601d99`.

The foothill and river cells feed the terrain and town-outskirts blend. The limestone cell supplies the regional rock mesh material. The coast cell textures the shallow strand along the waterline. Godot divides the atlas into independent mipmapped textures to avoid sampling colours from adjacent cells.

> Use case: stylized-concept. Make one original square 2×2 terrain albedo atlas for the 3D outdoor terrain of HEAVENSPIRE, an original Korean-inspired historical fantasy RPG with pixel characters. Precisely equal quadrants with hard divisions at 50% width and height, full-bleed textures, four independent seamless-looking tiles. Each cell is perpendicular top-down surface material, edge-to-edge, matte and evenly lit to be relit by the game engine. Hand-painted pixel-art clusters, medium-small details designed to read clearly at 256 pixels per cell, quiet broad value and microstructure with no prominent objects or aggressively repeating marks. Top left: compact gray-ochre foothill earth peppered with low sage and yellow-green meadow cover, a few tiny cream seeds and dark moss. Top right: exposed gray and olive limestone and schist, natural short bedding fractures and thin patches of dry warm buff sediment. Bottom left: grey-green riverbank soil with small flattened rounded gray and brown stones, damp taupe silt and subtle tiny pale flecks. Bottom right: pale slate-gray and sand-colored coastal shingle and worn chalk grains, faint sage moss and restrained small shell flecks. Maintain the same illustration language, hue control and scale across the four tiles while keeping each clearly distinct. No water surfaces, shadows, bright speculars, baked directional lighting, vignettes, borders, gridlines, lettering, actors, scenery objects, perspective, large boulders, logos or borrowed game artwork.

## Regional battlefield dry-stone banks

The original Blender dry-stone segment uses three uneven courses with separate stones, chipped faces and moss-colored vertex paint. It is placed on existing stone-bank cells with one instanced mesh per chunk. Linear gaps continue to mark the original crossings. There are no external assets in the segment.

Rebuild the single-surface GLB with Blender 5.3 using `blender --background --python tools/hd2d/blender/battlefield_stone_bank.py -- client/assets/hd2d/props/battlefield-stone-bank.glb`.

The native Windows Geonjeongju fixture rendered 24 cells on a 6,288-soldier field. The HD-2D and lightweight captures matched at tick 105 with hash `ee75b35066823635`.

## Regional tree bark atlas

The original ImageGen source contains river willow, upland conifer, broadleaf, and birch bark in reading order. Godot splits the runtime sheet into separate mipmapped textures shared by the outdoor and battlefield trees. The bark stays attached to the instanced trunks and branches as the camera orbits. Foliage geometry and the battlefield's cover cells are independent of these materials.

Build with `tools/hd2d/terrain-material-atlas.ps1 -Source <source.png> -OutputPath client/assets/travel-vistas/tree-bark-2x2.jpg -Grid 2 -CellSize 256`. The source PNG SHA-256 is `96a3e7761e8f21d67ff8e807ea5713e4a3efa7d68cae589b0778111b32cb0556`. The runtime JPEG SHA-256 is `c9a0777eae459c571a1acb4574bde80d7cdf83d85fccb14fdab8705ea40fdd24`. The atlas contains no third-party assets.

> Generate an ORIGINAL material atlas for an indie HD-2D Godot fantasy RPG, seamless tree bark albedo textures. 1024 by 1024 square atlas, exact 2 by 2 matrix with no gutters, no dividers, each 512px panel all-over seamless tileable bark pattern. Top-left river willow bark muted olive-gray and dusty umber with woven slim vertical furrows and sparse sage moss. Top-right upland red pine warm deep umber and soft burnt ochre, medium overlapping vertical plates. Bottom-left temperate old deciduous oak dark cocoa muted gray-brown with irregular vertical channels and restrained leafy olive tint in its valleys. Bottom-right light mountain birch creamy ash-gray with subtle slender black lenticels. Quiet painterly pixel clusters at medium frequency, textured believable wood material, historical temperate east Asian woodland atmosphere, hand painted 3D diorama materials. Direction straight up and down, orthogonal flat macro texture only. Moderate color and midtone contrast, flat neutral indirect light, absolutely no shadows, specular, directional lighting, labels, text, borders, objects, branches, perspective, frames or baked highlights. Fill each tile edge to edge. Creative original pattern.

## Relief cargo on the road

The bound grain sack is an original, single-surface Blender model with dyed cloth, a narrow cord and a wrinkled neck. The cart shows up to five grouped loads from the actual shipment. Relief wagons use a shorter canvas canopy so the load remains visible during travel. Crates represent other trade goods.

Rebuild the 164-triangle asset with `blender --background --python tools/hd2d/blender/bound_grain_sack.py -- client/assets/hd2d/props/bound-grain-sack.glb`. The cloth pigment comes from the GLB's vertex colors.

## Courtyard stone wells

`client/assets/hd2d/props/courtyard-stone-well.glb` is an original Blender mesh for the wells in battlefield hamlets. The four courses, coping stones, mortar and lichen share a single vertex-colour surface. Run `tools/hd2d/blender/courtyard_stone_well.py` in Blender to regenerate it. The 3D renderer draws the lowered water surface and wooden lifting gear separately, and retains a simple basin if it cannot load the mesh. The existing hamlet placement and tactical ground data are unchanged.

`client/assets/town/outdoors/ferry-pavilion.glb` is an original Blender model for the ferry road. Its layered thatch, timber braces and bench share one vertex-colour surface. Run `tools/hd2d/blender/ferry_pavilion.py` in Blender to regenerate it. The runtime places the footings to match the height of each corner on the river terrace.

## Ferry far bank panorama

ImageGen created the original ferry far bank painting for the river approach. The 2172 × 724 source PNG has SHA-256 `6741f27ef75fa7829e55cea0d2f985f97f796bdc646959f0866a33a8377ab672`. The game uses `client/assets/travel-vistas/regional/ferry-far-bank.jpg`, a 1536 × 512 JPEG saved at quality 89 with SHA-256 `84d023139f00e6731d85224584c158c927c309133afff634932cb4a1f75c3806`. The existing depth mask and time-of-day tint blend the painting with the navigable terrain and water.

> Use case: stylized-concept. Asset type: a new landscape matte painting for the distant parallax layer of the original game HEAVENSPIRE, above a playable 3D ferry approach. Ultra-wide 3:1 landscape composition, ideally 1536×512, full bleed. View from across a broad river toward wooded far banks of a fictional, preindustrial Korean-inspired valley. Distinct layered silhouettes of rounded hills and a few rugged pale outcrops, dense pine and willow groves and one tiny weathered watch pavilion nested among the far trees only. The highest slopes rise into the top third on the right; place mostly pale blue sky in the upper quarter, and let the layered, muted celadon, spruce and slate-blue hills occupy the middle. Water or low blue-green atmosphere occupies only the lower quarter, where everything dissolves into soft desaturated haze so it can be composited over real-time water. Soft clear late-morning light, subtle broken white clouds, rich and legible overall silhouettes, painterly gouache with restrained brush texture and perspective consistent across the image. The artwork must still read as a distant background when composited rather than a full scene with large foreground features. Equal palette and horizon height across left and right edges for camera panning. No nearby objects, characters, typography, logo, UI, border or text. Original landscape design independent of existing game screenshots and artwork.

## Winter woodland panorama

ImageGen created this original painting for snowy forest, hill and mountain horizons. The 2172 × 724 source PNG has SHA-256 `84ea972f06234d9a957298e012f589344d8853e06df03f748249578b3aad8a4d`. The game uses `client/assets/travel-vistas/regional/winter-woodland.jpg`, a Lanczos-resampled 1536 × 512 JPEG saved at quality 90 with SHA-256 `5cec386f476bff54196b3fc0507850fa9cd16d6fbfd6bb7b9b8104c2ff595862`. It shares the daytime tint and depth mask with each terrain's normal horizon. Mountain passes keep their Windpass composition.

> Create one original extra-wide environment matte painting for the distant winter horizon of a historical fantasy HD-2D role-playing game. A final panorama at 3:1, no frame, horizontal, twelve-percent pale muted gray-blue overcast sky across the upper border, distant rolling granite foothills under soft fresh snow, visible dark spruce and leafless birch canopy in natural irregular sheltered clusters, a few sparsely exposed ochre rock shoulders with large restrained hand-painted shapes, a translucent pale blue valley mist separating two or three separate ridge layers. Soft late-morning winter daylight with cool shadows and subtle warm bleached grass showing between trees. View seen from a low highland road across a valley, with the backs of ridges at middle third vertically, softened base into low contrast mist in the bottom third. Leave the very far left and right edges different but calm and quiet so the game can pan across the image. Foreground in runtime is separately modeled, so include only distant terrain. No foreground branch or tree, no characters, no animals, no buildings, no structures, no lakes, no water, no snowfall overlay, no roads, no text, no lettering, no frames, no vignette, no hard digital gradients, no lens effects. Original commercial game environment art; natural low-saturation contrast and a tight range of matte blue-grey greens, off-white snow, earth and stone. The finest brush texture should feel like a rich painted videogame matte and be recognizable when compressed to a thin horizon band. Crisp RGB opaque when seen up close, horizon detail should remain readable when cropped.

### Rainy river panorama

Built-in ImageGen created the original 2172 × 724 river panorama. Its SHA-256 is `b08dfe220be20b747c1e74a2ee6641868cc3fd8cf1570804e23147534442bd78`. The runtime [rainy river panorama](../../client/assets/travel-vistas/regional/rain-painted-river.jpg) is a 1536 × 512 Lanczos reduction saved as quality-93 JPEG with 4:4:4 chroma. Its SHA-256 is `80cc83345a308caa442da4802d0922798a30ed1e2a37e4f980faef9804ee6bd6`. River scenes blend it with the ordinary panorama as rain strengthens. It shares the original terrain depth mask, tint and camera parallax.

> Use case: stylized-concept. Create one original painted PIXEL ART background image for HEAVENSPIRE, a Korean-inspired historical fantasy role-playing game. This will be sampled as a 3:1 distant sky-and-terrain parallax strip in a game with pixel characters and freely rotating HD-2D diorama terrain. Very wide 3:1 panorama. Seen from low across a temperate river valley during a break in summer rain: right and left sides have offset overlapping mid-distance dark pine and poplar/river willow ledges, central gently meandering blue-green river leads inward between alluvial hills, several distant low wooded ridges merge into muted cool mist. Bottom edge is dark subdued riverbank or water, made of broad muted flat shapes to blend into the playable 3D land. Midground terrain occupies lower 50%, upper half contains spacious gray-cedar-blue cloud shapes with a subdued straw-coloured gap left of center and diffuse yellow-green lighting on two distant headlands. Design is hand-placed 24–32-bit pixel clusters within a limited palette: strong readable hand-shaped irregular silhouettes, grouped broken rectangular highlights, deliberate coarse stepped contours and subtle ordered dithering only in layering transitions. Use larger simplified silhouette/value shapes as in fine pixel art and leave space between tall landmarks, preserving natural atmospheric depth through hue changes. No glossy gradients, smooth airbrush, physical render, generic photorealism, black outlines, visible rain lines, frame, overlays, characters, buildings, typography, obvious repeating patterns, external IP. Entire frame landscape, edge to edge, no margin.

### Illustrated terrain tiles

Built-in ImageGen created four original materials in reading order for river meadow, river gravel, forest duff, and golden meadow. The source PNG has SHA-256 `de2c9fc3f9bef03b4edbf480fab7ea7361a893d9e3975a4fc2210d96e01d250a`. Run `tools/hd2d/terrain-material-atlas.ps1 -Source <source.png> -OutputPath client/assets/travel-vistas/terrain-illustrated-ground-2x2.jpg -Grid 2 -CellSize 128` to crop, resize and make each tile seamless. The runtime atlas SHA-256 is `23e77a5aa1f4ae00a00338a1c8728bc5e2373fa1097def66f7854f77b60f6e67`. Godot creates mipmaps separately for each material.

> Use case: stylized-concept. Asset type: four original terrain tiles in one square 2 × 2 raster game material atlas for a Korean-inspired fantasy pixel-art RPG. Exactly four square image quadrants in a perfect 2×2 full-bleed grid divided at 50% axes, with no drawn grid or gutter. Straight down directly perpendicular to the ground. Paint each tile with crisp hand-placed blocky pixel clusters, an intentionally restricted palette and irregular fine-grained shapes. They will be relit and tiled by a 3D game renderer. Each quadrant should look seamless when repeated and use a consistent matte midtone with irregular controlled patches. Top left: lush riparian grass with fern-sized soft clusters of warm yellow-olive and muted dark sap-green over subdued gray-green damp soil, hints of small ochre blades and flat pebbles. Top right: cooler riverbank cobbles and muddy gray-olive silt, compressed flattened rounded gravel, moss touches, no water. Bottom left: shoulder of a forest trail with rust-brown pine litter, tiny dry dull oak leaves, muted sage and gray dirt. Bottom right: sunny meadow with faded ochre blades and small broken patches of warmer gold grass, slightly darker root areas and tiny pale-grass highlights. On each tile the largest grass or leaf patches are 3–6% of tile width, enough to read at 128 to 256 pixels. Pixel art made of deliberate shapes, pictorial but orthographic. Distinct color character by tile, restrained contrast, no excessive noise. No photographic texture, 3D lighting, shadows, gradients, perspective, large stones, plants taller than groundcover, outlines around the tile, text, border, watermark, borrowed imagery.

### Clear river panorama

Built-in ImageGen made a clear-weather version of the rainy river painting with the same broad landforms and framing. The original 2172 × 724 PNG has SHA-256 `a702790758cbb85a6055ba476eb089fabf88ba020ddf94e3057b2e1eab2d3bb4`. The [runtime panorama](../../client/assets/travel-vistas/regional/river-painted-clear.jpg) is a 1536 × 512 Lanczos reduction saved as quality-93 JPEG with 4:4:4 chroma. Its SHA-256 is `746d6625fa98cf730c3b6e447d50240173789aa36ce10cdba6fa3e599d525150`. River weather blends the matched paintings while the camera uses the same fit and depth mask.

> Use case: lighting-weather. Asset type: original 3:1 pixel art parallax panorama for a Korean-inspired historical fantasy videogame. Image 1 is the edit target. Preserve the same river geometry and width, the distance and height of the central ridges, the tree and rock placements on either edge, the same 3:1 full panorama framing, limited-palette handcrafted pixel art and stepped cluster edges. Change the weather and illumination of this same landscape from overcast rain to a clear midmorning after rain has passed. Refine the sky into clear muted ceramic blue (not saturated cyan), a few wide airy cream stratocumulus painted by clusters with clear blue spaces in between, brighter gold-green shoulders to the banks and layered pale blue foothills. Add narrow sparkling pale celadon streaks on the water and warm clear green light on exposed meadow and treetops, while keeping clean darker lower edges for compositing with navigable terrain. Retain restrained color contrast and deliberate clusters. The shapes should be compatible with color crossfade to the supplied rainy painting. No sun disc, weather effects, glossy gradients, borders, characters, signs, UI, script or logos.

### Painted architecture surfaces

Built-in ImageGen created this original lime plaster, red lacquer, aged pine and limestone atlas. The source PNG has SHA-256 `39136c7c5f34e2024f0e220cf7fed1c05cbeb836bde1997cb5f6c0cb88628cef`. Run `tools/hd2d/terrain-material-atlas.ps1 -Source <source.png> -OutputPath client/assets/travel-vistas/architecture-painted-materials-2x2.jpg -Grid 2 -CellSize 256` to prepare the [runtime atlas](../../client/assets/travel-vistas/architecture-painted-materials-2x2.jpg), SHA-256 `1d567896acdf82854c05235b7863e144a29951360e899317a49cdb19803f9623`. The shader reads each albedo tile as relative pigment value so regional wall colours and built brick joints stay intact.

> Use case: stylized-concept. Make one original 2×2 seamless material atlas for an original Korean-inspired historical fantasy pixel art RPG called HEAVENSPIRE. Divide the square canvas precisely in quarters at 50% width and height, no gutter or grid line. Fill each whole tile with flat matte material viewed straight on at orthographic scale, to be used in a real-time Godot material. Top left: muted warm cream lime plaster with uneven shallow trowel marks, quiet small exposure of ochre clay and irregular brushwork, no large cracks. Top right: traditional red iron-oxide lacquer on pine, softly weathered dull cinnabar and earth red with faint coarse vertical wood grain and tiny pockets of unpainted brown, as a quiet repeatable albedo tile. Bottom left: unpainted aged pine timber, cool brown and honey grain with irregular narrow vertical directional strands and subtle dark splits, no boards or shape seams. Bottom right: worn limestone masonry albedo with softly mottled pale olive/taupe stone speckles and sparse moss, but no drawn brick outlines because brick shapes come from the 3D mesh. Use deliberate hand-placed 16-bit pixel-art clusters with clean limited hue steps, grown-up eye and muted historical materials. Value ranges restrained so details can show through the game's lighting and roof palette. No baking of shadows, specular, perspective, view of a building, windows, architecture parts, individual objects, sun, blur, photo artifacts, typography, frame, or third-party IP. Seamless repeatable broad low-contrast albedo material for all four quadrants.

### Coastal island panorama

Built-in ImageGen painted the granite headlands, pine canopies, layered islands, and reflected shallows for the coastal horizon. The original 1672 × 941 PNG has SHA-256 68b226ea6cbf743bcc73112ef763e7cd5732a8086e2a50ce5541dec701d00501. [The runtime painting](../../client/assets/travel-vistas/regional/shore-isles.jpg) uses the existing 704 × 396 texture allocation. Fit the source with Lanczos sampling and encode it as RGB JPEG at quality 91 with 4:4:4 chroma and optimized Huffman tables. Its SHA-256 is 3bc95342ebe9b327c2fc13fe2a364a622d561d474b53014f26315915594ce126.

The image shows an original clear-morning coast from a low hillside. Its asymmetric cliffs and quieter central water leave room for the 3D shore and figures in front. The existing camera depth, fog, and day-night grade blend the painting with the playable terrain.

### Amanagi street and market paving

Built-in ImageGen made the four albedo swatches for dressed granite, irregular market cobbles, packed alley gravel and coastal turf. The original 1254 × 1254 PNG has SHA-256 bed591b965153a325c57c3967681ecd433f5d312fba4e6b37f38ff6a7dabf47c. The lossless project master is [amanagi.webp](../../tools/townpaint/paving/src/amanagi.webp) with SHA-256 a56f94c1b89a30f81cba5a5419054e69ce87c833d5762ae0d0d268f3d414252e.

Run python tools/townpaint/paving.py --only amanagi --out client/assets/town/paving to produce the 512 × 128 game strip. The four cells are the street, square, lane and open ground in that order. The [runtime PNG](../../client/assets/town/paving/amanagi.png) has SHA-256 46a878305abda6eb6731ffbc4f6231afafd20f1e4225957e974b05cb0da3dcc8.

### Coastal field materials

ImageGen created four original pixel albedo tiles for the coastal fields. The cells contain packed sand with shell fragments, low maritime grass, worn gravel, and layered schist in reading order. The 1254 × 1254 source PNG has SHA-256 `aa2634855c7f1c75f8e9c7d49d3b778087ca6f150fc5d673eadef6c50db70d089`. Rebuild the [runtime atlas](../../client/assets/travel-vistas/terrain-painted-coast-2x2.jpg) with `tools/hd2d/terrain-material-atlas.ps1 -Source <source.png> -OutputPath client/assets/travel-vistas/terrain-painted-coast-2x2.jpg -Grid 2 -CellSize 128`. The 256 × 256 JPEG has SHA-256 `17dd017d170156db097239ff4595efc9ee99e8ce14cd98e1c7416e0845358bda`.

Slopes shelter taller patches of grass. Lower sand and existing routes remain visible between them. The field reuses its ground, detail, road, and rock texture slots with separately mipmapped 128 × 128 tiles.

### Coastal headland panorama

ImageGen painted one continuous panorama for the field camera to pan between wooded headlands and offshore islands. The 2172 × 724 original PNG has SHA-256 `fdb8e9e855966f1d9dd22bbf9404e71b2728a3a7232dfb875654667583b9944a`. Resize to 960 × 320 with Lanczos sampling and save as RGB JPEG at quality 90 with 4:4:4 chroma and optimized Huffman tables. The [runtime panorama](../../client/assets/travel-vistas/regional/coastal-headland-panorama.jpg) has SHA-256 `05426f8b2514a064db353b50f2a384cbafc1b1677efc1b5d163c69823fcfe437`.

The field camera selects a horizontal portion based on its angle toward the water. The existing depth pass keeps the panorama behind the playable ground and nearby water and skips the painting sample where the blend is fully transparent.

### Coastal grasses and wildflowers

ImageGen painted four original cutouts for coastal silver grass, seed plumes, daisies with sea thrift, and silver sage. The 1278 × 1230 source PNG has SHA-256 `0a422ef7dbed4d803be4676777a0a71e5b2ee7b15e32018e153afa69be64c751`. Split the original image into four equal quadrants. In each quadrant trim to pixels with alpha at least 140 plus six pixels of padding, discard alpha 3 and lower, and fit to at most 226 × 221 with Lanczos sampling. Place each cutout centered on a 256 × 256 cell with the base at row 253. The [runtime atlas](../../client/assets/travel-vistas/coastal-groundcover-2x2.png) has SHA-256 `62c17e9039a5ef51a319b7c68e29b9b9cc76847086f55fec121dc4a28eb189ff`.

The atlas uses the shared alpha-scissor foliage shader. Two short bent planes retain each clump's shape as the camera turns. The field batches the four variants together and keeps its existing terrain placement and fallback meshes.
