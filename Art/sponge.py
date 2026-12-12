from pathlib import Path
import bpy as b, sys, math
from math import sin,cos,pi
from mathutils import Vector
out=Path(__file__).parent
sys.path.insert(0,str(out))
from mesh_export import export
b.ops.wm.read_factory_settings(use_empty=True)
sc=b.context.scene
sc.render.engine='CYCLES'
sc.cycles.samples=10
sc.cycles.use_denoising=True
sc.render.film_transparent=True
sc.render.resolution_percentage=100
sc.view_settings.view_transform='Standard'
sc.world=b.data.worlds.new('Studio')
sc.world.color=(.4,.4,.45)
sc.unit_settings.system='METRIC'
b.context.preferences.filepaths.save_version=0
gray='gray' in sys.argv
parts=[]
def material(name,col):
    m=b.data.materials.new(name)
    m.use_nodes=True
    p=m.node_tree.nodes.get('Principled BSDF')
    p.inputs['Roughness'].default_value=.84
    p.inputs['Base Color'].default_value=(*((.47,.47,.47) if gray else col),1)
    return m
mats=[material("Honey foam",(1,.52,.02)),material("Deep teal scrub",(.008,.113,.132)),
      material("Seafoam",(.04,.77,.53)),material("Stencil",(.034,.009,.057))]
if not gray:
    tree=mats[0].node_tree
    tex=tree.nodes.new('ShaderNodeTexImage')
    tex.image=b.data.images.load(str(out/'Foam.png'))
    tex.image.pack()
    tree.links.new(tex.outputs['Color'],tree.nodes.get('Principled BSDF').inputs['Base Color'])
def layer(name,role,shape,profile):
    n=len(shape)
    points=[];faces=[]
    for k,(scale,z) in enumerate(profile):
        for i,(x,y) in enumerate(shape):
            points.append((x*scale*.001,y*scale*.001,z*.001))
            if k:
                a=(k-1)*n+i; c=(k-1)*n+(i+1)%n
                faces.append((a,c,c+n,a+n))
    faces.extend([tuple(reversed(range(n))),tuple(range(len(points)-n,len(points)))])
    mesh=b.data.meshes.new(name)
    mesh.from_pydata(points,[],faces)
    mesh.update()
    uv=mesh.uv_layers.new()
    for f in mesh.polygons:
        side=len(f.vertices)==4 and abs(f.normal.z)<.98
        f.use_smooth=side
        for li in f.loop_indices:
            l=mesh.loops[li]
            x,y,z=mesh.vertices[l.vertex_index].co
            arc=sum(math.dist(shape[k],shape[(k+1)%n]) for k in range(l.vertex_index%n))
            if f.index%n==n-1 and l.vertex_index%n==0: arc+=sum(math.dist(shape[k],shape[(k+1)%n]) for k in range(n))
            uv.data[li].uv=(arc*.006,z*6+.5) if side else (.5+x*6,.5+y*6)
    ob=b.data.objects.new(name,mesh)
    sc.collection.objects.link(ob)
    mesh.materials.append(mats[role])
    parts.append((ob,role))
def power(x):return math.copysign(abs(x)**.48,x)
shape=[]
for i in range(96):
    t=i*pi/48
    x=power(cos(t))
    shape.append((71*x,44*power(sin(t))*(1-.18*math.exp(-8*x*x))))
layer('Scour',1,shape,[(.93,-24),(.982,-22),(1,-19),(1,-13),(.98,-11)])
layer('Mint seam',2,shape,[(.98,-11.2),(1,-10),(.997,-7),(.98,-6)])
layer('Grip',0,shape,[(.975,-6.3),(1,-4),(1.01,1),(.98,6),(.958,9),(.98,13),(1,17),(.995,20),(.965,22),(.925,23)])
if not gray:
    for side in (-1,1):
        star=[(side*23+cos(i*pi/4)*(12 if i%2==0 else 4),10+sin(i*pi/4)*(14 if i%2==0 else 4)) for i in range(8)]
        layer('Star L' if side<0 else 'Star R',3,star,[(1,22.9),(1,23.18)])
    smile=[(22*cos(t),-4+15*sin(t)) for t in [pi*1.1+pi*.8*i/32 for i in range(33)]]
    smile+=[(18*cos(t),-4+10*sin(t)) for t in [pi*1.9-pi*.8*i/32 for i in range(33)]]
    layer('Smile',3,smile,[(1,22.9),(1,23.18)])
def aim(ob,xyz):
    ob.location=xyz
    ob.rotation_euler=(-ob.location).to_track_quat('-Z','Y').to_euler()
for pos,power,size in [((-.3,-.4,.4),4,.3),((.3,.17,.3),2,.15),((.1,-.25,-.25),1,.25)]:
    b.ops.object.light_add(type='AREA')
    lamp=b.context.object
    lamp.data.energy=power
    lamp.data.size=size
    aim(lamp,pos)
b.ops.object.camera_add()
cam=sc.camera=b.context.object
cam.data.type='ORTHO'
cam.data.clip_start=.005
cam.data.ortho_scale=.183
def render(name,pos,w):
    aim(cam,pos)
    sc.render.resolution_x=w;sc.render.resolution_y=w
    sc.render.filepath=str(out/(name+'.png'))
    b.ops.render.render(write_still=True)
b.context.view_layer.update()
if gray:
    for key,pos in [('top',(0,-.01,.5)),('side',(.4,0,0)),('front',(0,-.5,0)),('three',(.23,-.52,.47))]:
        render('foam_'+key,pos,166)
else:
    render('Sponge',(.23,-.52,.47),512)
    b.ops.wm.save_as_mainfile(filepath=str(out/'Sponge.blend'))
    export(parts,out/'Sponge.mesh')
