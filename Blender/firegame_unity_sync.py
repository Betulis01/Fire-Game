bl_info = {
    "name": "Fire Game: Unity Sync",
    "author": "Fire Game 3D",
    "version": (1, 3, 0),
    "blender": (4, 2, 0),
    "location": "3D Viewport > Sidebar (N) > Fire Game",
    "description": "On every save, exports this .blend as a Unity-ready FBX (+ clip list) into the Unity project",
    "category": "Import-Export",
}

"""
Fire Game: Unity Sync
---------------------
Set the target once per .blend (Sidebar > Fire Game > Unity FBX), then just save (Ctrl+S):
  1. every action that has keys gets a Fake User (so Blender never throws an unused action away),
  2. the scene is exported as FBX with the game's settings (same as the original pipeline:
     -Z forward / Y up, baked space transform, no leaf bones, every action as its own take),
  3. the <Name>.json next to the FBX gets its clip list updated (name / loop / frames). Existing
     entries keep their other data. Unity only uses that list to accept takes and to seed the loop
     flag of a clip it hasn't seen yet; events and loop settings of existing clips stay owned by Unity.
Unity re-imports the FBX the next time its window gets focus.

If a .blend has no Unity FBX path (or the stored one no longer exists), the add-on looks for the
Unity project above the .blend (a folder with Assets/ and ProjectSettings/) and uses the FBX with
the same name under Assets/Models (Wolf.blend -> .../Wolf.fbx). The path it finds is stored in the
.blend. If nothing matches, saving shows a warning instead of silently not exporting.

"Turn 180" (per .blend): models built facing Blender -Y (the front view) are exported turned 180 deg
around Z, so their front faces Unity's +Z (transform.forward) with no rotation fix in game code.
The turn is baked into the mesh / bone data under the top object (Unity reuses a single top object as
the model root and prefabs override that root's rotation, so a turn stored there would be lost).
It is undone right after the export: the .blend keeps its own orientation.

Objects whose name starts with "_" are not exported (helpers, proxies).
Loop flag for a NEW clip: Action > "Cyclic Animation" (or the custom property fg_loop).
"""

import json
import os
import time

import math

import bpy
from bpy.app.handlers import persistent
from mathutils import Matrix
from bpy.props import BoolProperty, StringProperty


# ------------------------------------------------------------------------------------------- export
def _export_objects(scene):
    return [o for o in scene.objects
            if not o.name.startswith('_') and o.type in {'ARMATURE', 'MESH', 'EMPTY'}]


def _keyed(action):
    try:
        if len(action.fcurves):
            return True
    except AttributeError:
        pass
    try:  # Blender 4.4+ layered actions
        for layer in action.layers:
            for strip in layer.strips:
                for bag in strip.channelbags:
                    if len(bag.fcurves):
                        return True
    except AttributeError:
        pass
    return False


def protect_actions():
    for a in bpy.data.actions:
        if not a.use_fake_user and _keyed(a):
            a.use_fake_user = True


def _loop_of(action):
    if 'fg_loop' in action.keys():
        return bool(action['fg_loop'])
    return bool(getattr(action, 'use_cyclic', False))


def update_manifest(json_path, actions):
    man = {}
    if os.path.isfile(json_path):
        try:
            with open(json_path, 'r', encoding='utf-8') as f:
                man = json.load(f)
        except (OSError, ValueError):
            man = {}
    old = {c.get('name'): c for c in man.get('clips', []) if isinstance(c, dict)}
    clips = []
    for a in actions:
        c = dict(old.get(a.name, {}))
        c['name'] = a.name
        if a.name not in old:            # new clip: seed loop from Blender
            c['loop'] = _loop_of(a)
        c['frames'] = int(round(a.frame_range[1]))
        clips.append(c)
    man['clips'] = clips
    man['asset'] = man.get('asset') or os.path.splitext(os.path.basename(json_path))[0]
    man['synced_from_blender'] = time.strftime('%Y-%m-%d %H:%M:%S')
    with open(json_path, 'w', encoding='utf-8') as f:
        json.dump(man, f, indent=1)


