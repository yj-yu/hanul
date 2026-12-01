# HD-2D roof materials

`client/assets/travel-vistas/roof-materials-2x2.jpg` is an original ImageGen atlas made for Hanul. Its four 256 px cells are curved glazed tiles, weathered cedar shingles, reed thatch, and limestone with worn plaster. The source art was composed without importing any reference game's assets. The integrated image is 512 × 512 px and split into four mipmapped textures at runtime. Each material applies its texture to the culture's existing roof colors and uses the same season lighting, snow and rain uniforms as before.

When regenerating this sheet, use a borderless 2 × 2 surface study under neutral, even lighting. Place charcoal glazed curved tiles at top left, weathered cedar at top right, muted straw and reed thatch at bottom left, and pale limestone and worn plaster at bottom right. Render in a hand-painted pixel-art material style at a consistent scale. A five-pixel inset per side of each source cell keeps the neighboring material out of the 256 px cropped texture. Keep the four materials in that order and keep the JPG next to its raw-file import metadata.

The three-dimensional material choices are independent from roof geometry. For example, a dome uses the mineral texture continuously, slate keeps staggered joints and fabric keeps the simple tinted surface. Two-dimensional town art continues through its existing asset path.
