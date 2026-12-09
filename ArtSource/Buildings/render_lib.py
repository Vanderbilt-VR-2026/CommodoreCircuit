import bpy, mathutils, math, os
def color_from_mat(m):
    if m.use_nodes:
        for n in m.node_tree.nodes:
            if n.type=='BSDF_PRINCIPLED':
                c=n.inputs['Base Color'].default_value; return (c[0],c[1],c[2],1)
    return tuple(m.diffuse_color)
def setup_scene(objs):
    for m in bpy.data.materials:
        try: m.diffuse_color=color_from_mat(m)
        except Exception: pass
    sc=bpy.context.scene
    sc.render.engine='BLENDER_WORKBENCH'
    sh=sc.display.shading; sh.light='STUDIO'; sh.color_type='TEXTURE'; sh.show_cavity=True; sh.cavity_type='BOTH'; sh.show_shadows=True
    sh.show_object_outline=True
    sc.world = sc.world or bpy.data.worlds.new("W")
    sc.render.resolution_x=900; sc.render.resolution_y=700; sc.render.film_transparent=False
    pts=[]
    for o in objs:
        pts+= [o.matrix_world@mathutils.Vector(c) for c in o.bound_box]
    mn=mathutils.Vector([min(p[i] for p in pts) for i in range(3)]); mx=mathutils.Vector([max(p[i] for p in pts) for i in range(3)])
    return (mn+mx)/2, (mx-mn).length
def render_views(center, size, out, angles=(35,215)):
    cam_d=bpy.data.cameras.new("C"); cam=bpy.data.objects.new("C",cam_d); bpy.context.scene.collection.objects.link(cam)
    bpy.context.scene.camera=cam; cam_d.lens=35
    files=[]
    for a in angles:
        r=math.radians(a); d=size*1.25
        cam.location=center+mathutils.Vector((math.cos(r)*d, math.sin(r)*d, d*0.45))
        dirv=center-cam.location; cam.rotation_euler=dirv.to_track_quat('-Z','Y').to_euler()
        f=f"{out}_{a}.png"; bpy.context.scene.render.filepath=f; bpy.ops.render.render(write_still=True); files.append(f)
    return files