def find_unity_project(start_dir):
    d = os.path.abspath(start_dir)
    for _ in range(8):
        if os.path.isdir(os.path.join(d, 'Assets')) and os.path.isdir(os.path.join(d, 'ProjectSettings')):
            return d
        parent = os.path.dirname(d)
        if parent == d:
            break
        d = parent
    return None


def find_fbx_by_name(blend=None):
    """FBX under <Unity project>/Assets/Models with the same name as the .blend. Returns (path, note)."""
    blend = blend or bpy.data.filepath
    if not blend:
        return None, "Save the .blend first"
    project = find_unity_project(os.path.dirname(blend))
    if project is None:
        return None, None   # not inside a Unity project: nothing to do, no warning
    name = os.path.splitext(os.path.basename(blend))[0].lower()
    hits = []
    for root, _dirs, files in os.walk(os.path.join(project, 'Assets', 'Models')):
        for f in files:
            if f.lower() == name + '.fbx':
                hits.append(os.path.join(root, f))
    if len(hits) == 1:
        return hits[0], None
    if not hits:
        return None, "No %s.fbx under Assets/Models - set the Unity FBX path in the Fire Game tab" % name
    return None, "Several %s.fbx under Assets/Models - pick one in the Fire Game tab" % name


def _stem(p):
    return os.path.splitext(os.path.basename(p))[0].lower()


def resolve_path(scene, blend=None):
    """The stored path if it still points into an existing folder, else the name-based match (stored)."""
    path = bpy.path.abspath(scene.fg_unity_fbx).strip()
    if path and os.path.isdir(os.path.dirname(path)):
        return path, None
    found, note = find_fbx_by_name(blend)
    if found:
        scene.fg_unity_fbx = found
        return found, None
    if path:
        return None, "Unity FBX folder not found: %s" % os.path.dirname(path)
    return None, note


# exact 180 deg turn around Z (no float noise: it only flips the signs of x and y)
SPIN = Matrix(((-1.0, 0.0, 0.0, 0.0), (0.0, -1.0, 0.0, 0.0), (0.0, 0.0, 1.0, 0.0), (0.0, 0.0, 0.0, 1.0)))


def _turn(objs):
    """Turn the export 180 deg around Z. Returns what _unturn needs to put everything back."""
    roots = [o for o in objs if o.parent is None or o.parent not in objs]
    undo = {'data': [], 'basis': []}
    if len(roots) == 1:
        # Single top object: Unity makes it the model root, so turn its DATA, not its transform.
        # The data is swapped for a turned copy (the original is never modified, so no rounding drift).
        root = roots[0]
        if root.type in {'MESH', 'ARMATURE'}:
            original = root.data
            name = original.name
            copy = original.copy()
            original.name = name + "__fg_original"
            copy.name = name
            copy.transform(SPIN)
            root.data = copy
            undo['data'].append((root, original, copy, name))
        rw = root.matrix_world
        spin_w = rw @ SPIN @ rw.inverted()
        for ch in root.children:
            if ch not in objs or ch.parent_type == 'BONE':
                continue                      # bone-parented objects follow the (turned) bones
            undo['basis'].append((ch, ch.matrix_basis.copy()))
            ch.matrix_world = spin_w @ ch.matrix_world
    else:
        # Several top objects: Unity adds its own root above them, so turning their transforms is kept.
        for r in roots:
            undo['basis'].append((r, r.matrix_basis.copy()))
            r.matrix_world = SPIN @ r.matrix_world
    return undo


def _unturn(undo):
    for obj, original, copy, name in undo['data']:
        obj.data = original
        coll = bpy.data.armatures if obj.type == 'ARMATURE' else bpy.data.meshes
        coll.remove(copy)
        original.name = name
    for o, basis in undo['basis']:
        o.matrix_basis = basis


