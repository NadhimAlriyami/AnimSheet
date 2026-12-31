// AnimSheet - Designed by Nadhim Al.riyami
// The "?" help window: every feature, grouped by area.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace AnimSheet
{
    static class Help
    {
        static readonly string[][] Topics =
        {
            new[] { "Getting started",
                "Drop folders, images, GIFs or videos anywhere on the window — or use Import Folder, Add Images and Import Video / GIF.",
                "Every dropped folder becomes a clip named after the folder; each sub-folder inside it (Idle/, Run/, Attack/ …) becomes its own clip. Loose images named run_01, run_02 … group by name.",
                "Source folders are watched: save a frame in your paint app and the sheet repacks by itself.",
                "Press Publish (Ctrl+P). The first time you choose an output folder — normally inside your Unity project's Assets folder.",
                "Save the project (Ctrl+S) as a .animsheet file and open it again with File → Open or by double-clicking it. Starting AnimSheet on its own always opens a clean, empty project." },
            new[] { "Clips & Sprites (left)",
                "Sprites are grouped by clip with frame count, FPS and a looping badge. Click the clip header to fold it.",
                "Each row shows the frame, its size, and a pin when it carries an animation event.",
                "Search by name or clip; the filter button shows only frames with events, resized sprites or sprites without a clip.",
                "Right-click: show in folder, remove from the sheet, restore removed sprites, pivot presets, reset size, select the whole animation, remove all.",
                "Double-click opens the file's folder." },
            new[] { "Atlas View (centre)",
                "Mouse wheel zooms, drag pans, click selects. The zoom button has presets; 1:1 shows real pixels; F fits.",
                "Outlines and Pivots switches show sprite rectangles and every pivot. A label shows the selected sprite's size.",
                "Ctrl+Click on the selected sprite places a custom pivot.",
                "9-Slice switch: drag the four green lines of the selected sprite to set its border (RPG frames, buttons).",
                "Backdrop swatches change the view only — published sheets keep their transparency.",
                "Multipack pages are picked from the list next to the title." },
            new[] { "Timeline",
                "Shows the frames of the current clip. Click a frame to select it; the pin marks frames with events, ×N marks holds.",
                "Play, pause, step, loop toggle and the clip's FPS. Onion Skin shows the neighbouring frames in the preview.",
                "Add Event adds a Unity Animation Event on the current frame. Hide the timeline with ×; Animation & Events brings it back." },
            new[] { "Animation Preview (right)",
                "Plays the selected clip (or the first clip) aligned on the pivots, so foot sliding and wobble are visible.",
                "Guides draws the floor line and pivot cross. Backdrop swatches: checker, magenta, dark navy, light grey — check anti-aliased edges and alpha bleeding.",
                "Share clip (GIF/WebM) in the top bar saves the clip as GIF, WebM (with transparency) or MP4 for Discord and devlogs." },
            new[] { "Sprite tab",
                "Selection: name, final size, original size, trimmed size, file path and sheet rectangle.",
                "Resize W / H with aspect lock, Unity-style Max Size (never enlarges) and a resize filter (Point, Bilinear, Mitchell, Lanczos) per sprite.",
                "Pivot (9 presets or custom X/Y) and 9-slice borders per sprite or for the whole selection.",
                "Frame: Hold keeps a frame on screen for N ticks (impact frames) without duplicating PNGs.",
                "Cleanup & Prep (all sprites): chroma key with tolerance and spill reduction for frames rendered on magenta or green, trim with alpha threshold and margin, extrude and padding." },
            new[] { "Events tab",
                "Clip settings: loop and FPS of the clip being previewed.",
                "Every Unity Animation Event of the clip as a card: frame (move it to another frame), time in seconds, function name, parameter type (none, int, float, string) and value, Require receiver.",
                "Several events can sit on the same frame. Add Event puts one on the frame shown in the preview; the pin in the timeline and the list marks frames with events.",
                "Copy C# receiver copies a ready MonoBehaviour with one method per event — add it to the GameObject that has the Animator.",
                "Events don't repack the sheet; they are written into the .anim on the next publish." },
            new[] { "Folders tab",
                "One card per dropped folder and sub-folder, with a switch to include or leave it out of the sheet. The \"All folders\" card at the top has the same options and applies them to every folder at once (Sheet: Shared main sheet puts all on one sheet); single folders can still be customized below.",
                "Sheet: follow the Sheets setting, its own sheet (SpriteSheet_Folder.png) or the shared main sheet — mix both in one project.",
                "Size W × H for every sprite in the folder (fit inside with Keep aspect, or exact), Pivot preset, Scale % and resize filter (a sprite's own pivot and size still win).",
                "Clip FPS and Loop of the folder's animation clip. Reset all folder options returns everything to the project defaults." },
            new[] { "Packing tab",
                "Layout: Packed (MaxRects, smallest sheet) or Grid (equal cells in order). Grid: Auto (best fit for the Size setting and Force square), fixed Columns, fixed Rows, or Columns × Rows (extra frames go to the next sheet with Multipack). Order: name with numbers read as numbers, reversed, date modified, date created, folder then name, or Manual.",
                "Manual order: drag sprites up or down in the list, use Alt+↑ / Alt+↓, or right-click → Move to top / bottom. Moving a sprite switches Order to Manual; the order is saved with the project, and new sprites are added at the end.",
                "Sheet: max size (Auto = smallest standard size that fits, up to 8192), power of 2 / any / multiple of 4, algorithm, border padding, rotation (JSON only — Unity can't read rotated sprites), force square, and Sheets: one sheet, multipack (extra sheets when full), or one sheet per folder (each folder / clip on its own sheet named after it).",
                "Scale (all) with a resize filter, duplicate detection (identical frames stored once), sub-folder name prefixes.",
                "Alpha bleeding (no dark halos), premultiplied alpha, and normal maps: name_n.png is packed into a matching sheet and linked as _NormalMap for URP 2D lights." },
            new[] { "Engines",
                "The engine button in the top bar (next to Publish) opens the engine list — search it, or browse Popular, Generic and All (31 engines and formats). Picking one applies its best settings automatically, sets what Publish writes and shows only that engine's options in the Output tab. Save your own tweaks under My profiles.",
                "Unity: sliced .meta, .anim clips with events, Animator Controller. Godot 4: SpriteFrames .tres (clips, FPS, loop, frame holds, trim margins; res:// paths found from project.godot) and optional AtlasTexture per sprite.",
                "Phaser 3: atlas or multi-atlas JSON plus an animations JSON (frame rate, repeat, holds, yoyo). PixiJS: spritesheet JSON with animations, anchors from pivots, linked multipack pages.",
                "GameMaker: a _stripN image per clip that GameMaker cuts on import. cocos2d-x / Axmol: plist. libGDX: .atlas (run_01 becomes region run, index 1; 9-slice as split). Spine: .atlas.",
                "Generic: JSON hash, JSON array or Sparrow / Starling XML, plus a clips JSON with FPS, loop, frame times and events. Sprite sheet only: just the PNG.",
                "Also: Unreal Paper2D, Solar2D (sheet + sequences), Cocos Creator and old cocos2d plists, MonoGame.Extended, HaxeFlixel / OpenFL / Starling (Sparrow XML), melonJS, LayaAir, PlayCanvas, LÖVE (Lua table with animations), CSS (simple and retina), UIKit plist, CEGUI / OGRE imageset, NoesisGUI XAML, AppGameKit subimages and Mapbox sprites.",
                "Logos: put square PNGs in the Icons folder next to AnimSheet.exe (names in Icons\\README.txt) and the list shows them.",
                "Rotation is offered only where the engine's data can describe it (Phaser, PixiJS, JSON). Frame events are written for Unity and the generic clips file." },
            new[] { "Output tab (Publish settings)",
                "Profiles: Unity (recommended), Godot 4, Phaser 3 / PixiJS, GameMaker — or save your own settings as a profile (★) and delete them later.",
                "Output folder and sheet name. Unity .meta: sprites already sliced with pivots, borders, PPU, filter mode, mesh type; the GUID and sprite IDs stay the same, so prefabs and animators keep their links.",
                "Collider (physics shape): Unity default, the convex sprite outline, or Tight — traces every visible piece and its holes along the pixels, simplified by Detail, with an alpha threshold and a minimum piece size. Written as each sprite's Custom Physics Shape, so a PolygonCollider2D uses it; drawn in green on the sheet.",
                "Sprite outline: a convex outline with few vertices written into the .meta — less GPU overdraw on big UI and VFX sprites.",
                "Compression / Crunch: the Unity build size, written into the .meta.",
                "Animation clips: one .anim per clip (next to the sheet) with frame holds and events, plus an Animator Controller with a state and a Trigger per clip; clips that don't loop return to Idle. Ping-pong plays back and forth (in Grid layout the reversed frames are baked into the sheet).",
                "PNG file: standard, smaller lossless, or 256 colours with dithering (pngquant / zopflipng next to AnimSheet.exe are used when present).",
                "JSON data (TexturePacker hash) for other engines. Auto-publish updates the output whenever a sprite changes." },
            new[] { "Texture (Output tab)",
                "Texture format: PNG-32, PNG-8 (indexed), PVR v3, PVR+GZip, PVR+zlib (.ccz, cocos2d), JPG, BMP, TGA, TIFF, WebP (via ffmpeg), KTX and DDS (uncompressed, BC1 / DXT1 or BC3 / DXT5). Data files point at the right file automatically.",
                "Pixel format: RGBA8888, RGBA4444, RGBA5551, BGRA8888, RGB888, RGB565, ALPHA, ALPHA_INTENSITY — with optional dithering. PVR, KTX and DDS store them natively; other formats keep the reduced colours.",
                "Transparency: keep transparent pixels, clear them, reduce border artifacts (alpha bleeding), premultiply alpha, or discard the alpha channel." },
            new[] { "Import video / GIF",
                "Drop a .gif, .mp4, .webm, .mov, .avi or .mkv on the window. Choose frames per second (0 = every frame) and a max width; the frames are saved as PNGs and added as a clip.",
                "GIFs are decoded directly. Video needs ffmpeg.exe — found automatically next to AnimSheet, in your GameAudioBalancer or Video Utilities folder, or on the PATH; otherwise AnimSheet asks once where it is." },
            new[] { "Slice Sheet tab",
                "The opposite of packing: open or drop a sprite sheet on the Slice Sheet tab (top bar) and cut it back into frame files.",
                "From Unity .meta / JSON: when the sheet's .meta (from AnimSheet or Unity) or a TexturePacker .json sits next to it, every frame is cut exactly as packed and keeps its sprite name; JSON trim data restores the original frame size and rotated frames are turned back.",
                "Grid by columns × rows or by cell size (offset, spacing), Auto-find the grid (reads the empty rows/columns and fills in cell size and offset), or auto-detect pieces by transparency or by a background colour (auto from the corner pixel, tolerance, removed in the output), with min piece size and merge distance.",
                "Edit cuts by hand: drag on empty space for a new box, drag a box to move it, drag its edges to resize, arrows nudge (Shift ×10), double-click or E excludes a frame, Del deletes. Mouse wheel zooms, middle-drag or Space+drag pans; the preview on the right plays the frames.",
                "Frames: skip duplicates, trim, same size with an anchor, extra padding. Each row becomes a clip (name the rows; each goes to its own sub-folder). Naming pattern with {name} {index} {row} {col} {sprite}, start number and digits.",
                "Slice and add to project saves the PNGs and adds them as clips. Batch slice… cuts many sheets with the same settings, each into <sheet>_frames." },
            new[] { "Stitch Textures tab",
                "Joins texture pieces into one big texture with invisible joins. Drop images or a folder; pieces are placed by name order (row by row or column by column, with a column count) or by the row / column numbers in their file names.",
                "Overlap: None (pieces touch), Manual (X / Y pixels) or Auto-detect (matches the edges of neighbours, then refines at full size). Best seam cuts each overlap along the path where both pieces agree most and feathers it — no ghosting; Feather is a plain cross-fade.",
                "Soften touching joins evens out tone steps where pieces have no overlap. Match colours evens out brightness / tint between pieces.",
                "The output PNG is written line by line with only two rows of pieces in memory, so 20k × 20k and larger work. Show joins draws the seams on the preview only." },
            new[] { "Blender bridge",
                "Blender add-on in the Blender folder next to AnimSheet.exe (animsheet_bridge.py): Edit → Preferences → Add-ons → Install, then View3D sidebar → AnimSheet.",
                "Renders the ticked actions from your scene camera in 1, 4 or 8 directions (the character is turned, lights and camera stay), with optional normal-map, mask and shadow passes (shadow needs Cycles).",
                "Render & Publish runs AnimSheet for you: sheet, .meta, .anim clips (one-shot actions don't loop), Animator Controller, colliders, normal maps and the pivot at the character's origin, straight into your Unity folder. Mask and shadow get their own sheets with the same clip names." },
            new[] { "Command line",
                "Other apps and scripts can drive AnimSheet with no window. Run AnimSheet.exe --help for every option. Exit code 0 = OK, 1 = failed, 2 = nothing to do; add --json for one machine-readable result line.",
                "--build project.animsheet [more …] repacks and publishes saved projects.",
                "--pack <folders or images> --out <folder> [--name, --profile unity|godot|phaser|gamemaker|saved name, --layout grid, --max auto, --per-folder, --padding, --fps, --pingpong …] packs without a project.",
                "--slice <sheets> [--out, --mode meta|auto|grid|cells, --cols/--rows or --cell WxH, --find-grid, --rows-as-clips, --row-names, --pattern …] cuts sheets into frames.",
                "Publish ▾ → Copy command-line build copies the exact command for the current project." },
            new[] { "Shortcuts",
                "Ctrl+N new · Ctrl+O open · Ctrl+S save · Ctrl+Shift+S save as · Ctrl+P publish · F fit · 1 actual size · Space play / pause · Del remove selected sprites · F1 help." },
        };

        public static void Show(Window owner)
        {
            Window w = new Window(); U.Style(w);
            w.Title = "AnimSheet — Help"; w.Owner = owner; w.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            w.Width = 820; w.Height = 680; w.ShowInTaskbar = false;
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            ListBox nav = new ListBox(); nav.Margin = new Thickness(8, 12, 0, 12);
            StackPanel body = new StackPanel(); body.Margin = new Thickness(24, 8, 24, 24);
            ScrollViewer sv = new ScrollViewer(); sv.Content = body; sv.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; Grid.SetColumn(sv, 1);
            FrameworkElement[] heads = new FrameworkElement[Topics.Length];
            for (int i = 0; i < Topics.Length; i++)
            {
                string[] t = Topics[i];
                TextBlock h = new TextBlock(); h.Text = t[0]; h.FontSize = 17; h.FontWeight = FontWeights.SemiBold; h.Margin = new Thickness(0, i == 0 ? 8 : 22, 0, 8);
                h.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
                body.Children.Add(h); heads[i] = h;
                for (int k = 1; k < t.Length; k++)
                {
                    Grid row = new Grid(); row.Margin = new Thickness(0, 0, 0, 7);
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) }); row.ColumnDefinitions.Add(new ColumnDefinition());
                    TextBlock dot = new TextBlock(); dot.Text = "•"; dot.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
                    TextBlock tx = new TextBlock(); tx.Text = t[k]; tx.TextWrapping = TextWrapping.Wrap; tx.LineHeight = 20; Grid.SetColumn(tx, 1);
                    row.Children.Add(dot); row.Children.Add(tx); body.Children.Add(row);
                }
                TextBlock n = new TextBlock(); n.Text = t[0]; n.Padding = new Thickness(4, 5, 4, 5); nav.Items.Add(n);
            }
            TextBlock credit = new TextBlock(); credit.Text = MainWindow.Credit; credit.Margin = new Thickness(0, 26, 0, 0); credit.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
            body.Children.Add(credit);
            nav.SelectionChanged += delegate { if (nav.SelectedIndex >= 0) heads[nav.SelectedIndex].BringIntoView(new Rect(0, 0, 10, sv.ViewportHeight)); };
            Border nb = new Border(); nb.SetResourceReference(Border.BackgroundProperty, "Panel"); nb.Child = nav;
            g.Children.Add(nb); g.Children.Add(sv);
            w.Content = g;
            w.ShowDialog();
        }
    }
}
