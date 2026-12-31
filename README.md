<p align="center"><img src="src/logo.png" width="128" alt="AnimSheet"></p>

<h1 align="center">AnimSheet</h1>
<p align="center">Sprite-sheet and animation packer for Windows — Unity, Godot, Unreal, Phaser, PixiJS, GameMaker, cocos2d-x, libGDX, Spine and 20+ more.<br>
Designed by <b>Nadhim Al.riyami</b></p>

<p align="center"><img src="docs/screenshot.png" alt="AnimSheet screenshot"></p>

Drop folders, images, GIFs or videos on the window, check the atlas and the animation preview, press **Publish**.
Press **?** (F1) in the app for the full feature guide.

## Features

**Packing**
- MaxRects (packed) or Grid layout, best-fit columns, Auto max size (smallest standard size), POT / any / multiple-of-4, force square
- Trim with pivot correction, extrude, padding, rotation (where the engine supports it), identical-sprite detection
- Multipack, one sheet per folder, per-folder options (sheet, pivot, size, scale, filter, FPS, loop)
- Per-sprite target size and Unity-style resize filters (Point, Bilinear, Mitchell, Lanczos)
- Chroma key with spill reduction, normal-map sheets for 2D lights

**Animation**
- Sub-folders become clips; frame holds, frame events, ping-pong
- Onion skin, pivot-aligned preview with guides, backdrop switcher
- GIF / MP4 / WebM import, GIF / WebM / MP4 preview export (ffmpeg)

**Slice Sheet** — the reverse: cut a sheet into frames by grid, cell size, auto-detect or Unity `.meta` / JSON; edit cuts by hand, rows as clips, naming patterns, batch slicing.

**Engines** — pick one and its best settings are applied:

| Popular | Generic and others |
|---|---|
| Unity (`.meta`, `.anim`, Animator Controller) | JSON (Hash), JSON (Array), XML (Sparrow / Starling) |
| Godot 4 (SpriteFrames `.tres`, AtlasTextures) | Solar2D, Cocos Creator, cocos2d (format 2), MonoGame |
| Unreal Engine Paper2D | HaxeFlixel, OpenFL, Starling, melonJS, LayaAir, PlayCanvas |
| Phaser 3 (atlas / multi-atlas + animations) | LÖVE (Lua), CSS (simple / retina), UIKit plist |
| PixiJS (animations, anchors, multipack) | CEGUI / OGRE, NoesisGUI XAML, AppGameKit, Mapbox |
| GameMaker (strip per clip), cocos2d-x / Axmol, libGDX, Spine | Sprite sheet only |

**Texture output** — PNG-32, PNG-8, PVR, PVR.gz, PVR.ccz, JPG, BMP, TGA, TIFF, WebP, KTX, DDS (uncompressed / BC1 / BC3); pixel formats RGBA8888 → ALPHA_INTENSITY with dithering; transparency handling (keep, clear, alpha bleeding, premultiply, discard).

## Blender bridge

`Blender/animsheet_bridge.py` is a Blender add-on (3.6+). It renders a character's actions from the scene camera in 1, 4 or 8 directions, with optional normal-map, mask and shadow passes, then packs and publishes them for Unity through AnimSheet (sheet, `.meta`, `.anim`, Animator Controller, colliders, normal maps). Install it from Edit → Preferences → Add-ons → Install; the panel is in the 3D View sidebar → AnimSheet.

## Command line

Other apps and scripts can drive AnimSheet without opening the window:

```bat
AnimSheet.exe --build project.animsheet
AnimSheet.exe --pack "D:\Art\Hero" --out "D:\Game\Assets\Sprites" --name Hero --engine unity
AnimSheet.exe --slice old_sheet.png --mode grid --cols 8 --rows 4 --rows-as-clips
AnimSheet.exe --help
```

Exit codes: `0` OK, `1` failed, `2` nothing to do. Add `--json` for one machine-readable result line.

## Build

Requires Windows 10/11 with .NET Framework 4.8 (built in). Nothing to install:

```bat
build.cmd
```

`build.cmd` uses the C# compiler that ships with Windows and writes `AnimSheet.exe`.

Optional tools, used when placed next to `AnimSheet.exe`: `ffmpeg.exe` (video / GIF / WebP), `pngquant.exe` and `zopflipng.exe` (smaller PNGs).

## Engine logos

The engine list uses built-in icon tiles. To show real logos, put square PNGs in the `Icons` folder next to the exe (file names in `Icons/README.txt`). Engine logos are trademarks of their owners and are not included in this repository.

## License

[MIT](LICENSE) © Nadhim Al.riyami
