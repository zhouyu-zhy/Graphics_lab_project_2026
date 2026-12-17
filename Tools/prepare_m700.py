"""Inspect Stein Games' original FBX and prepare Unity texture variants without a DCC dependency."""
import argparse
import hashlib
import shutil
import struct
import zlib
from pathlib import Path

import numpy as np
from PIL import Image


class Node:
    def __init__(self, name, properties, children):
        self.name, self.properties, self.children = name, properties, children

    def child(self, name):
        return next((n for n in self.children if n.name == name), None)


def read_fbx(path):
    data = path.read_bytes()
    version = struct.unpack_from('<I', data, 23)[0]
    wide = version >= 7500
    header = '<QQQB' if wide else '<IIIB'
    header_size = struct.calcsize(header)

    def prop(offset):
        kind = chr(data[offset])
        offset += 1
        scalar = {'Y': 'h', 'C': '?', 'I': 'i', 'F': 'f', 'D': 'd', 'L': 'q'}
        if kind in scalar:
            fmt = '<' + scalar[kind]
            return struct.unpack_from(fmt, data, offset)[0], offset + struct.calcsize(fmt)
        if kind in 'SR':
            size = struct.unpack_from('<I', data, offset)[0]
            offset += 4
            raw = data[offset:offset + size]
            return (raw.decode('utf-8', 'replace') if kind == 'S' else raw), offset + size
        dtype = {'f': '<f4', 'd': '<f8', 'l': '<i8', 'i': '<i4', 'b': '?', 'c': 'u1'}[kind]
        count, encoding, size = struct.unpack_from('<III', data, offset)
        offset += 12
        raw = data[offset:offset + size]
        if encoding:
            raw = zlib.decompress(raw)
        return np.frombuffer(raw, dtype=dtype, count=count).copy(), offset + size

    def node(offset):
        end, count, _, name_size = struct.unpack_from(header, data, offset)
        if end == 0:
            return None, offset + header_size
        offset += header_size
        name = data[offset:offset + name_size].decode('utf-8')
        offset += name_size
        properties = []
        for _ in range(count):
            value, offset = prop(offset)
            properties.append(value)
        children = []
        while offset < end:
            child, next_offset = node(offset)
            offset = next_offset
            if child is None:
                break
            children.append(child)
        return Node(name, properties, children), end

    roots, offset = [], 27
    while offset + header_size <= len(data):
        item, offset = node(offset)
        if item is None:
            break
        roots.append(item)
    return roots


def inspect(source):
    for path in sorted(source.glob('*.fbx')):
        roots = read_fbx(path)
        objects = next(n for n in roots if n.name == 'Objects')
        print('\nFBX', path.name)
        for item in objects.children:
            if item.name == 'Geometry':
                vertices = item.child('Vertices')
                if vertices:
                    points = vertices.properties[0].reshape(-1, 3)
                    faces = item.child('PolygonVertexIndex').properties[0]
                    material = item.child('LayerElementMaterial')
                    print('GEOMETRY', item.properties, 'vertices', len(points), 'polygons', int((faces < 0).sum()),
                          'bounds', points.min(0).tolist(), points.max(0).tolist())
                    if material:
                        slots = material.child('Materials')
                        print('MATERIAL SLOTS', np.unique(slots.properties[0]).tolist() if slots else [])
            elif item.name in ('Model', 'Material'):
                print(item.name, item.properties)
                settings = item.child('Properties70')
                if settings:
                    for setting in settings.children:
                        if setting.properties[0] in ('Lcl Translation', 'Lcl Rotation', 'Lcl Scaling', 'PreRotation', 'DiffuseColor'):
                            print(' ', setting.properties)
        links = next(n for n in roots if n.name == 'Connections')
        print('CONNECTIONS', [n.properties for n in links.children if n.properties[0] == 'OO'])


