import bpy as b, struct, sys
from pathlib import Path
from mathutils import Vector
out=Path(__file__).parent
b.ops.wm.read_factory_settings(use_empty=True)
total=0
sponge='sponge' in sys.argv
with (out/('Sponge.mesh' if sponge else 'Drip.mesh')).open('rb') as f:
    def read(fmt):
        return struct.unpack('<'+fmt,f.read(struct.calcsize('<'+fmt)))
    for i in range(read('i')[0]):
        name=f.read(read('B')[0]).decode()
        material,button,n,k=read('BBii')
        assert material<5 and button in [0,1]
        data=[read('8f') for _ in range(n)]
        assert all(abs(Vector(t[3:6]).length-1)<.001 for t in data)
        tris=[tuple(reversed(read('3i'))) for _ in range(k//3)]
        mesh=b.data.meshes.new(name)
        mesh.from_pydata([(t[0],t[2],t[1]) for t in data],[],tris)
        mesh.update()
        assert not mesh.validate() and all(p.area>0 for p in mesh.polygons)
        assert all(max(abs(c) for c in v.co)<.12 for v in mesh.vertices)
        if name=='Enamel':
            assert min(t[6] for t in data)==0 and max(t[6] for t in data)==1
        total+=len(tris)
    assert not f.read(1)
assert (total,len(b.data.meshes))==((3952,6) if sponge else (7564,13))
print('PASS runtime import',total,'triangles in',len(b.data.meshes),'meshes')
