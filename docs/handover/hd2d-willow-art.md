# HD-2D river willows

The original `client/assets/travel-vistas/willow-sprays-2x2.png` was generated for Hanul with ImageGen. Four hand-painted willow sprays sit on transparent 256 × 256 cells in a 512 × 512 sheet. The four colors are spring olive, silver green, deep moss and late-summer gold. No game assets were imported.

For a replacement atlas, generate one hanging willow spray per quadrant, each with visible thin stems, fine narrow leaves and transparent gaps. Crop toward the nontransparent silhouette, keep the cells in order, and leave five transparent pixels on each edge. The client extracts the cells into mipmapped textures and lays them over curved, wind-animated foliage meshes at several orientations. Trunks and boughs are modeled, and crown meshes provide a low-cost shadow.
