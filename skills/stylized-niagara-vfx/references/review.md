# Review one take

## Choose the registration

Use a locked camera and a constant-frame-rate clip for the comparison. Keep a separate moving shot for parallax. Mark the same point and one corresponding length on the concept and the render. For a vortex use the foot and height, leaving lean and width free. For a contact use the point of impact and a known distance on the floor. For a held cast use the hand and a character dimension. Use the radius of a sphere only if testing its rim or interior rather than its size. Keep distinct phases separate when the art changes cameras.

Measure from the upper left in the original pixel grids. The script applies one uniform scale equal to film length divided by art length. Then it aligns the anchor and keeps that transform for the whole shot. No rotation, anisotropic stretching or tracking. If perspective disagrees, move the camera and render again.

## Run the portable viewer

Use Python 3 with NumPy and OpenCV including video decoding and WebP. Run from the skill folder. Supply flattened concept art and a local constant-rate clip. The command below is an example with a 2720 × 1530 drawing and a 1920 × 1080 movie. Replace all measurements.

```sh
python scripts/review.py concept.png study.mp4 review.html --art-anchor 1727 748 473 --film-anchor 1219 528 334.47 --start 0 --count 48 --key 24 --crop 728 48 960 960 --width 448
```

The first frame and key are zero based. The key is relative to the start. Crop coordinates and dimensions are in film pixels. Omit the crop for a full-frame review. Use a new filename to keep each take. The viewer embeds compressed previews for offline use. Treat it as private because it contains artwork and footage. Limit the length and width to fit available memory. The viewer opens paused. Use the arrows to step, the slider to scrub, or the speed menu to review. Side-by-side, blend, wipe, motion and art views use identical registration. Use the native clip for final color and timing decisions. The preview cannot prove native render size or smooth realtime performance.

The adjacent JSON reports decoded size, frame rate, registration and overlap, per-frame brightness percentiles, vivid and bright coverage, exact repeats and percent of pixels changing by more than eight code values in any BGR channel. Color statistics use only the valid intersection. Motion compares the entire selected crop. These HSV thresholds describe a display image. They cannot measure physical opacity. Keep the same exposure and region and test against different ground values. Inspect the first and last frame and every low-change interval. Camera motion can hide a frozen effect and compression can hide a repeated frame. Verify uncompressed source frames and step through the release on a fixed camera.

## Review loop

1. Match the main trajectory, peak height, contact and foreground overlap. Check full scale and a close crop. Preserve the strongest empty spaces.
2. Compare the dark mass and highlight coverage at the key pose and adjacent frames. If detail disappears, reduce additive coverage before changing pigment. Check emission on both a bright and dark stage.
3. Fix one cause at a time. Retain the corrected and original cameras and compare equal elapsed time. If a small flash repeats in a grid, inspect the exact atlas region and sampler.
4. Confirm all expected frames are present, finite and correctly sized. Decode the delivery file all the way through and verify cut order. Record raw dimensions separately from encoded dimensions and texture resolution. Check for unintended still holds and deliberate slow motion.
5. Watch a final normal-speed run. A beautiful key frame can hide a sluggish subeffect. Show the changed take and explain what remains uncertain.