def export_to_unity(context):
    scene = context.scene
    path, note = resolve_path(scene)
    if not path:
        return False, note or "No Unity FBX path set"
    if not path.lower().endswith('.fbx'):
        return False, "Unity FBX path must end in .fbx"
    folder = os.path.dirname(path)
    if not os.path.isdir(folder):
        return False, "Folder not found: " + folder

    protect_actions()
    objs = _export_objects(scene)
    if not objs:
        return False, "Nothing to export"

    view_layer = context.view_layer
    turned = None   # undo info for "Turn 180"
    prev_sel = [o for o in scene.objects if o.select_get()]
    prev_active = view_layer.objects.active
    prev_mode = context.mode
    unhidden = []
    try:
        if prev_mode != 'OBJECT' and prev_active is not None:
            bpy.ops.object.mode_set(mode='OBJECT')
        for o in scene.objects:
            o.select_set(False)
        for o in objs:
            if o.visible_get():
                o.select_set(True)
            else:  # hidden objects are skipped by the exporter selection; unhide temporarily
                o.hide_set(False)
                unhidden.append(o)
                o.select_set(True)
        if scene.fg_unity_turn180:
            turned = _turn(objs)
            view_layer.update()
        actions = [a for a in bpy.data.actions if a.use_fake_user or a.users]
        has_anim = any(o.type == 'ARMATURE' for o in objs) and bool(actions)
        bpy.ops.export_scene.fbx(
            filepath=path,
            use_selection=True,
            object_types={'ARMATURE', 'MESH', 'EMPTY'},
            apply_unit_scale=True,
            apply_scale_options='FBX_SCALE_ALL',
            axis_forward='-Z', axis_up='Y',
            bake_space_transform=True,
            use_mesh_modifiers=True,
            mesh_smooth_type='FACE',
            use_armature_deform_only=False,
            add_leaf_bones=False,
            primary_bone_axis='Y', secondary_bone_axis='X',
            bake_anim=has_anim,
            bake_anim_use_all_bones=True,
            bake_anim_use_nla_strips=False,
            bake_anim_use_all_actions=True,
            bake_anim_force_startend_keying=True,
            bake_anim_step=1.0,
            bake_anim_simplify_factor=0.0,
            path_mode='COPY', embed_textures=True,
        )
        if has_anim:
            update_manifest(os.path.splitext(path)[0] + '.json',
                            [a for a in actions if _keyed(a)])
    except Exception as e:  # never break saving
        return False, "Export failed: %s" % e
    finally:
        if turned:
            _unturn(turned)
            view_layer.update()
        for o in scene.objects:
            o.select_set(o in prev_sel)
        for o in unhidden:
            o.hide_set(True)
        if prev_active is not None:
            view_layer.objects.active = prev_active
            mode = {'POSE': 'POSE', 'EDIT_MESH': 'EDIT', 'EDIT_ARMATURE': 'EDIT'}.get(prev_mode)
            if mode:
                try:
                    bpy.ops.object.mode_set(mode=mode)
                except Exception:
                    pass
    return True, "Exported %s at %s" % (os.path.basename(path), time.strftime('%H:%M:%S'))


# ------------------------------------------------------------------------------------------- handlers
_status = {}


@persistent
def _on_save_pre(*args):
    protect_actions()
    scene = getattr(bpy.context, 'scene', None)
    if scene is None or not scene.fg_unity_auto:
        return
    target = args[0] if args and isinstance(args[0], str) and args[0] else bpy.data.filepath
    try:
        current = bpy.data.filepath
        saving_as = bool(current) and os.path.normcase(os.path.abspath(target)) != os.path.normcase(os.path.abspath(current))
        stored = scene.fg_unity_fbx.strip()
        # "Save As" to a new name must not keep exporting over the original's FBX (Wolf -> Fox).
        if saving_as and stored and _stem(stored) != _stem(target):
            scene.fg_unity_fbx = ''
        resolve_path(scene, target)   # a path found by name gets saved into this .blend
    except Exception:
        pass


@persistent
def _on_save_post(*_args):
    ctx = bpy.context
    scene = getattr(ctx, 'scene', None)
    if scene is None or not scene.fg_unity_auto:
        return
    if not scene.fg_unity_fbx and find_unity_project(os.path.dirname(bpy.data.filepath or '.')) is None:
        return   # a .blend outside any Unity project (and no path set): not ours, stay quiet
    ok, msg = export_to_unity(ctx)
    _status[scene.name] = msg
    print("[Fire Game Unity Sync]", msg)
    if not ok:
        def warn(self, _c):
            self.layout.label(text=msg)
        if not bpy.app.background and getattr(ctx, 'window', None) is not None:   # no popup when headless
            try:
                ctx.window_manager.popup_menu(warn, title="Not exported to Unity", icon='ERROR')
            except Exception:
                pass


