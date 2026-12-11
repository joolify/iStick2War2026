---
name: unity-2d-game-development
description: >-
  Guides Unity 2D game development workflows: sprites and atlases, orthographic
  cameras, sorting layers, Tilemaps, 2D physics, animation, and common pitfalls.
  Use when building or debugging 2D gameplay in Unity, SpriteRenderer/Tilemap
  issues, Rigidbody2D/Collider2D setup, 2D sorting or camera questions, or when
  the user mentions Unity 2D, URP 2D, or 2D game objects.
---

# Unity 2D game development

Assume **Unity 6 / 2022+ LTS** unless the project pins an older version; match the project’s `ProjectVersion.txt` and packages when known.

## Project and assets

- **Texture Type: Sprite (2D and UI)** for gameplay sprites; **Sprite Mode** Single vs Multiple (spritesheets).
- **Pixels Per Unit (PPU):** Pick one logical scale per game (e.g. 16, 32, 100). Inconsistent PPU breaks collider sizes and “1 unit = 1 meter” intuition.
- **Pivot:** Set per sprite or in Sprite Editor; wrong pivot causes orbit/rotation and anchor bugs.
- **Sprite Atlas:** Use for draw-call batching; watch **Include in Build** and atlas size limits on mobile.

## Rendering and depth

- **SpriteRenderer:** `sortingLayer` + `order in layer` control draw order (not world Z, unless project explicitly uses Z-sorting).
- **Sorting Layers:** Define a small ordered list (background, gameplay, foreground, VFX, UI-worldspace if any).
- **Transparency overdraw:** Large alpha quads cost fill-rate; trim sprites and atlas padding where possible.
- **Camera:** Orthographic; **Size** is half-height in world units. Match PPU so “one tile” feels intentional on target resolution.

## Tilemaps (when used)

- Separate **Tilemap** layers per logical layer (ground, decoration, collision-only).
- **TilemapCollider2D** + **CompositeCollider2D** on static ground reduces edge count; mark **Rigidbody2D** **Static** on the composite root when appropriate.
- **Rule Tiles / animated tiles:** Keep collision on a dedicated layer if art tiles should not all be solid.

## 2D physics

- **Rigidbody2D Body Type:** Dynamic (moved by physics), Kinematic (moved by script, still interacts), Static (does not move).
- **Interpolation:** Interpolate on visually important dynamic actors followed by camera; Extrapolate rarely.
- **Collision Detection:** Continuous on fast small colliders; Discrete is default.
- **Collider shapes:** Prefer **Capsule2D** for characters on platforms; **Box2D** for tiles/AABB logic; **Circle2D** for balls; **Polygon2D** when needed (keep vertex count reasonable).
- **Layers & Matrix:** Use **Edit > Project Settings > Physics 2D** layer collision matrix; avoid “everything collides with everything.”
- **Triggers:** `OnTriggerEnter2D` etc. require at least one **Rigidbody2D** on a participating object.
- **PhysicsMaterial2D:** Friction/bounciness for slides and bounces.

## Input

- Prefer **Unity Input System** (`UnityEngine.InputSystem`) when the project already references it; otherwise match existing project pattern.
- For mobile: touch as pointer; consider dead zones and UI blocking raycasts.

## Animation (2D)

- **Animator** on SpriteRenderer: clip per state; use **Blend Trees** sparingly for 2D unless doing directional blends.
- **Sprite Library / Sprite Resolver** (2D Animation package) when swapping body parts.

## UI vs world

- **Screen Space - Overlay** UI ignores world camera.
- **World Space** canvas needs sorting layer / order like other sprites.

## Debugging checklist

- Object on correct **layer**? Matrix allows collision?
- Both sides have **colliders**? At least one **Rigidbody2D** (for triggers too)?
- **Z** position: colliders in 2D use XY; accidental Z offset can break “overlap” expectations in 3D mixed scenes.
- **Timescale** and **pause** groups: physics and `Update` vs `FixedUpdate` split.

## Scope discipline

- Prefer project patterns (naming, folders, assembly definitions) over generic templates.
- When changing physics or sorting, note **play mode vs editor** differences and **script execution order** only if order-dependent bugs appear.
