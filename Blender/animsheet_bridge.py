# AnimSheet Bridge — Designed by Nadhim Al.riyami
# Renders a character's actions from the scene camera (1, 4 or 8 directions), with optional
# normal-map, mask and shadow passes, then packs and publishes them for Unity with AnimSheet.

bl_info = {
    "name": "AnimSheet Bridge",
    "author": "Nadhim Al.riyami",
    "version": (1, 0, 0),
    "blender": (3, 6, 0),
    "location": "View3D > Sidebar > AnimSheet",
    "description": "Render animations to sprites and publish Unity sprite sheets with AnimSheet",
    "category": "Render",
}

import bpy, os, math, json, subprocess, shutil
from mathutils import Matrix, Vector
from bpy.props import (StringProperty, BoolProperty, IntProperty, FloatProperty, EnumProperty,
                       PointerProperty, CollectionProperty)
from bpy_extras.object_utils import world_to_camera_view

DIR4 = ["S", "W", "N", "E"]
DIR8 = ["S", "SW", "W", "NW", "N", "NE", "E", "SE"]


# ---------------------------------------------------------------------------------------------- settings

class ASB_Prefs(bpy.types.AddonPreferences):
    bl_idname = __name__
    exe: StringProperty(name="AnimSheet.exe", subtype='FILE_PATH', default=r"D:\My Apps\AnimSheet\AnimSheet.exe")

    def draw(self, context):
        self.layout.prop(self, "exe")


class ASB_Action(bpy.types.PropertyGroup):
    name: StringProperty()
    use: BoolProperty(name="", default=True)
    loop: BoolProperty(name="Loop", default=True, description="Off for one-shot clips (attack, death)")


class ASB_Settings(bpy.types.PropertyGroup):
    target: PointerProperty(name="Character", type=bpy.types.Object,
                            description="Object whose actions are rendered (usually the armature). Its whole hierarchy is turned for directions")
    actions: CollectionProperty(type=ASB_Action)
    action_index: IntProperty()
    directions: EnumProperty(name="Directions", items=[('1', "1", "Camera view only"), ('4', "4", "S, W, N, E"), ('8', "8", "S, SW, W, NW, N, NE, E, SE")], default='8')
    start_angle: FloatProperty(name="Start angle", default=0.0, subtype='ANGLE', description="Turn of the first direction (S) relative to the character's current facing")
    clockwise: BoolProperty(name="Clockwise", default=False, description="Direction order turns the character clockwise (seen from above)")
    frame_step: IntProperty(name="Every Nth frame", default=1, min=1, max=16)
    render_dir: StringProperty(name="Render folder", subtype='DIR_PATH', default="//AnimSheet_Renders")
    clean: BoolProperty(name="Clear old renders", default=True, description="Delete this character's previous render folder first")

    pass_normal: BoolProperty(name="Normal map", default=True, description="Camera-space normal map per frame, packed with the sheet for URP 2D lights")
    pass_mask: BoolProperty(name="Mask", default=False, description="White silhouette sheet (outlines, hit flash, masks)")
    pass_shadow: BoolProperty(name="Shadow", default=False, description="Ground shadow only, on its own sheet (Cycles: uses a temporary shadow catcher)")

    # Unity / AnimSheet
    out_dir: StringProperty(name="Unity folder", subtype='DIR_PATH', default="", description="Folder inside your Unity project's Assets")
    sheet_name: StringProperty(name="Sheet name", default="", description="Empty = character name")
    ppu: IntProperty(name="Pixels per unit", default=100, min=1, max=10000)
    filter: EnumProperty(name="Filter", items=[('point', "Point (pixel art)", ""), ('bilinear', "Bilinear", ""), ('trilinear', "Trilinear", "")], default='bilinear')
    pivot: EnumProperty(name="Pivot", items=[('origin', "Character origin", "Where the character's origin lands in the frame — the feet stay planted"), ('bottom', "Bottom centre", ""), ('center', "Centre", "")], default='origin')
    fps: IntProperty(name="FPS", default=0, min=0, max=240, description="0 = scene frame rate ÷ frame step")
    pingpong: BoolProperty(name="Ping-pong", default=False)
    controller: BoolProperty(name="Animator Controller", default=True)
    physics: EnumProperty(name="Collider", items=[('none', "Unity default", ""), ('convex', "Convex", ""), ('tight', "Tight (follows the shape)", "")], default='tight')
    physics_detail: FloatProperty(name="Collider detail", default=1.5, min=0.25, max=8.0, description="Max distance (px) the collider may cut from the edge")
    layout: EnumProperty(name="Layout", items=[('packed', "Packed", "Smallest sheet"), ('grid', "Grid", "Equal cells in order")], default='packed')
    max_size: EnumProperty(name="Max size", items=[('auto', "Auto", "Smallest standard size")] + [(str(v), str(v), "") for v in (1024, 2048, 4096, 8192, 16384)], default='auto')
    padding: IntProperty(name="Padding", default=2, min=0, max=64)
    per_clip: BoolProperty(name="One sheet per clip", default=False, description="Each action / direction gets its own sheet")
    open_after: BoolProperty(name="Open in AnimSheet after publishing", default=False)


