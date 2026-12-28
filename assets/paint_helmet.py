"""Makes the helmet and headset in the PC mpassets bundle paintable, so that every player can have their own color.

The orange of the shell and the green of the headset's stripe become a neutral white that keeps all the wear and dirt, and
the triangles that show them become a second part of each mesh. The mod gives that part a material of its own and tints it.
The lamp, straps, lenses and vents stay in the first part, as they were. Run it once on the original bundle.

Usage: python assets/paint_helmet.py <original mpassets> <output>      Needs: pip install UnityPy numpy"""
import sys
import numpy as np
import UnityPy
import etcpak
from PIL import Image
from UnityPy.helpers.MeshHelper import MeshHandler
from UnityPy.streams import EndianBinaryReader

# Texture, its meshes, and the range of hues that is paint.
PARTS = [('T_SM_Kaska_LP_BC', ('Cube.004', 'Cylinder.003'), (10, 50)), ('VR_albedo', ('Body',), (140, 190))]
CLEAN = 0.80    # how bright clean paint becomes, in linear light. Highlights in it can still be brighter.


def paint_amount(rgb, low, high):
    """1 where a pixel is paint, 0 where it is anything else."""
    top, bottom = rgb.max(-1), rgb.min(-1)
    spread = np.maximum(top - bottom, 1e-6)
    r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]
    hue = 60 * np.where(top == r, ((g - b) / spread) % 6, np.where(top == g, (b - r) / spread + 2, (r - g) / spread + 4))
    return (np.clip((hue - low) / 6, 0, 1) * np.clip((high - hue) / 6, 0, 1)
            * np.clip((spread / np.maximum(top, 1e-6) - .25) / .25, 0, 1) * np.clip((top - .02) / .06, 0, 1))


def neutral(rgb, amount):
    linear = rgb ** 2.2
    clean = np.median(linear[(amount > .95) & (rgb.max(-1) > .3)], 0)
    shade = np.clip(linear @ clean / (clean @ clean) * CLEAN, 0, 1)[..., None]
    return np.clip(linear * (1 - amount[..., None]) + shade * amount[..., None], 0, 1)


def with_smaller_sizes(linear):
    """The texture and all its mipmaps, compressed the way they were (BC1)."""
    data = b''
    while True:
        h, w = linear.shape[:2]
        image = Image.fromarray((linear ** (1 / 2.2) * 255 + .5).astype(np.uint8)).transpose(Image.FLIP_TOP_BOTTOM)
        padded = np.asarray(image)
        padded = np.pad(padded, ((0, max(0, 4 - h)), (0, max(0, 4 - w)), (0, 0)), 'edge')
        rgba = np.dstack([padded, np.full(padded.shape[:2], 255, np.uint8)])
        data += etcpak.compress_bc1(np.ascontiguousarray(rgba).tobytes(), rgba.shape[1], rgba.shape[0])
        if w == h == 1: return data
        if h > 1: linear = (linear[0::2] + linear[1::2]) / 2
        if w > 1: linear = (linear[:, 0::2] + linear[:, 1::2]) / 2


def painted_triangles(mesh, amount, rgb):
    handler = MeshHandler(mesh)
    handler.process()
    uv = np.array(handler.m_UV0, np.float32).reshape(handler.m_VertexCount, -1)[:, :2]
    triangles = np.frombuffer(bytes(mesh.m_IndexBuffer), '<u2').reshape(-1, 3)
    h, w = amount.shape
    steps = np.array([(a, b, 12 - a - b) for a in range(13) for b in range(13 - a)], np.float32) / 12
    points = np.einsum('sk,tkc->tsc', steps, uv[triangles]) % 1
    x = (points[..., 0] * w).astype(int).clip(0, w - 1)
    y = ((1 - points[..., 1]) * h).astype(int).clip(0, h - 1)
    painted = (amount[y, x] > .5).mean(1)
    # Dark places next to paint can be tinted without anyone seeing it. Bright ones cannot.
    other = ((amount[y, x] <= .5) & (rgb[y, x].max(-1) > .25)).mean(1)
    return triangles, painted > np.maximum(other, .02), painted, other


bundle = UnityPy.load(sys.argv[1])
objects = {o.read().m_Name: o for o in bundle.objects if o.type.name in ('Texture2D', 'Mesh')}
files = bundle.file.files
stream_name = next(name for name in files if name.endswith('.resS'))
stream = bytearray(files[stream_name].bytes)

for texture_name, mesh_names, hues in PARTS:
    texture = objects[texture_name].read()
    rgb = np.asarray(texture.image.convert('RGB'), np.float32) / 255
    amount = paint_amount(rgb, *hues)
    if (amount > .5).mean() < .01: sys.exit(f'{texture_name} has no paint left. Use the original bundle.')
    data, place = with_smaller_sizes(neutral(rgb, amount)), texture.m_StreamData
    assert len(data) == place.size, (len(data), place.size)
    stream[place.offset:place.offset + place.size] = data

    for mesh_name in mesh_names:
        tree = objects[mesh_name].read_typetree()
        triangles, painted, share, other = painted_triangles(objects[mesh_name].read(), amount, rgb)
        print(f'{mesh_name}: {painted.sum()} of {len(painted)} triangles are painted, '
              f'{(painted & (other > .1)).sum()} of them also show something else, {(~painted & (share > .1)).sum()} the other way around')
        if not painted.any(): continue
        tree['m_IndexBuffer'] = list(np.concatenate([triangles[~painted], triangles[painted]]).astype('<u2').tobytes())
        first, count = tree['m_SubMeshes'][0], int((~painted).sum()) * 3
        second = dict(first, firstByte=count * 2, indexCount=len(triangles) * 3 - count)
        tree['m_SubMeshes'] = [dict(first, indexCount=count), second]
        objects[mesh_name].save_typetree(tree)

replacement = EndianBinaryReader(bytes(stream), files[stream_name].endian)
replacement.flags = files[stream_name].flags
files[stream_name] = replacement
bundle.file.mark_changed()
with open(sys.argv[2], 'wb') as output: output.write(bundle.file.save(packer='original'))
