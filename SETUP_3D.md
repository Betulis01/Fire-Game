# Fire Game 3D: setup

This zip is an overlay. It contains only the files that are new or changed compared with your 2D project: 119 converted scripts, the 19 files of the editor converter tools, 116 model files (the FBXs plus their .json manifests) and 2 project settings. Together with your `Assets.zip` it makes the full 3D project. Your 2D project is not touched.

## 1. Create the project
1. In `C:\Dev\Projects\Fire-Game 3D\`, make a new folder `FireGame3D`.
2. Extract `Assets.zip` (the one you made) into `FireGame3D`. You should get `FireGame3D\Assets`, `FireGame3D\Packages` and `FireGame3D\ProjectSettings`.
3. Extract `FireGame3D_Overlay.zip` into `FireGame3D` as well. When Windows asks, choose **Replace the files in the destination**.

## 2. Open in Unity
4. In Unity Hub: **Add → Add project from disk**, pick `FireGame3D`, and open it with Unity **6000.4.11f1**. The first import takes a while.
5. If the Console shows compile errors, copy them to Claude. The code was only syntax-checked, never compiled against Unity, so a few errors are expected on the first open.

## 3. Convert (one click)
6. Once there are no compile errors: **Tools → Fire Game 3D → Run All Steps (1-4)**. This:
   - sets up the layers, the 3D physics layer collisions, and a URP 3D renderer;
   - reimports the models at half scale, with the animations named and looping correctly and your old animation events (attack hit, footsteps and so on) carried over;
   - builds an animator controller for each model;
   - converts every prefab to 3D (models, colliders, rigidbodies, lights, hand bones, effects) and builds `Assets/Scenes/Camp3D.unity` from `Camp.unity`.
7. Open `Assets/Scenes/Camp3D.unity` and press Play.

Details are in `Assets/Editor/Convert3D/README_CONVERT3D.md`. The conversion rules are in `CONVERSION.md`, and the known open points are in `INTEGRATION_NOTES.md`.

## Good to know
- Step 4 changes the prefabs **in place**. To redo a prefab, copy it back from the 2D project and delete its line in `ProjectSettings/FireGame3DConversion.txt`.
- These values are first guesses that need tuning in play mode: the camera's pitch and field of view, the light strength, the fire light intensity, and the positions of gear and stowed weapons on the player.
