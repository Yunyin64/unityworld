# Niagara construction

## A practical system

Start with a deterministic clock in seconds, a fixed seed and a saved camera. Use separate emitters or independently authored renderers for the jobs below. Small systems can combine jobs if their phases and depth stay independent. Expose only useful controls such as origin, axis, duration, radius, event time and tint. Keep the simulation bounds large enough for detached pieces. Inspect culling when the source leaves the view.

| Job | Practical construction | What to check |
|---|---|---|
| Silhouette | Mesh renderer with closed forms, or a volume on a bounded proxy with near and far intersections | Edge-on camera, self-occlusion, gaps, depth and clipping |
| Pigment and light | Offset inner mass, crest fragments and emissive cuts. Use masked unlit for ink, limited translucency for glass, additive for sparks | The dark region still reads under bloom. Overlaps change under parallax |
| Motion | Particle age in seconds, event gates and stepped indices for cuts, pigment and disconnected chips | A fixed point shows new drawings. A pause or time scale has explicit behavior |
| Impact | A short bright core followed by an offset second impulse and wider pressure front | Readable between flashes at gameplay distance. Keep contrast local |
| Ground | Surface-aligned crescent geometry, world-space contact and pressure, dust lifted by the event | Stable light, no rotating flat disk, no straight floor cut through the shape |
| Fragments | Ballistic or flow-driven particles with drag, asymmetry, delayed spawn and staggered release | Avoid twin silhouettes, random confetti and long straight lines |

Use an isolated Niagara System per revision. In a script-driven pipeline stage a copy of the host, compile shaders and emitters, save assets, load them again, enumerate dependencies and run the saved system offscreen. An alternate implementation can use ordinary Niagara modules and material functions. A shader preview or a composed movie alone does not verify a system.

## Flipbook contract

Inspect actual cells, including secondary accents. For example a 2 by 2 impact sampled as a single cell draws four identical bursts. Check gutters, axis order and useful alpha over black and middle gray. Linear data is appropriate for masks. Inspect RGB separately from alpha. One useful custom layout puts mass in red, inner light in green, detached islands in blue and relief in alpha. A pack can use a different contract. Record it.

The following HLSL expects a row-major sheet with a top-left origin, equal unpadded cells and normalized cell coordinates. Adjust for any pack-specific gutters or flipped rows. Use the actual source sheet dimensions in pixels.

```hlsl
float2 grid = float2(Cols, Rows);
float last = min(Count, Cols*Rows)-1;
float tick = floor(max(0, Age-Start)*FPS);
float frame = Loop > 0 ? fmod(tick,last+1) : min(tick,last);
float2 cell = float2(fmod(frame,Cols),floor(frame/Cols));
float2 inset = 0.5*grid/SheetPixels;
float2 uv = (cell+lerp(inset,1-inset,saturate(LocalUV)))/grid;
return Texture2DSample(Sheet,SheetSampler,uv);
```

Gate visibility before Start and after the last exposure. A clamped release still needs a zero-coverage end cell or an explicit end gate. Test minified mips for neighboring cell bleed. Add gutters or author isolated mips where needed. Make sure Count, rows, columns, dimensions and FPS are positive. Keep the cell clock independent of capture rate. Try changing dominant drawings every two to four frames at 60 fps and thinner accents every one to three. Watch at normal speed and adjust to the material. Redraw inside the outline as well as around it. A translated or bent sheet alone will repeat its dents.

## Make the force legible

- **Aura** — Keep the character readable through a broken, irregular envelope. Anchor the base, build scalloped crests at multiple radii, and cut through the glass during release. Separate the surge timing from individual flickers.
- **Energy and beams** — Start at the source and open the body quickly. Preserve an overlapping, torn rim in the rear view and build a separate contact event. Avoid parallel filaments, stripe seams and a solid disk on the end. Follow the camera and origin rules of the ability.
- **Ice and water** — Stagger facets along the actual front. Let chips catch light in short groups. Drag cold smoke along the floor. Check transmitted ground contrast through a water sheet, keep the foam broken and give the return splash its own trajectory.
- **Slash** — Attach a held sweep to the measured base and tip paths over time. The first-person view may need its own projected path. An independent flying cut travels edge first and keeps the cutting plane readable from behind.
- **Blast or collapse** — Check the unlit mass in two side views. Give each lobe a front and back, irregular gaps and distinct sizes. Detach embers and dust after the impulse. Track one smoke puff as it rises on fixed local axes. Cut holes through its interior, shear edges, then separate wisps. Never wrap smoke back into flame.
- **Pull or vortex** — Make loose material show pickup, acceleration and release. Record a locked view in addition to a moving pass. Compare changes in the waist, crest and contact patch independently.

## Portability

Large mesh sequences, dense volume sampling and multi-pass captures can be expensive. Measure before deciding what to bake. Keep color and opacity conventions, timing, axes, cell order, bounds and eye-level coverage in a transfer manifest. An engine with limited material support may need separate depth planes, facing variants or geometry for the front. Play the port with movement, occlusion and different quality settings. Confirm the existing fallback stays available.
