---
name: stylized-niagara-vfx
description: Build or revise original minimalist stylized 3D game effects in Unreal Niagara from concept art. Use for animated powers, auras, trails, impacts, elemental effects, flipbooks and registered motion comparisons. Skip for still illustration alone, generic engine setup or purely realistic simulations.
---

# Stylized Niagara VFX

Deliver one functioning effect at a time. Keep the original version, pilot, final and comparison easy to distinguish. Get the result on film before claiming it works.

## Establish the action

- Check provided files for a selected image, an approved style reference and a previous take. If art is missing, ask “Do you have concept art for this effect, or would you like to generate it with an image tool you have?” Offer the available options, such as GPT Image or the user's configured API. Accept a sketch. Follow their choice, check the cost before paid work and get consent before private inputs leave the machine. Never request a key in chat.
- If generating, supply the approved style image as a reference when permitted. Describe an original effect, action phase, perspective, scale cue, light direction, horizon, materials, gaps and floor response. Keep logos, text, interface, blood, gore, skulls and bones out. Keep the chosen image and provider record. Request another angle or phase only where the first leaves a material ambiguity. Follow existing approval for a style series.
- Read the ability definition and current implementation. Identify origin, axis, attachment, trajectory, reach, duration, impact, recovery, point of view and what players must still see. If design and implementation conflict, say which the study follows. Inspect prior footage for motion, layer roles and mistakes. Keep other games' assets out of the project.
- State a motion brief in plain words. “At [phase] the eye follows [path]. [Front mass] crosses [inner shape]. [Opening] stays visible. At [event] the form breaks into [response].” Mark the camera, two landmarks, palette regions and empty space on the concept. Note any inferred depth.

## Build in Niagara

Use the user's existing build and capture tooling where available. Work in a new version or isolated study. Retain reproducible seeds and timings. Read [Niagara construction](references/niagara.md) for renderer choices, texture sampling, per-family motion and debugging.

1. Block real depth, motion and silhouette from the chosen camera. Project the anchors and compare the pilot to the art **before** adding detail. Orbit the camera and check the reverse, high angle, floor and caster view. Fix paper-thin sections in geometry.
2. Separate outer pigment, inner shapes, highlights, airborne pieces and world contact in space and time. Give each hue its own complete, tapered silhouette. Open irregular gaps. Preserve a few strong value groups and a clear direction. Use hard graphic cuts for pigment, intentional transmission for water or glass and local emission for light. Avoid arbitrary color bands, feathered rectangular edges and compulsory outlines.
3. Match owned texture packs to specific jobs. Inspect channels, rows, orientation, color space and padding. Add original drawings or changing 3D fields for missing motion. Keep the concept out of the runtime material. Record texture provenance privately and confirm real material bindings after compilation.
4. Animate changes to shape and topology with flipbooks. Stagger clocks for the mass, cuts, sparks and pressure. Test one to three frames of localized light at 60 fps. Keep the floor stable. The power must move with a locked camera. Show the force in dust, wind or particles only where it reaches them. Give release its own non-looping sequence with holes, separation, drift and cooling. Track one puff to catch a solid contour rotating upward.
5. Rebuild after each correction and replay from the same camera. Preserve the earlier take. Check for clipping, uniform fading, repeated accents, missing frames, aliasing and hidden negative space. Profile the target engine on relevant devices before claiming runtime performance.

## Judge the motion

Use [the overlay and capture guide](references/review.md) with `scripts/review.py`. Register the concept once per view using a translation and one scale. Compare the full silhouette and a detail region. Hold the reference fixed while playing, blending, wiping and stepping through the render. Keep an independent measurement free to disagree. Compare corresponding elapsed times at different frame rates. Use real-time playback for the main decision, slow playback for diagnosis.

Check clean footage and effect-only footage where possible. Inspect every part of the tail, including the last visible frame. Verify the saved Niagara system, texture dependencies, compilation, real render size and actual decoded motion. Describe any missing checks. When a comparison exists, present matched shots with clear labels separately from the clean footage. Keep untouched native takes and note any lens finish, edit or retiming. Warn about quick flashes.

Hand off the system path, clean film, moving overlay, previous version, key timestamps, one concrete correction, outstanding decisions and a reproducible build record. Separate engine study, port, in-game playtest and release status. Keep licensed textures, raw takes and private inputs local unless specifically cleared for sharing.