# ---------------------------------------------------------------------------------------------- helpers

def exe_path():
    p = bpy.context.preferences.addons[__name__].preferences.exe
    return bpy.path.abspath(p)


def hierarchy_root(o):
    while o.parent is not None:
        o = o.parent
    return o


def all_children(o):
    out = [o]
    for c in o.children:
        out += all_children(c)
    return out


def safe(n):
    return "".join(ch if ch.isalnum() or ch in "-_ " else "_" for ch in n).strip() or "clip"


def node_mat(name, build):
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    build(nt)
    return m


def emission_out(nt, color_socket=None, color=(1, 1, 1, 1)):
    em = nt.nodes.new("ShaderNodeEmission")
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    if color_socket is not None:
        nt.links.new(color_socket, em.inputs["Color"])
    else:
        em.inputs["Color"].default_value = color
    nt.links.new(em.outputs[0], out.inputs["Surface"])


def normal_material(cam):
    """World normal → camera axes (X right, Y up, Z toward the viewer) → 0..1 colour, the layout Unity 2D lights expect."""
    mw = cam.matrix_world.to_3x3().normalized()
    axes = [mw.col[0], mw.col[1], mw.col[2]]   # camera right, up, back (toward the viewer)

    def build(nt):
        geo = nt.nodes.new("ShaderNodeNewGeometry")
        comb = nt.nodes.new("ShaderNodeCombineXYZ")
        for i, a in enumerate(axes):
            d = nt.nodes.new("ShaderNodeVectorMath"); d.operation = 'DOT_PRODUCT'
            nt.links.new(geo.outputs["Normal"], d.inputs[0]); d.inputs[1].default_value = a
            nt.links.new(d.outputs["Value"], comb.inputs[i])
        ma = nt.nodes.new("ShaderNodeVectorMath"); ma.operation = 'MULTIPLY_ADD'
        nt.links.new(comb.outputs[0], ma.inputs[0]); ma.inputs[1].default_value = (0.5, 0.5, 0.5); ma.inputs[2].default_value = (0.5, 0.5, 0.5)
        emission_out(nt, ma.outputs[0])
    return node_mat("ASB_Normal", build)


def mask_material():
    return node_mat("ASB_Mask", lambda nt: emission_out(nt))


class RenderState:
    """Remembers what the bridge changes so it can be put back."""
    def __init__(self, scene):
        r = scene.render
        self.scene = scene
        self.frame = scene.frame_current
        self.filepath = r.filepath
        self.film = r.film_transparent
        self.fmt = (r.image_settings.file_format, r.image_settings.color_mode, r.image_settings.color_depth)
        self.view = (scene.view_settings.view_transform, scene.view_settings.look, scene.view_settings.exposure, scene.view_settings.gamma)
        self.bloom = getattr(scene.eevee, "use_bloom", None) if hasattr(scene, "eevee") else None
        self.override = bpy.context.view_layer.material_override

    def restore(self):
        s = self.scene; r = s.render
        s.frame_set(self.frame)
        r.filepath = self.filepath; r.film_transparent = self.film
        r.image_settings.file_format, r.image_settings.color_mode, r.image_settings.color_depth = self.fmt
        self.view_back()
        if self.bloom is not None:
            s.eevee.use_bloom = self.bloom
        bpy.context.view_layer.material_override = self.override

    def view_back(self):
        vs = self.scene.view_settings
        try:
            vs.view_transform = self.view[0]; vs.look = self.view[1]
        except Exception:
            pass
        vs.exposure = self.view[2]; vs.gamma = self.view[3]
        if self.bloom is not None:
            self.scene.eevee.use_bloom = self.bloom


