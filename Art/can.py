from pathlib import Path
import bpy as b, sys, math, struct
from mathutils import Vector
from math import sin,cos,pi
out=Path(__file__).parent
gray='gray' in sys.argv
b.ops.wm.read_factory_settings(use_empty=True)
sc=b.context.scene
sc.render.engine='CYCLES'
sc.cycles.samples=6 if gray else 16
sc.cycles.use_denoising=True
sc.render.film_transparent=True
sc.render.resolution_percentage=100
sc.view_settings.view_transform='Standard'
sc.world=b.data.worlds.new('Studio')
sc.world.color=(.32,.34,.41)
sc.unit_settings.system='METRIC'
b.context.preferences.filepaths.save_version=0
def mat(name,rgb,metal,rough):
    m=b.data.materials.new(name)
    m.use_nodes=True
    p=m.node_tree.nodes.get('Principled BSDF')
    p.inputs['Base Color'].default_value=(*rgb,1)
    p.inputs['Metallic'].default_value=metal
    p.inputs['Roughness'].default_value=rough
    return m
mats=[mat('Wrap',(.5,.5,.5),.09,.38),mat('Brushed aluminium',(.59,.62,.7),.82,.25),
      mat('Blackberry',(.019,.012,.044),.2,.34),mat('Wet pigment',(1,.012,.14),.08,.24),
      mat('Porcelain',(.94,.88,.67),0,.36)]
if not gray:
    nodes=mats[0].node_tree
    tex=nodes.nodes.new('ShaderNodeTexImage')
    tex.image=b.data.images.load(str(out/'Wrap.png'))
    tex.image.pack()
    nodes.links.new(tex.outputs['Color'],nodes.nodes.get('Principled BSDF').inputs['Base Color'])
parts=[]
def lathe(name,role,profile,n=64,ribs=0):
    vertices=[]; faces=[]; uvs=[]
    for j,(r,z) in enumerate(profile):
        for i in range(n):
            a=2*pi*(i/n-.5)
            rr=(r+(.32*cos(a*ribs) if ribs and 2<=j<=4 else 0))*.001
            vertices.append((sin(a)*rr,-cos(a)*rr,z*.001))
            if j:
                k=(j-1)*n+i; l=(j-1)*n+(i+1)%n
                faces.append((k,l,l+n,k+n))
                uvs.append([(u,(h+76)/152) for u,h in [(i/n,profile[j-1][1]),((i+1)/n,profile[j-1][1]),((i+1)/n,z),(i/n,z)]])
    faces.extend([tuple(reversed(range(n))),tuple(range(len(vertices)-n,len(vertices)))])
    mesh=b.data.meshes.new(name)
    mesh.from_pydata(vertices,[],faces)
    mesh.update()
    uv=mesh.uv_layers.new()
    for f,coords in zip(mesh.polygons,uvs):
        f.use_smooth=True
        for l,co in zip(f.loop_indices,coords): uv.data[l].uv=co
    obj=b.data.objects.new(name,mesh)
    sc.collection.objects.link(obj)
    mesh.materials.append(mats[0 if gray else role])
    parts.append((obj,role))
    return obj
lathe('Enamel',0,[(33,-76),(33,76)])
lathe('Rolled foot',1,[(26,-77),(29,-78),(31,-80),(32.8,-80),(33.8,-79),(34,-77),(33.5,-76),(32,-75)])
lathe('Upper seam',1,[(32,75.8),(33.6,76),(34,77),(34,78),(33.6,79),(32,79.5),(31,79)])
lathe('Shoulder',2,[(31.9,78),(31.6,80),(30,83),(27.5,86),(24,88.4),(20,90),(16,91)])
lathe('Paint ring',3,[(32,79.4),(32,80.5),(30.6,83.5),(29,85.5),(27.6,86.6),(26.8,86.6)])
lathe('Valve cup',1,[(15.7,90),(16.7,91.3),(16.6,92.6),(15.7,93.3),(14.6,93.3),(13.8,92),(12,91.8)])
lathe('Gasket',2,[(11,91.7),(11.3,92.2),(10,93),(6,93.1)])
lathe('Stem',4,[(4,93),(4,101)],32)
lathe('Actuator',3,[(8,97),(9.5,97.6),(9.8,99),(9.8,105),(9.6,109),(9,110),(7.5,110.8)],96,24)
lathe('Thumb pad',2,[(7.6,110.5),(7.6,111),(6,111.4),(3,111.5)],48)
def jet(name,role,profile):
    ob=lathe(name,role,profile,32)
    ob.rotation_euler.x=-pi/2
    ob.location.z=.104
jet('Jet seat',2,[(3,8.5),(3.1,10),(2.7,10.5)])
jet('Jet',4,[(2,10.4),(2,10.8),(1.6,11)])
jet('Aperture',2,[(.75,10.9),(.75,11.1)])
def aim(ob,xyz):
    ob.location=xyz
    ob.rotation_euler=(Vector((0,0,.014))-ob.location).to_track_quat('-Z','Y').to_euler()
for idx,(pos,power,size) in enumerate([((-.25,-.36,.28),3,.25),((.3,-.25,.04),1.6,.18),((.1,.19,.3),4,.15)]):
    b.ops.object.light_add(type='AREA')
    lamp=b.context.object
    lamp.data.energy=power
    lamp.data.shape='RECTANGLE'
    lamp.data.size=size
    lamp.data.size_y=.48
    aim(lamp,pos)
b.ops.object.camera_add()
cam=sc.camera=b.context.object
cam.name='Print review'
cam.data.type='ORTHO'
cam.data.clip_start=.005
def render(name,pos,w,h,scale):
    aim(cam,pos)
    cam.data.ortho_scale=scale
    sc.render.resolution_x=w;sc.render.resolution_y=h
    sc.render.filepath=str(out/(name+'.png'))
    b.ops.render.render(write_still=True)
b.context.view_layer.update()
if gray:
    for label,pos in [('front',(0,-.55,.014)),('side',(.55,0,.014)),('top',(0,-.001,.55)),('angle',(.17,-.55,.2))]:
        render('mass_'+label,pos,160,262,.22 if label!='top' else .13)
else:
    render('Icon',(0,-.55,.155),384,384,.208)
    render('Studio',(.13,-.55,.185),512,800,.217)
    b.ops.wm.save_as_mainfile(filepath=str(out/'Drip.blend'))
    sys.path.insert(0,str(out))
    from mesh_export import export
    export(parts,out/'Drip.mesh')
