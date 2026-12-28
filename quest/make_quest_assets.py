"""Converts the helmet and visor from the PC mpassets bundle into quest/mpassets.quest (see src/Quest/QuestAssets.cs).
Usage: python make_quest_assets.py <mpassets> <output>      Needs: pip install UnityPy pillow numpy"""
import sys, io, struct
import numpy as np
import UnityPy
from UnityPy.helpers.MeshHelper import MeshHandler
from PIL import Image

env = UnityPy.load(sys.argv[1])
objs = {o.path_id: o for o in env.objects}
textures, meshes, nodes = [], [], []

def texture(material):
    """Base color with the ambient occlusion baked in; the Quest build uses the plain shader. The tint goes along with it."""
    p = material.m_SavedProperties
    tex = {k: v.m_Texture.path_id for k, v in p.m_TexEnvs}
    tint = dict(p.m_Colors)['_Color']
    img = np.asarray(objs[tex['_MainTex']].read().image.convert('RGB'), np.float32) / 255
    if tex.get('_OcclusionMap'):
        img = img * (np.asarray(objs[tex['_OcclusionMap']].read().image.convert('RGB'), np.float32)[..., 1:2] / 255)
    out = Image.fromarray((np.clip(img, 0, 1) * 255 + .5).astype(np.uint8))
    out = out.resize((out.width // 2, out.height // 2), Image.LANCZOS)
    b = io.BytesIO(); out.save(b, 'JPEG', quality=88)
    textures.append(((tint.r, tint.g, tint.b), b.getvalue())); return len(textures) - 1

def part(v, n, uv, tri):
    """A mesh of its own, with only the vertices it needs."""
    used, tri = np.unique(tri, return_inverse=True)
    meshes.append((v[used], n[used], uv[used], tri.reshape(-1).astype('<u2'))); return len(meshes) - 1

mat_index = {}
def add(go_id, parent, name=None):
    go = objs[go_id].read(); parts = [-1, -1]; tex = -1; t = None
    for c in go.m_Component:
        o = objs[c.component.path_id]; d = o.read()
        if o.type.name == 'Transform': t = d
        elif o.type.name == 'MeshFilter':
            m = d.m_Mesh.read(); h = MeshHandler(m); h.process()
            v = np.array(h.m_Vertices, '<f4').reshape(-1, 3)
            n = np.array(h.m_Normals, '<f4').reshape(len(v), -1)[:, :3]
            uv = np.array(h.m_UV0, '<f4').reshape(len(v), -1)[:, :2]
            tri = np.array([i for s in h.get_triangles() for f in s for i in f], '<u2')
            assert len(v) < 65536
            # assets/paint_helmet.py puts the painted triangles in a second part.
            start = m.m_SubMeshes[0].indexCount if len(m.m_SubMeshes) == 2 else len(tri)
            parts = [part(v, n, uv, t) if len(t) else -1 for t in (tri[:start], tri[start:])]
        elif o.type.name == 'MeshRenderer':
            mid = d.m_Materials[0].path_id
            if mid not in mat_index: mat_index[mid] = texture(objs[mid].read())
            tex = mat_index[mid]
    p, r, s = t.m_LocalPosition, t.m_LocalRotation, t.m_LocalScale
    nodes.append((name or go.m_Name, parent, [p.x, p.y, p.z, r.x, r.y, r.z, r.w, s.x, s.y, s.z], parts[0], tex, False)); me = len(nodes) - 1
    if parts[1] >= 0: nodes.append(('Paint', me, [0, 0, 0, 0, 0, 0, 1, 1, 1, 1], parts[1], tex, True))
    for c in t.m_Children: add(objs[c.path_id].read().m_GameObject.path_id, me)
    return me

roots = {o.read().m_Name: o.path_id for o in env.objects if o.type.name == 'GameObject'}
helmet = add(roots['SM_Kaska_LP'], -1)
visor = add(roots['VR'], helmet, 'VR_Visor')
nodes[visor][2][:7] = [0, -0.11, 0.211, 0, 0, 0, 1]   # same placement as Plugin.LoadCustomAssets

out = bytearray(b'C2MA' + struct.pack('<iii', len(textures), len(meshes), len(nodes)))
for tint, t in textures: out += struct.pack('<fffi', *tint, len(t)) + t
for v, n, uv, tri in meshes:
    out += struct.pack('<ii', len(v), len(tri)) + v.tobytes() + n.tobytes() + uv.tobytes() + tri.tobytes()
for name, parent, trs, mesh, tex, painted in nodes:
    b = name.encode(); out += struct.pack('<i', len(b)) + b + struct.pack('<i10fii?', parent, *trs, mesh, tex, painted)
open(sys.argv[2], 'wb').write(out)
print(len(out), 'bytes;', [(len(v), len(t) // 3) for v, _, _, t in meshes], [(n[0], n[1], n[3], n[4]) for n in nodes])