def set_view(scene, raw):
    """Flat output for data passes: Raw (normals stay linear) or Standard (white mask stays white), no look, exposure or bloom."""
    vs = scene.view_settings
    vs.exposure = 0.0; vs.gamma = 1.0
    if hasattr(scene, "eevee") and hasattr(scene.eevee, "use_bloom"):
        scene.eevee.use_bloom = False
    names = [i.identifier for i in vs.bl_rna.properties['view_transform'].enum_items]
    want = ("Raw" if raw else "Standard")
    if want in names:
        vs.view_transform = want
    try:
        vs.look = 'None'
    except Exception:
        pass


# ---------------------------------------------------------------------------------------------- operators

class ASB_OT_refresh(bpy.types.Operator):
    bl_idname = "animsheet.refresh_actions"
    bl_label = "Refresh actions"
    bl_description = "List every action in the file (keeps your ticks)"

    def execute(self, context):
        st = context.scene.animsheet
        old = {a.name: (a.use, a.loop) for a in st.actions}
        st.actions.clear()
        for act in sorted(bpy.data.actions, key=lambda a: a.name.lower()):
            it = st.actions.add(); it.name = act.name
            if act.name in old:
                it.use, it.loop = old[act.name]
            else:
                low = act.name.lower()
                it.loop = not any(k in low for k in ("death", "die", "attack", "hit", "jump", "cast"))
        return {'FINISHED'}


