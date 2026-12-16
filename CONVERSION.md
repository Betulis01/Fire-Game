# Fire Game 2D → 3D conversion contract (READ FULLY before touching code)

Source of truth for the original 2D game (read-only): `/home/claude/src2d_pristine/Assets/`.
The new 3D Unity project you edit: `/home/claude/game3d/` (Assets, Packages, ProjectSettings), Unity 6000.4.11, URP,
Input System, TextMeshPro, uGUI. It will be installed at `C:\Dev\Projects\Fire-Game 3D\FireGame3D\` on the user's PC.
There is NO Unity here: you cannot run or compile against Unity. You CAN syntax-check:
`/home/claude/game3d_tools/syntaxcheck.sh <files or dirs>` (reports only C# syntax errors). Because there's no real
compiler, be meticulous: every Unity API you use must exist in Unity 6 (e.g. `Rigidbody.linearVelocity`, not
`velocity`; `FindFirstObjectByType`, `FindObjectsByType(FindObjectsSortMode.None)`), and every cross-file call must
match the real signature in the current files. grep before you call.

## The big idea
Same game, same logic, same folder structure, same class names, same file names, same `.meta` GUIDs, same serialized
field names (so existing prefabs, ScriptableObjects and the Camp scene keep all their data). We change only HOW
things are positioned, collided and drawn. An Editor converter (Tools > Fire Game 3D) later swaps 2D components on the
existing prefabs/scene for 3D ones and adds the 3D models.

Never rename/delete a .cs file or its .meta. Never rename a serialized field (if a field must change type, keep the
name and add `[FormerlySerializedAs]` only when you DO rename). New files are fine (Unity creates their .meta).

## World & coordinates
* World = XZ plane, Y up. Old 2D world (x, y) maps to 3D (x, 0, y). **All gameplay numbers stay unchanged**
  (speeds, ranges, radii, knockback, cone angles, spawn rings): one 2D unit = one 3D unit. Models are imported at a
  scale that makes the player ~0.9 units tall, as before.
* **Ground coordinates convention**: gameplay maths keeps using `Vector2` meaning (worldX, worldZ). Cross-file
  method signatures that pass positions/directions as Vector2 STAY Vector2 — so files converted by different
  workers stay compatible. Convert only at the boundary with Transforms/physics using `Assets/Scripts/Core/Ground.cs`:
  `transform.GroundPos()`, `transform.SetGroundPos(g)`, `g.ToWorld(y)`, `dir.ToWorldDir()`, `w.ToGround()`,
  `Ground.FacingRotation(dir)`, `Ground.Angle(dir)`, `Ground.GroundAngleToRotation(deg)`.
* Anything that did `(Vector2)transform.position` → `transform.GroundPos()`. Anything that wrote
  `transform.position = (Vector3)v2` / `new Vector3(x, y, z)` with a 2D meaning → `transform.SetGroundPos(v2)` or
  `v2.ToWorld(height)`. `transform.up/right` used as a 2D direction → use the facing direction instead.
* Rotations: 2D `Quaternion.Euler(0,0,angle)` around Z for aiming (VFX, projectiles, thrown axe spin) → around Y:
  `Ground.GroundAngleToRotation(angle)`; spinning sprites (thrown axe) spin around their own local axis in 3D.
* Height (Y) is purely visual: projectiles/thrown items fly at ~0.5 units, items rest at 0, arcs may lift.

## Physics (mandatory global mapping)
| 2D | 3D |
|---|---|
| `Rigidbody2D` | `Rigidbody` (converter sets: useGravity false, constraints FreezePositionY + FreezeRotation, interpolate) |
| `rb.velocity / linearVelocity` (Vector2) | `rb.GroundVelocity()` / `rb.SetGroundVelocity(v2)` |
| `rb.MovePosition(v2)` / `rb.position` | `rb.MoveGroundPosition(v2)` / `rb.GroundPosition()` |
| `rb.AddForce(v2, ForceMode2D.Impulse)` | `rb.AddGroundForce(v2, ForceMode.Impulse)` |
| `RigidbodyType2D.Kinematic/Dynamic/Static` | `rb.isKinematic` |
| `Collider2D` (any: Circle/Box/Polygon/Capsule) | `Collider` (converter: Circle→CapsuleCollider radius r height 1.8 (×model), Box→BoxCollider, Polygon→CapsuleCollider fitted) |
| `CircleCollider2D.radius` | `CapsuleCollider.radius` / `SphereCollider.radius` (use `Collider` + type checks) |
| `Physics2D.OverlapCircleAll/OverlapCircle/OverlapPoint/Raycast` | `Ground.OverlapCircleAll / OverlapCircleFirst / OverlapPointAll / Raycast` |
| `ContactFilter2D` + `Collider2D.OverlapCollider` | `Ground.OverlapCircle(...)` with layer mask + manual filtering, or `Physics.OverlapBox` from the collider bounds |
| `OnTriggerEnter2D/Stay2D/Exit2D(Collider2D)` | `OnTriggerEnter/Stay/Exit(Collider)` (3D triggers need a Rigidbody on one side; converter adds kinematic RBs) |
| `collider.bounds` | same (3D bounds; use `.center.ToGround()`, `.extents.x/.z`) |
| `Physics2D.IgnoreCollision` | `Physics.IgnoreCollision` |
Layers stay the same names/indices (PlayerHurtbox, Interactable, EnemyHurtbox, ResourceHurtbox, Occluder, OcclusionProbe, …).

## Rendering
* Sprites are gone for world objects. Each entity root gets a `ModelRig` (Core/ModelRig.cs) and a child "Model"
  (the FBX instance). Use `ModelRig.SetFacing(groundDir)` instead of `flipX`/NE-SE clip choice, `ModelRig.Play(state)`
  to play animator states, `ModelRig.gripR/gripL` to attach held items, `ModelRig.lightAnchor` for fire lights,
  `ModelRig.Renderers` for hit flashes (use MaterialPropertyBlock on `_BaseColor` / `_EmissionColor`).
* Animator states = the 3D clip names, NO direction prefix:
  Player: idle, run, attack_hack_r, attack_hack_l, attack_slash_r, attack_slash_l, hit, roll, whirlwind.
  Skeleton (prefab "Enemy"): idle, run, attack, hit, die, spawn. Wolf: idle, run, bite, death.
  Boar: idle, run, death. Deer: idle, walk, run, death. PolarBear: idle, walk, attack, death.
  TargetDummy: hit. Trees: sway, hit. Ores/Stone: hit. BlueBerryBush/HempPlant: collide. Logs: hit, collide.
  Campfire/Furnace/Fire: ember, small, medium, roaring (Fire: ember, medium, roaring, fire). Torch/SapTorch: burn.
  Bow: draw, release. Effects: play.
  The old code built names like "se_attack_r" / "ne_idle" — map them to these (strip the direction; for the player
  "attack_r"/"attack_l" → attack_hack_* or attack_slash_* depending on the weapon's swing style; old "walk" → run
  where a creature has no walk clip). Always guard with `ModelRig.HasState`.
* Animation events (fired from the model child, forwarded to the root by `AnimEventRelay`):
  OnAttackChargeReady, OnAttackSwing, OnAttackHit, OnFootstep, OnWhirlwindHit — same receivers as before.
  The Editor tool re-adds them to the 3D clips at the same relative times as the old 2D clips.
* 2D-only components (YSort, SortingGroup users, sprite shadows, sprite layer followers, held-item sorting, sprite
  pixel helpers, 2D shadow lights, …): keep the class + file, empty the behaviour, and put `[Obsolete3D("why")]` on
  the class. The converter removes those components. If a class mixes logic and sprite drawing, keep the logic and
  replace the drawing.
* `Light2D` (URP 2D) → `Light` (point light, shadows on for fires). Ground-squashed light pools are not needed.
* SpriteRenderer-based effects (swing effects, hit effects, blood, fire, snow trail) → spawn the 3D effect prefabs
  (made by the converter from Assets/Models/Effects/*) or their models; keep the old public API of the effect scripts.
* UI (HUD, menus, tooltips, drag/drop) is screen-space and mostly unchanged. World-anchored UI (nameplates, damage
  popups, interact prompts, aim indicator, skill telegraph) projects world points with
  `Camera.main.WorldToScreenPoint(pos + Vector3.up * height)` or becomes a world-space quad/decal on the ground.
* Mouse aim: `Camera.ScreenToWorldPoint` → `Ground.ScreenToGround(cam, screenPos)`.
* Camera: perspective, pitched ~50°, yaw 0 (looks along +Z), follows the player; zoom changes distance/FOV instead of
  orthographicSize. Keep CameraShake/HitStop logic.

## Models (already in the project)
`Assets/Models/<Category>/<Asset>/<Asset>.fbx` + `<Asset>.json` manifest (clips, loop flags, contact frames).
Categories: Characters (Player, Skeleton), Creatures (Wolf, Boar, Deer, PolarBear), Environment (ScotsPine,
GreyAlder, IronOre, StoneOre, Stone, BlueBerryBush, HempPlant, LogPine, LogAlder, GroundTile_Snow/Ice/Grass),
Stations (Campfire, Furnace, Workbench, Travois, TargetDummy), Items (StoneAxe, StonePickaxe, IronSword, Shield, Bow,
Arrow, Torch, SapTorch, Stick, Rock, Sap, IronBar, IronStone, MeatRaw, MeatCooked, Leather, HempFibre, Burlap,
SmallBag, IronHelmet), Effects (SwingArc_Axe/Sword/Fist/Bow, HitSpark_Axe/Sword/Fist/Bow, BloodHit,
BloodDecal_Ground_A..D, SnowFootprint, Fire). Hand items: origin at grip, handle +Z, business end facing forward.

## Ownership (only edit files you own; read anything)
* Core/ — coordinator (do not edit; if you need a helper, add it in your own folder or as a new file Core/<Yours>.cs and say so)
* Worker "gameplay-A": Scripts/Combat/**, Scripts/Skills/**, Scripts/Items/**, Scripts/Crafting/**
* Worker "gameplay-B": Scripts/Entities/**, Scripts/Mechanics/**, Scripts/Simulation/**, Scripts/Camera/**, Scripts/Input/**, Scripts/State/**, Scripts/Stats/**, Scripts/Debug/**
* Worker "render": Scripts/Render/**
* Worker "audio": Scripts/Audio/**
* Worker "editor": Assets/Editor/** (new converter/build tools), Packages/manifest.json, ProjectSettings/*
If you need a signature change in a file you don't own: don't. Adapt on your side, and list the request in your final
report. If you must change a PUBLIC signature in your own files, keep the old overload working.

## Done means
* Every file you own is converted (no Rigidbody2D/Collider2D/Physics2D/SpriteRenderer-for-world/flipX/sorting left,
  except inside [Obsolete3D] stubs or UI Image code), syntax check passes, and you grepped every cross-file call.
* Final report (short): files changed, files turned into [Obsolete3D] stubs, any signature changes, anything the
  editor converter must do for your components (e.g. "Hurtbox needs a trigger CapsuleCollider on layer X"),
  open risks. No code pasted.
