---
name: unity-urp-2d-rendering
description: >-
  Covers Universal Render Pipeline 2D features: 2D Renderer asset, Light2D types,
  blend styles, shadows, lit shaders, normal maps for sprites, and sorting with
  lights. Use when configuring URP for 2D, fixing Light2D or sprite lighting,
  2D shadows, blend modes, or when the user mentions URP 2D Renderer, Light 2D,
  or 2D lit sprites.
---

# URP 2D rendering (Unity)

Confirm the project uses **URP** with a **Renderer2DData** asset assigned on the URP asset (not only the 3D Universal Renderer), unless documentation explicitly allows a hybrid setup.

## Core assets

- **Universal Renderer Data (2D):** References **Renderer2DData**; controls global 2D lighting limits and defaults.
- **Renderer2DData:** Per-camera layer settings, **Light Blend Styles** (stack of blend modes used by Light2D).
- **Lit vs Unlit:** Sprite materials must match pipeline; wrong shader = pink or no lighting response.

## Light2D

- **Types:** Parametric (freeform polygon), Freeform (custom shape), Sprite (texture silhouette), Point (radial falloff).
- **Blend Styles:** Each active style has a cost; minimize count and complexity on mobile.
- **Intensity, volume, falloff, color:** Tune for readability; watch overbright stacking when many lights overlap.
- **Masking:** Use **Light Target Layers** / sorting so gameplay, UI, and background receive intended lighting.

## Shadows (2D)

- **Shadow Caster 2D** on casters; receiver is typically lit geometry using compatible materials.
- **Shadow mesh / opacity:** More casters and higher mesh detail increase GPU cost.

## Normal maps (2D lit workflow)

- Secondary **normal map** texture on sprites where lit shading is required.
- Align **light direction** with art intent; normal strength affects readability.

## Sorting with lights

- **Sorting Layers** and **Order in Layer** still define draw order; lighting interacts per material and blend style.
- Mixed **3D and 2D** in one camera: watch Z, layer overrides, and which renderer features run.

## Common issues

- **Pink materials:** Missing URP shader variant or wrong SRP asset on camera.
- **No lighting on sprite:** Material not lit-capable, layer excluded, or Light2D disabled / wrong blend target.
- **Z fighting / flicker:** Overlapping coplanar sprites; adjust order or slight offset only if project allows.

## Scope

- Prefer matching **Unity and URP versions** from `ProjectVersion.txt` and `Packages/manifest.json`.
- Do not replace team lighting conventions without an explicit request; document toggles that affect builds.