class ASB_OT_publish(bpy.types.Operator):
    bl_idname = "animsheet.publish"
    bl_label = "Render & publish"
    bl_description = "Render the ticked actions from the scene camera, then pack and publish them with AnimSheet"
    only_render: BoolProperty(default=False)

    def execute(self, context):
        scene = context.scene; st = scene.animsheet
        cam = scene.camera; tgt = st.target
        if cam is None:
            self.report({'ERROR'}, "The scene has no camera"); return {'CANCELLED'}
        if tgt is None:
            self.report({'ERROR'}, "Pick the character first"); return {'CANCELLED'}
        acts = [a for a in st.actions if a.use and a.name in bpy.data.actions]
        if not acts:
            self.report({'ERROR'}, "Tick at least one action (Refresh actions first)"); return {'CANCELLED'}
        exe = exe_path()
        if not self.only_render and not os.path.isfile(exe):
            self.report({'ERROR'}, "AnimSheet.exe not found — set its path in the add-on preferences"); return {'CANCELLED'}
        if not self.only_render and not st.out_dir:
            self.report({'ERROR'}, "Choose the Unity folder"); return {'CANCELLED'}

        name = safe(st.sheet_name or tgt.name)
        root_dir = os.path.join(bpy.path.abspath(st.render_dir), name)
        if st.clean and os.path.isdir(root_dir):
            shutil.rmtree(root_dir, ignore_errors=True)
        os.makedirs(root_dir, exist_ok=True)

        n = int(st.directions)
        dnames = [""] if n == 1 else (DIR4 if n == 4 else DIR8)
        shadow = st.pass_shadow and scene.render.engine == 'CYCLES'
        if st.pass_shadow and not shadow:
            self.report({'WARNING'}, "Shadow pass needs Cycles — skipped")

        state = RenderState(scene)
        root = hierarchy_root(tgt)
        root_mw = root.matrix_world.copy(); root_parent = root.parent
        had_anim = tgt.animation_data is not None
        old_action = tgt.animation_data.action if had_anim else None
        if not had_anim:
            tgt.animation_data_create()
        pivot_obj = bpy.data.objects.new("ASB_Pivot", None)
        scene.collection.objects.link(pivot_obj)
        pivot_obj.location = tgt.matrix_world.translation.copy()
        catcher = None
        hidden = []
        clips, once = [], []
        px = py = None
        frames_total = sum(len(range(int(bpy.data.actions[a.name].frame_range[0]), int(bpy.data.actions[a.name].frame_range[1]) + 1, st.frame_step)) for a in acts) * n
        passes = ["color"] + (["normal"] if st.pass_normal else []) + (["mask"] if st.pass_mask else []) + (["shadow"] if shadow else [])
        wm = context.window_manager; wm.progress_begin(0, max(1, frames_total * len(passes)))
        done = 0
        try:
            r = scene.render
            r.film_transparent = True
            r.image_settings.file_format = 'PNG'; r.image_settings.color_mode = 'RGBA'; r.image_settings.color_depth = '8'
            bpy.context.view_layer.update()
            root.parent = pivot_obj
            root.matrix_parent_inverse = pivot_obj.matrix_world.inverted()
            nmat = normal_material(cam) if st.pass_normal else None
            mmat = mask_material() if st.pass_mask else None
            for a in acts:
                act = bpy.data.actions[a.name]
                tgt.animation_data.action = act
                f0, f1 = int(act.frame_range[0]), int(act.frame_range[1])
                for d in range(n):
                    ang = st.start_angle + (2 * math.pi * d / n) * (-1 if st.clockwise else 1)
                    pivot_obj.rotation_euler = (0, 0, ang)
                    clip = safe(a.name) + ("_" + dnames[d] if n > 1 else "")
                    clips.append(clip)
                    if not a.loop:
                        once.append(clip)
                    for ps in passes:
                        if ps == "color":
                            folder = os.path.join(root_dir, "color", clip); suffix = ""
                            bpy.context.view_layer.material_override = state.override; state.view_back()
                        elif ps == "normal":
                            folder = os.path.join(root_dir, "color", clip); suffix = "_n"
                            bpy.context.view_layer.material_override = nmat; set_view(scene, True)
                        elif ps == "mask":
                            folder = os.path.join(root_dir, "mask", clip); suffix = ""
                            bpy.context.view_layer.material_override = mmat; set_view(scene, False)
                        else:
                            folder = os.path.join(root_dir, "shadow", clip); suffix = ""
                            bpy.context.view_layer.material_override = state.override; state.view_back()
                            if catcher is None:
                                catcher, hidden = self.make_catcher(scene, root)
                        os.makedirs(folder, exist_ok=True)
                        if ps == "shadow":
                            for o in hidden: o.visible_camera = False
                            catcher.hide_render = False
                        elif catcher is not None:
                            for o in hidden: o.visible_camera = True
                            catcher.hide_render = True
                        for i, f in enumerate(range(f0, f1 + 1, st.frame_step)):
                            scene.frame_set(f)
                            if px is None:
                                c = world_to_camera_view(scene, cam, tgt.matrix_world.translation)
                                px, py = float(c.x), float(c.y)
                            r.filepath = os.path.join(folder, "%s_%04d%s.png" % (clip, i + 1, suffix))
                            bpy.ops.render.render(write_still=True)
                            done += 1; wm.progress_update(done)
        except Exception as ex:
            self.report({'ERROR'}, "Render failed: %s" % ex)
            return {'CANCELLED'}
        finally:
            wm.progress_end()
            root.parent = root_parent
            root.matrix_world = root_mw
            bpy.data.objects.remove(pivot_obj, do_unlink=True)
            if catcher is not None:
                for o in hidden: o.visible_camera = True
                bpy.data.objects.remove(catcher, do_unlink=True)
            tgt.animation_data.action = old_action
            if not had_anim and old_action is None:
                tgt.animation_data_clear()
            state.restore()

        if self.only_render:
            self.report({'INFO'}, "Rendered %d clips to %s" % (len(clips), root_dir)); return {'FINISHED'}

        if st.pivot == 'bottom':
            px, py = 0.5, 0.0
        elif st.pivot == 'center':
            px, py = 0.5, 0.5
        fps = st.fps or max(1, round(scene.render.fps / scene.render.fps_base / st.frame_step))
        msgs = []
        for kind in ["color"] + (["mask"] if st.pass_mask else []) + (["shadow"] if shadow else []):
            dirs = [os.path.join(root_dir, kind, c) for c in clips if os.path.isdir(os.path.join(root_dir, kind, c))]
            sheet = name if kind == "color" else name + "_" + kind
            args = [exe, "--pack"] + dirs + [
                "--out", bpy.path.abspath(st.out_dir), "--name", sheet, "--engine", "unity",
                "--fps", str(fps), "--ppu", str(st.ppu), "--filter", st.filter, "--layout", st.layout,
                "--max", st.max_size, "--padding", str(st.padding),
                "--pivot-x", "%.5f" % px, "--pivot-y", "%.5f" % py, "--json"]
            if kind == "color":
                args += ["--physics", st.physics, "--physics-detail", "%.2f" % st.physics_detail]
                args += [] if st.pass_normal else ["--no-normals"]
                args += ["--project", os.path.join(root_dir, name + ".animsheet")]
            else:
                args += ["--physics", "none", "--no-normals"]
            if once: args += ["--once", ",".join(once)]
            if st.pingpong: args.append("--pingpong")
            if not st.controller: args.append("--no-controller")
            if st.per_clip: args.append("--per-folder")
            try:
                res = subprocess.run(args, capture_output=True, text=True, timeout=3600, creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
            except Exception as ex:
                self.report({'ERROR'}, "AnimSheet could not run: %s" % ex); return {'CANCELLED'}
            line = [l for l in res.stdout.splitlines() if l.strip().startswith("{")]
            ok = res.returncode == 0
            info = ""
            if line:
                try:
                    j = json.loads(line[-1]); rr = j.get("results", [{}])
                    if rr: info = "%s sprites, %s sheet(s) %s" % (rr[0].get("sprites"), rr[0].get("sheets"), rr[0].get("message", ""))
                except Exception:
                    pass
            if not ok:
                self.report({'ERROR'}, "AnimSheet (%s) failed: %s" % (kind, (res.stdout + res.stderr).strip()[-300:])); return {'CANCELLED'}
            msgs.append("%s: %s" % (sheet, info))
        self.report({'INFO'}, "Published to Unity — " + " · ".join(msgs))
        if st.open_after:
            subprocess.Popen([exe, os.path.join(root_dir, name + ".animsheet")])
        return {'FINISHED'}

    def make_catcher(self, scene, root):
        objs = [o for o in all_children(root) if o.type in {'MESH', 'CURVE', 'SURFACE', 'META', 'FONT'}]
        zmin = min((min((o.matrix_world @ Vector(c)).z for c in o.bound_box) for o in objs), default=0.0)
        bpy.ops.mesh.primitive_plane_add(size=200, location=(root.matrix_world.translation.x, root.matrix_world.translation.y, zmin))
        p = bpy.context.active_object; p.name = "ASB_ShadowCatcher"
        p.is_shadow_catcher = True
        p.hide_render = True
        return p, objs


class ASB_UL_actions(bpy.types.UIList):
    def draw_item(self, context, layout, data, item, icon, active_data, active_propname, index):
        row = layout.row(align=True)
        row.prop(item, "use")
        row.label(text=item.name, icon='ACTION')
        row.prop(item, "loop", text="", icon='FILE_REFRESH' if item.loop else 'FORWARD', toggle=True)


# ---------------------------------------------------------------------------------------------- panels

class ASB_PT_main(bpy.types.Panel):
    bl_label = "AnimSheet Bridge"
    bl_space_type = 'VIEW_3D'; bl_region_type = 'UI'; bl_category = "AnimSheet"

    def draw(self, context):
        st = context.scene.animsheet; L = self.layout
        L.prop(st, "target")
        row = L.row(); row.label(text="Actions"); row.operator("animsheet.refresh_actions", text="", icon='FILE_REFRESH')
        L.template_list("ASB_UL_actions", "", st, "actions", st, "action_index", rows=4)
        b = L.box(); b.label(text="Directions (scene camera)", icon='CAMERA_DATA')
        b.row().prop(st, "directions", expand=True)
        if st.directions != '1':
            b.prop(st, "start_angle"); b.prop(st, "clockwise")
        b.prop(st, "frame_step")
        b = L.box(); b.label(text="Passes", icon='RENDERLAYERS')
        r = b.row(); r.prop(st, "pass_normal"); r.prop(st, "pass_mask"); r.prop(st, "pass_shadow")
        b.prop(st, "render_dir"); b.prop(st, "clean")
        L.separator()
        col = L.column(align=True)
        op = col.operator("animsheet.publish", text="Render & Publish to Unity", icon='EXPORT'); op.only_render = False
        op = col.operator("animsheet.publish", text="Render only", icon='RENDER_ANIMATION'); op.only_render = True


class ASB_PT_unity(bpy.types.Panel):
    bl_label = "Unity export"
    bl_space_type = 'VIEW_3D'; bl_region_type = 'UI'; bl_category = "AnimSheet"; bl_parent_id = "ASB_PT_main"

    def draw(self, context):
        st = context.scene.animsheet; L = self.layout
        L.prop(st, "out_dir"); L.prop(st, "sheet_name")
        L.prop(st, "ppu"); L.prop(st, "filter"); L.prop(st, "pivot")
        r = L.row(); r.prop(st, "fps"); r.prop(st, "pingpong")
        L.prop(st, "controller")
        L.prop(st, "physics")
        if st.physics == 'tight':
            L.prop(st, "physics_detail")
        L.prop(st, "layout"); L.prop(st, "max_size"); L.prop(st, "padding"); L.prop(st, "per_clip")
        L.prop(st, "open_after")


classes = (ASB_Prefs, ASB_Action, ASB_Settings, ASB_OT_refresh, ASB_OT_publish, ASB_UL_actions, ASB_PT_main, ASB_PT_unity)


def register():
    for c in classes:
        bpy.utils.register_class(c)
    bpy.types.Scene.animsheet = PointerProperty(type=ASB_Settings)


def unregister():
    del bpy.types.Scene.animsheet
    for c in reversed(classes):
        bpy.utils.unregister_class(c)


if __name__ == "__main__":
    register()
