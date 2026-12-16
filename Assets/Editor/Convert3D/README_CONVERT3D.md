# Fire Game 3D: model pipeline (Tools > Fire Game 3D)

The one-time 2D to 3D conversion is done. This folder now holds only the Blender to Unity pipeline.

## Automatic on every import (ModelImportRules.cs)
Every `.fbx` under `Assets/Models/<Category>/<Asset>/` is imported with these settings:
- **Scale:** 0.5, with the axis conversion baked in.
- **Rig:** Generic, with an avatar created from the model.
- **Clips:** takes are renamed from `Rig|clip` to `clip`.
- **Loop flags:** taken from the sibling `<Asset>.json` manifest (`clips[].loop`).
- **Animation events:** taken from the manifest (`clips[].events`: `function` plus `time`, where time is 0..1 of the clip).
  Examples: `OnAttackHit` at 0.76, `OnFootstep` at 0 and 0.5.
- **Unlisted takes:** a take that is not listed in the manifest is skipped.

## Menu
- **Reimport Models (scale, rig, clips, events):** re-applies the rules to every model, e.g. after editing a manifest.
- **Build Animator Controllers:** rebuilds `<Asset>.controller` with one state per clip.
  - It keeps the current controller's parameters, transitions and default state.
  - A new, non-looping clip gets an automatic return to the looping default state.
- **Remove Dead 2D Systems > Dry Run / Apply:** the one-time cleanup of 2D leftovers. It writes its report to `Logs/DeadSystemsCleanup.txt`. Once applied, you can delete `DeadSystemsCleanup.cs`.

## Adding an animation
1. In Blender, make the Action, give it a fake user, and export the FBX over the old one.
2. Add `{"name": "wave", "loop": false}` to the model's `.json` manifest. If the clip needs events, add `"events": [{"function": "OnAttackHit", "time": 0.5}]`.
3. Run **Reimport Models**, then **Build Animator Controllers**.
