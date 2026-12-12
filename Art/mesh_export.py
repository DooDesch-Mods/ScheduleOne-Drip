import struct
def export(parts,path):
    # Write evaluated per-corner normals and UVs. Swap Y/Z and reverse winding for Unity.
    with path.open('wb') as stream:
        stream.write(struct.pack('<i',len(parts)))
        total=0
        for ob,role in parts:
            m=ob.data
            m.calc_loop_triangles()
            data=[]; indices=[]; lookup={}
            for tri in m.loop_triangles:
                assert tri.area>1e-12
                for li in reversed(tri.loops):
                    p=ob.matrix_world @ m.vertices[m.loops[li].vertex_index].co
                    v=ob.matrix_world.to_3x3() @ m.corner_normals[li].vector
                    key=(p.x,p.z,p.y,v.x,v.z,v.y,*m.uv_layers.active.data[li].uv)
                    if key not in lookup:
                        lookup[key]=len(data)
                        data.append(key)
                    indices.append(lookup[key])
            total+=len(indices)//3
            name=ob.name.encode()
            stream.write(struct.pack('<B',len(name))+name)
            stream.write(struct.pack('<BBii',role,int(ob.name in ['Actuator','Thumb pad','Jet seat','Jet','Aperture']),len(data),len(indices)))
            for vertex in data: stream.write(struct.pack('<8f',*vertex))
            stream.write(struct.pack('<%di'%len(indices),*indices))
        print('Triangles',total)
        assert total<12000