def prepare(source, destination, harbor):
    destination.mkdir(parents=True, exist_ok=True)
    roots = read_fbx(source / 'SKM_M700_01.fbx')
    objects = next(n for n in roots if n.name == 'Objects')
    connections = next(n for n in roots if n.name == 'Connections')
    links = [n.properties for n in connections.children if n.properties[0] == 'OO']
    main = next(n for n in objects.children if n.name == 'Geometry' and n.child('Vertices') is not None
                and len(n.child('Vertices').properties[0]) > 15000)
    vertices = main.child('Vertices').properties[0].reshape(-1, 3)
    polygon_indices = main.child('PolygonVertexIndex').properties[0]
    uv_node = main.child('LayerElementUV')
    uv = uv_node.child('UV').properties[0].reshape(-1, 2)
    uv_indices = uv_node.child('UVIndex').properties[0]
    normals = main.child('LayerElementNormal').child('Normals').properties[0].reshape(-1, 3)
    assert len(normals) == len(polygon_indices) == len(uv_indices)
    model_ids = {n.properties[0]: n.properties[1].split('\0')[0] for n in objects.children if n.name == 'Model'}
    magazine_id = next(k for k, v in model_ids.items() if v == 'MAGAZINE')
    clusters = {n.properties[0]: n for n in objects.children if n.name == 'Deformer' and n.properties[2] == 'Cluster'}
    magazine_weights = {}
    for _, child, parent in links:
        if child != magazine_id or parent not in clusters:
            continue
        cluster = clusters[parent]
        if not cluster.child('Indexes'):
            continue
        for index, weight in zip(cluster.child('Indexes').properties[0], cluster.child('Weights').properties[0]):
            magazine_weights[int(index)] = max(magazine_weights.get(int(index), 0), float(weight))
    def position(v):
        # FBX model transform is Rx(-90): source +Z is UP (rail), -Y is FORWARD (muzzle).
        # Mirror X for the left-handed Unity basis, and scale 1.5x around the retained red-dot axis.
        point = np.array((-v[0], v[2] + .01, -v[1] + .18), dtype=np.float64)
        optic_axis = np.array((0.0, .135, .32))
        point = optic_axis + (point - optic_axis) * 1.5
        return tuple(point.tolist())
    faces, current = [], []
    for i, index in enumerate(polygon_indices):
        current.append((int(index if index >= 0 else -index - 1), i))
        if index < 0:
            assert len(current) == 3, 'Only triangulated FBX is supported'
            faces.append(current)
            current = []
    body, magazine = [], []
    slots = main.child('LayerElementMaterial').child('Materials').properties[0]
    for polygon, face in enumerate(faces):
        if slots[polygon] != 0:
            continue  # Cartridge geometry has a different UV/texture set.
        target = magazine if all(magazine_weights.get(index, 0) > .5 for index, _ in face) else body
        for index, corner in reversed(face):
            target.extend((*position(vertices[index]), *normals[corner][[0, 2, 1]] * np.array([-1, 1, -1]), *uv[uv_indices[corner]]))
    # The FBX has a second gun mesh using the same rifle UV set; it is not a LOD.
    for geometry in objects.children:
        if geometry.name != 'Geometry' or geometry is main or geometry.child('Vertices') is None:
            continue
        points = geometry.child('Vertices').properties[0].reshape(-1, 3)
        polygon_ids = geometry.child('PolygonVertexIndex').properties[0]
        layer = geometry.child('LayerElementUV')
        texcoords = layer.child('UV').properties[0].reshape(-1, 2)
        texcoord_ids = layer.child('UVIndex').properties[0]
        normal_values = geometry.child('LayerElementNormal').child('Normals').properties[0].reshape(-1, 3)
        assert len(polygon_ids) % 3 == 0
        for corner in range(0, len(polygon_ids), 3):
            assert polygon_ids[corner+2] < 0
            for offset in (2, 1, 0):
                k = corner + offset
                index = int(polygon_ids[k] if polygon_ids[k] >= 0 else -polygon_ids[k]-1)
                body.extend((*position(points[index]), *normal_values[k][[0, 2, 1]] * np.array([-1,1,-1]), *texcoords[texcoord_ids[k]]))
    # Source triangulation already matches the URP view-facing winding for this basis.
    raw = bytearray(struct.pack('<i', 3))
    for name, values in [('Body', body), ('Magazine', magazine)]:
        raw += name.encode() + b'\0' + struct.pack('<i', len(values) // 8)
        raw += np.asarray(values, dtype='<f4').tobytes()
    # Reuse only the original project's rounded optic frame, not its old gun body.
    with harbor.open('rb') as f:
        palette_count, count = struct.unpack('<ii', f.read(8))
        palette = np.frombuffer(f.read(palette_count * 3), dtype=np.uint8).reshape(-1, 3)
        optic = []
        for _ in range(count):
            size = f.read(1)[0]
            assert size < 128
            name = f.read(size).decode()
            triangles = struct.unpack('<i', f.read(4))[0]
            for _ in range(triangles):
                color_id = f.read(1)[0]
                points = np.frombuffer(f.read(36), dtype='<f4').reshape(3, 3)
                if name != 'Kestrel' or not (np.all(points[:, 1] > .085) and np.all(points[:, 2] > .295) and np.all(points[:, 2] < .35)):
                    continue
                normal = np.cross(points[1]-points[0], points[2]-points[0])
                normal /= max(1e-10, np.linalg.norm(normal))
                for point in points:
                    optic.extend((*point, *normal, color_id % 8 / 8 + 1/16, color_id // 8 / 4 + 1/8))
        raw += b'Optic\0' + struct.pack('<i', len(optic)//8) + np.asarray(optic, dtype='<f4').tobytes()
    assert body and magazine and optic, 'Body, magazine and optic must all be present'
    (destination / 'M700.bytes').write_bytes(raw)
    for size in (2048, 1024, 512):
        albedo = Image.open(source / 'T_M700_01_C.png').convert('RGB').resize((size, size), Image.Resampling.LANCZOS)
        normal = Image.open(source / 'T_M700_01_N.png').convert('RGB').resize((size, size), Image.Resampling.LANCZOS)
        vectors = np.asarray(normal, dtype=np.float32) / 127.5 - 1
        vectors /= np.maximum(np.linalg.norm(vectors, axis=-1, keepdims=True), 1e-6)
        normal = Image.fromarray(np.clip((vectors + 1) * 127.5, 0, 255).astype(np.uint8))
        channels = [Image.open(source / name).convert('L').resize((size, size), Image.Resampling.LANCZOS)
                    for name in ('T_M700_01_M.png', 'T_M700_01_AO.png', 'T_M700_01_R.png')]
        metallic, ao, roughness = [np.asarray(c) for c in channels]
        mask = np.stack((metallic, ao, np.full_like(ao, 255), 255-roughness), axis=-1)
        albedo.save(destination / f'Albedo_{size}.png')
        normal.save(destination / f'Normal_{size}.png')
        Image.fromarray(mask).save(destination / f'Mask_{size}.png')
    shutil.copy2(source / 'license.txt', destination / 'license.txt')
    (destination / 'source.txt').write_text(
        'Stein Games — Free Sniper Rifle M700 CC0\nhttps://stein-indie.itch.io/m700\n'
        'Original: M700 Sniper Rifle Model - FBX.zip / SKM_M700_01.fbx\n'
        'Static bind-pose geometry and UV preserved. Source +Z (rail/up) -> Unity +Y, source -Y (muzzle/forward) -> Unity +Z, source X mirrored for the left-handed basis (winding corrected to keep normals outward). Rifle scaled 1.5x around the retained red-dot axis. Original project rounded optic frame attached; runtime mount bridges the receiver to that frame.\n'
        'Packed mask: R metallic, G occlusion, B unused, A = 1 - roughness.\n'
        'Source tangent-space normal green-channel direction is preserved; visually verify in Unity.\n', encoding='utf-8')
    for path in destination.iterdir():
        if path.suffix == '.meta':
            continue
        meta = path.with_name(path.name + '.meta')
        if meta.exists():
            continue
        guid = hashlib.md5(('CitySniper/SteinM700/' + path.name).encode()).hexdigest()
        if path.suffix == '.png':
            normal_map = path.name.startswith('Normal')
            linear = normal_map or path.name.startswith('Mask')
            meta.write_text(f'''fileFormatVersion: 2
guid: {guid}
TextureImporter:
  serializedVersion: 13
  mipmaps:
    mipMapMode: 0
    enableMipMap: 1
    sRGBTexture: {0 if linear else 1}
  isReadable: 0
  textureFormat: 1
  maxTextureSize: 2048
  textureSettings:
    serializedVersion: 2
    filterMode: 2
    aniso: 8
    mipBias: 0
    wrapU: 0
    wrapV: 0
    wrapW: 0
  textureType: {1 if normal_map else 0}
  textureShape: 1
  convertToNormalMap: 0
  flipGreenChannel: 0
  alphaSource: 1
  alphaIsTransparency: 0
  platformSettings:
  - serializedVersion: 4
    buildTarget: DefaultTexturePlatform
    maxTextureSize: 2048
    textureFormat: -1
    textureCompression: 1
    compressionQuality: 50
    overridden: 0
''', encoding='utf-8')
        else:
            meta.write_text(f'fileFormatVersion: 2\nguid: {guid}\nTextScriptImporter:\n  externalObjects: {{}}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n', encoding='utf-8')
    print('Prepared:', len(body)//24, 'body triangles,', len(magazine)//24, 'magazine triangles,', len(optic)//24, 'optic triangles')
    print('Destination:', destination)


def verify(source, destination):
    import io
    stream = io.BytesIO((destination / 'M700.bytes').read_bytes())
    count = struct.unpack('<i', stream.read(4))[0]
    assert count == 3
    names, triangle_count = [], 0
    for _ in range(count):
        name = bytearray()
        while True:
            char = stream.read(1)
            assert char
            if char == b'\0':
                break
            name.extend(char)
        vertex_count = struct.unpack('<i', stream.read(4))[0]
        data = np.frombuffer(stream.read(vertex_count * 32), dtype='<f4').reshape(vertex_count, 8)
        assert vertex_count % 3 == 0 and np.isfinite(data).all()
        assert np.allclose(np.linalg.norm(data[:, 3:6], axis=1), 1, atol=.02)
        vertices = data[:, :3].reshape(-1, 3, 3)
        normals = data[:, 3:6].reshape(-1, 3, 3).mean(1)
        geometric = np.cross(vertices[:, 1]-vertices[:, 0], vertices[:, 2]-vertices[:, 0])
        valid = np.linalg.norm(geometric, axis=1) > 1e-12
        dots = (geometric * normals).sum(1)[valid]
        print(name.decode(), 'normal agreement:', int((dots > 1e-9).sum()), 'opposed:', int((dots < -1e-9).sum()))
        assert (dots >= -1e-9).all(), 'Inverted mesh normals'
        assert np.isfinite(data[:, 6:8]).all()
        if name != b'Optic':
            print(name.decode(), 'UV range:', data[:, 6:8].min(0).round(3), data[:, 6:8].max(0).round(3))
        names.append(name.decode())
        triangle_count += vertex_count // 3
        print(name.decode(), vertex_count // 3, 'triangles; bounds', data[:, :3].min(0).round(3), data[:, :3].max(0).round(3))
    assert names == ['Body', 'Magazine', 'Optic']
    assert stream.tell() == len(stream.getvalue())
    for size in (512, 1024, 2048):
        for kind in ('Albedo', 'Normal', 'Mask'):
            path = destination / f'{kind}_{size}.png'
            assert Image.open(path).size == (size, size)
            assert path.with_name(path.name + '.meta').is_file()
        assert (np.asarray(Image.open(destination / f'Mask_{size}.png'))[:, :, 2] == 255).all()
    mask = np.asarray(Image.open(destination / 'Mask_2048.png'))
    for channel, original in ((0, 'M'), (1, 'AO'), (3, 'R')):
        values = np.asarray(Image.open(source / f'T_M700_01_{original}.png').convert('L'))
        assert np.array_equal(mask[:, :, channel], 255-values if channel == 3 else values)
    assert 'CC0' in (destination / 'license.txt').read_text()
    print('PASS: finite geometry/UV, normals, texture tiers, exact PBR packing, license;', triangle_count, 'triangles')


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('source', type=Path)
    parser.add_argument('--output', type=Path)
    parser.add_argument('--harbor', type=Path)
    parser.add_argument('--verify', action='store_true')
    args = parser.parse_args()
    if args.verify:
        verify(args.source, args.output)
    elif args.output:
        prepare(args.source, args.output, args.harbor)
    else:
        inspect(args.source)
