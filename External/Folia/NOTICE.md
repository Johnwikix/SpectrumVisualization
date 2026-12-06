# Folia renderer provenance

The Folia effect ports visual algorithms from chthollyphile/folia-major
(https://github.com/chthollyphile/folia-major), licensed under GNU AGPL
version 3 (see LICENSE). Reference checkout:
`G:/SoftwareProject/web/folia-major`, version 0.7.20.

Sonnet MG geometry additionally follows the user-designated checkout
`D:/code/node/folia-major`, version 0.7.21, commit 26c57f9b (2026-10-19).
The C# geometry contains its 100 main geometries, eight HUD and fixed-geometry
variants, six decorative layouts and original stagger recipes.
The recorder flattens curves and clips hatching during cancellable CPU
preparation; only immutable native plans reach the render loop. Circle start
angles are deterministic. Spectrum uses a native vector flower fallback because
its cover-derived themes do not supply Folia theme SVG icon lists.

Sonnet includes the original segment-fixed artwork and deterministic open-frame
specifications. The four open-frame growth recipes, short-line render
hints, text-based chorus fallback, and Tempera paragraph transition formulas are
adapted to preallocated native frame state. Classic preserves the lyric parser's
segmentation and implements the semantic/sticky layout helpers in C#. Lumiere
prepares its maximum mote population once, and live tuning selects the required
prefix.

The optional realtime motion effects use Spectrum's existing live band transients.
They do not run Beat This! or htdemucs, infer bar positions, or claim isolated drums.

Paper shader sources in PaperShaders are from @paper-design/shaders, distributed
with the reference checkout. Their license is reproduced in Paper-LICENSE.txt.
The generated HLSL preserves the original shader formulas; the D3D12 host,
DirectWrite text atlas, SMTC integration and QQ lyric adapter are Spectrum code.

Lyricify.Lyrics.Helper is copied from the user-designated music_player/External
directory, including its source-generated JSON and cancellation adaptations.
Its Apache 2.0 license is preserved alongside its sources.

The production C# planners implement the Folia song, glyph layout, camera,
geometry and cover palette algorithms. The application prepares immutable plans
on its scene worker at song, font and viewport changes. The four historical
JavaScript bundles, their reference exporters and the Jint and Acornima licenses
are available in Spectrum commit `21df93179526c49e82b8ed6767384981fa3a8368`.
Use that checkout for comparisons against the frozen Jint 4.17.0 implementation.

The C# cover analysis preserves both the population-weighted representative colors
and the separate vibrant-color analysis used by the light/dark theme generator.
Spectrum seeds the theme pair per song and supports regeneration, the midnight and
daylight presets and the system preference. Prolonged timed syllables select
emphasis colors using local and song-wide duration medians. The OKLCH generator
uses gamut reduction and displayed-contrast correction. Its Oklab matrices follow
[Björn Ottosson’s reference implementation](https://bottosson.github.io/posts/oklab/).

The clockwork builder caches viewport- and palette-dependent meshes. Diorama
builds instanced surfaces, Fume prepares its font fit and camera samples, and
Sonnet and Tempera share the C# Earcut port for holes and polygon repair.

Hanabi, Metaphor and Nebbia use the 0.7.29 sources at
commit `6ee9404f7957b8ea841a46bad8b085a5a604a3cf`. The C# port includes the song
and shot planners, Hanabi collage and firework parameters, Metaphor camera and
ink shapes, and Nebbia’s nine compositions. To regenerate the Hanabi profile
catalog, run `dotnet run --project Build/FoliaNative -- <folia-major-checkout>` from
the Spectrum root with the .NET 10 SDK or newer. The tool reads the pinned commit from
the upstream checkout's Git history and emits `Effects/Folia/FoliaHanabi.Catalog.cs`.
The native renderers use Folia's lyric clock and Spectrum's live mixed-band
transients. The Nebbia stroke medians, original Arphic license and Lucide doodle
icon license are in `Nebbia/`. To regenerate the doodle coordinates, run the
following from the Spectrum root with the Lucide 1.48.0 SVGs and their license.

```text
dotnet run --project Build/FoliaNebbia -- <lucide-svg-directory> <lucide-license> 1.48.0
```

The Blink-derived SVG traversal code and its license are in
`Build/FoliaNebbia/`.

Machi uses upstream commit `847bb51dd80316b4d94461d9d838db50d31da2c8` for its
central sets, signs, camera framing points and weather. Spectrum adds
Blender-authored street blocks, vehicles, luminaires, service equipment and
surface tiles. The convenience store incorporates optimized RainyCorner props.
The C# exporter reads the upstream scene and Canvas artwork through headless
Chromium. [Machi asset provenance and regeneration](Machi/README.md)

Earcut (ISC, Mapbox) triangulates the original Tempera polygons, including holes,
when plans are prepared. The original Cappella emoji PNGs and the 100 Lumiere
light and line-art profiles are preserved from the reference checkout. The
Lumiere C# sources preserve the profile, lighting and geometry from layout blob
`3d229774280e8a0309d4981c255b7ebc74510f5f`. The one-time converters are in the
same frozen Spectrum checkout. Relevant license texts accompany this file.

Text uses original DirectWrite Bezier outlines encoded as half-float MTSDF through
msdfgen v1.13 (MIT), commit 1874bcf7d9624ccc85b4bc9a85d78116f690f35b.
Only the native cold conversion bridge invokes it; steady-state shaders reconstruct
coverage using screen derivatives without re-rasterizing or resizing bitmap text.

### Zilux2 Wenflash

The native Wenflash stage in `Effects/Folia` adapts Zilux2 commit
[`0dd20bc9afe7cb391c5b719d66965629dda02892`](https://github.com/KaFuuChino2006/Zilux2/tree/0dd20bc9afe7cb391c5b719d66965629dda02892).
Zilux2's setting defaults, cover colors, emphasis words and shared artwork are
copyright © 2026 KaFuuChino2006 and distributed under the MIT license in
`Zilux2-LICENSE.txt`. Windows artwork sampling follows
`src/Zilux2/Online/LocalMusicServer.cs`. The lyric layout, timing, hash, camera,
decoration and matte implementations adapt the AGPL-3.0 sources in
`web/src/ui/lumiere-folia/`, for which `LICENSE` applies.
`WenflashLyricStage.PhraseArtGeometry.cs` contains the ordered geometry from
`wenflashPhraseArt.ts` and `wenflashPvMotifs.ts`. Spectrum builds it with the
native scene and renders it with DirectWrite glyphs and Direct3D 12 sprites.
