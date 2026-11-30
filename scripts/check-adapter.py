#!/usr/bin/env python3
"""Check the source-built native Linux adapter without graphics."""
import ctypes as C
import argparse
import hashlib
import json
import os
import sys
from pathlib import Path

base = Path(__file__).resolve().parent
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('park', nargs='?')
parser.add_argument('--snapshot', type=Path, help='Save packed park data for offline geometry checks')
args = parser.parse_args()
if args.snapshot and not args.park:
    parser.error('--snapshot requires a park file')
lib = C.CDLL(os.environ['RCT3D_OPENRCT2_DLL'])
ptr, u64, i32 = C.c_void_p, C.c_uint64, C.c_int

# Set ctypes signatures explicitly so pointer and record-count widths match the ABI.
def fn(name, arguments, result=i32):
    f = getattr(lib, 'rct3d_openrct2_' + name)
    f.argtypes, f.restype = arguments, result
    return f

error = fn('get_last_error', [], C.c_char_p)

def ok(status):
    if status:
        raise RuntimeError(f'adapter status {status}: {error().decode("utf-8", "replace")}')

context = ptr()
initialized = False
try:
    version = fn('get_abi_version', [], C.c_uint32)()
    if version != 46:
        raise RuntimeError(f'Expected adapter ABI 46, got {version}: {error().decode("utf-8", "replace")}')
    backend = 'Source-built native Linux adapter'
    print(f'{backend}: ABI 46 loaded.', flush=True)
    paths = [os.environ.get(k, '').encode() for k in ('RCT3D_OPENRCT2_DATA', 'RCT3D_RCT2_PATH', 'RCT3D_RCT1_PATH')]
    ok(fn('initialize', [C.c_char_p]*3 + [C.POINTER(ptr)])(*paths, C.byref(context)))
    initialized = True
    print('OpenRCT2 initialized with installed game data.', flush=True)
    if args.park:
        park = str(Path(args.park).resolve()).encode()
        ok(fn('load_park', [ptr, C.c_char_p])(context, park))
        w, h = i32(), i32()
        ok(fn('get_map_dimensions', [ptr, C.POINTER(i32), C.POINTER(i32)])(context, C.byref(w), C.byref(h)))
        if not (0 < w.value <= 1024 and 0 < h.value <= 1024):
            raise RuntimeError(f'Invalid map dimensions: {w.value} x {h.value}')
        count = w.value * h.value
        terrain = (C.c_ubyte * (count * 20))()
        ok(fn('copy_surface_data', [ptr, ptr, u64])(context, terrain, count))
        print(f'Park loaded: {w.value} x {h.value}; copied {count} terrain tiles.', flush=True)
        counts = {'surface': count, 'palette': 256}
        for kind in ('path', 'tree', 'track', 'ride_entrance', 'vehicle', 'obstacle'):
            n = u64()
            ok(fn(f'get_{kind}_count', [ptr, C.POINTER(u64)])(context, C.byref(n)))
            print(f'  {kind}: {n.value}', flush=True)
            counts[kind] = n.value
        if args.snapshot:
            sizes = {'surface': 20, 'palette': 4, 'path': 29, 'tree': 20,
                     'track': 36, 'ride_entrance': 19, 'vehicle': 72, 'obstacle': 10}
            # Pair each packed array with its size, count, and checksum for the managed reader.
            args.snapshot.mkdir(parents=True, exist_ok=True)
            records = {}
            for kind, size in sizes.items():
                if counts[kind] * size > 256 * 1024 * 1024:
                    raise RuntimeError(f'{kind} snapshot exceeds capacity limit')
                data = (C.c_ubyte * (counts[kind] * size))()
                ok(fn(f'copy_{kind}_data', [ptr, ptr, u64])(context, data, counts[kind]))
                payload = bytes(data)
                (args.snapshot / f'{kind}.bin').write_bytes(payload)
                records[kind] = {'count': counts[kind], 'element_size': size,
                                 'sha256': hashlib.sha256(payload).hexdigest()}
            manifest = {'abi_version': version, 'width': w.value, 'height': h.value,
                        'park': park.decode(), 'records': records}
            (args.snapshot / 'snapshot.json').write_text(json.dumps(manifest, indent=2) + '\n')
            print(f'Packed park snapshot saved to {args.snapshot.resolve()}', flush=True)
        ok(fn('advance_simulation', [ptr])(context))
        print('Simulation tick passed.', flush=True)
    print('Adapter check passed.', flush=True)
except Exception as exc:
    print(f'Adapter check failed: {exc}', file=sys.stderr)
    sys.exit(1)
finally:
    if initialized:
        status = fn('shutdown', [ptr])(context)
        if status:
            print(f'Adapter shutdown failed: {error().decode("utf-8", "replace")}', file=sys.stderr)
