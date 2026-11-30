# Horizon Cloud Texture Sources

The volume textures in this folder are generated from the MIT-licensed
`adrianderstroff/realtime-clouds` reference implementation of the Horizon 2015
volumetric cloud presentation.

- Shape noise: 128x128x128, R is Perlin-Worley and GBA are Worley bands
- Detail noise: 32x32x32 RGB Worley noise
- Weather map: low coverage, high coverage, and cloud type in RGB
- Curl noise: 128x128 RGB turbulence texture
- Profile LUT: 256x1 default height curves for the three Horizon cloud types

Source repository:
https://github.com/adrianderstroff/realtime-clouds

Perlin-Worley source generator:
https://github.com/sebh/TileableVolumeNoise

Both original licenses are included in this folder.