# ------------------------------------------------------------------------------------------- UI
class FG_OT_export_unity(bpy.types.Operator):
    bl_idname = "firegame.export_unity"
    bl_label = "Export to Unity now"
    bl_description = "Export the FBX (and clip list) to the Unity project without saving the .blend"

    def execute(self, context):
        ok, msg = export_to_unity(context)
        _status[context.scene.name] = msg
        self.report({'INFO'} if ok else {'ERROR'}, msg)
        return {'FINISHED'} if ok else {'CANCELLED'}


class FG_OT_find_fbx(bpy.types.Operator):
    bl_idname = "firegame.find_unity_fbx"
    bl_label = "Find by name"
    bl_description = "Look for the FBX with this .blend's name under the Unity project's Assets/Models"

    def execute(self, context):
        found, note = find_fbx_by_name()
        if found:
            context.scene.fg_unity_fbx = found
            self.report({'INFO'}, "Unity FBX: " + found)
            return {'FINISHED'}
        self.report({'WARNING'}, note or "This .blend is not inside a Unity project")
        return {'CANCELLED'}


class FG_PT_unity_sync(bpy.types.Panel):
    bl_label = "Unity Sync"
    bl_space_type = 'VIEW_3D'
    bl_region_type = 'UI'
    bl_category = "Fire Game"

    def draw(self, context):
        sc = context.scene
        col = self.layout.column()
        col.prop(sc, "fg_unity_fbx", text="Unity FBX")
        path = bpy.path.abspath(sc.fg_unity_fbx).strip()
        if not path:
            col.label(text="No Unity path: saving won't export", icon='ERROR')
        elif not os.path.isdir(os.path.dirname(path)):
            col.label(text="Unity folder not found", icon='ERROR')
        col.operator(FG_OT_find_fbx.bl_idname, icon='VIEWZOOM')
        col.prop(sc, "fg_unity_auto", text="Export on save (Ctrl+S)")
        col.prop(sc, "fg_unity_turn180", text="Turn 180° (front faces Unity +Z)")
        col.operator(FG_OT_export_unity.bl_idname, icon='EXPORT')
        msg = _status.get(sc.name)
        if msg:
            col.label(text=msg, icon='INFO')
        box = col.box()
        box.label(text="New clip: new Action, give it a name,")
        box.label(text="tick Cyclic Animation if it loops, save.")
        box.label(text="Events: Unity > FBX Inspector > Animation.")


classes = (FG_OT_export_unity, FG_OT_find_fbx, FG_PT_unity_sync)


def register():
    bpy.types.Scene.fg_unity_fbx = StringProperty(
        name="Unity FBX", subtype='FILE_PATH',
        description="FBX file inside the Unity project's Assets folder that this .blend exports to")
    bpy.types.Scene.fg_unity_auto = BoolProperty(
        name="Export on save", default=True,
        description="Export the FBX to Unity every time this .blend is saved")
    bpy.types.Scene.fg_unity_turn180 = BoolProperty(
        name="Turn 180", default=False,
        description="Export turned 180 degrees around Z, for models whose front faces Blender -Y "
                    "(the front view), so they face Unity's +Z / transform.forward")
    for c in classes:
        bpy.utils.register_class(c)
    if _on_save_pre not in bpy.app.handlers.save_pre:
        bpy.app.handlers.save_pre.append(_on_save_pre)
    if _on_save_post not in bpy.app.handlers.save_post:
        bpy.app.handlers.save_post.append(_on_save_post)


def unregister():
    for h, lst in ((_on_save_pre, bpy.app.handlers.save_pre), (_on_save_post, bpy.app.handlers.save_post)):
        if h in lst:
            lst.remove(h)
    for c in reversed(classes):
        bpy.utils.unregister_class(c)
    del bpy.types.Scene.fg_unity_fbx
    del bpy.types.Scene.fg_unity_auto
    del bpy.types.Scene.fg_unity_turn180


if __name__ == "__main__":
    register()
