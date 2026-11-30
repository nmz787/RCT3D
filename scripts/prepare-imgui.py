#!/usr/bin/env python3
"""Prepare a glibc 2.35 compatible copy of the supplied ImGui 1.91.6 library.

Only two imported symbols require 2.38: fmodf and __isoc23_sscanf.
Use the existing fmodf@2.2.5 and __isoc99_sscanf@2.7 implementations.
ImGui's decimal numeric input does not require C23 binary integer parsing.
Original libraries are never modified.
"""
from pathlib import Path
import ctypes
import hashlib
import json
import struct
import tempfile
import sys

base = Path(__file__).resolve().parent
source = Path(sys.argv[1])
destination = Path(sys.argv[2])
data = bytearray(source.read_bytes())
assert data[:6] == b'\x7fELF\x02\x01', 'Expected little-endian ELF64'
shoff = struct.unpack_from('<Q', data, 40)[0]
shsize, shnum, shstr = struct.unpack_from('<HHH', data, 58)
sections = [struct.unpack_from('<IIQQQQIIQQ', data, shoff + i * shsize) for i in range(shnum)]
names = sections[shstr]

def cstring(offset):
    return bytes(data[offset:data.index(0, offset)]).decode()

# Resolve the ELF section names before locating dynamic strings and version metadata.
sections = {cstring(names[4] + s[0]): s for s in sections}
strings = sections['.dynstr']
string_start, string_size = strings[4], strings[5]
old = b'__isoc23_sscanf\0'
new = b'__isoc99_sscanf\0'
assert len(old) == len(new)
symbol = data.index(old, string_start, string_start + string_size)
data[symbol:symbol + len(old)] = new
old_version = data.index(b'GLIBC_2.38\0', string_start, string_start + string_size)
baseline = data.index(b'GLIBC_2.2.5\0', string_start, string_start + string_size) - string_start

def elf_hash(text):
    value = 0
    for char in text.encode():
        value = (value << 4) + char
        upper = value & 0xf0000000
        if upper:
            value ^= upper >> 24
        value &= ~upper
    return value

# Rewrite each targeted dependency version and its ELF hash together.
section = sections['.gnu.version_r']
at, end = section[4], section[4] + section[5]
changes = []
while at < end:
    version, count, file, aux, next_entry = struct.unpack_from('<HHIII', data, at)
    library = cstring(string_start + file)
    item = at + aux
    for _ in range(count):
        hash_value, flags, other, name, next_aux = struct.unpack_from('<IHHII', data, item)
        if string_start + name == old_version:
            target = 'GLIBC_2.2.5' if library == 'libm.so.6' else 'GLIBC_2.7'
            assert library in ('libm.so.6', 'libc.so.6')
            struct.pack_into('<I', data, item, elf_hash(target))
            if library == 'libm.so.6':
                struct.pack_into('<I', data, item + 8, baseline)
            changes.append({'library': library, 'from': 'GLIBC_2.38', 'to': target})
        if not next_aux:
            break
        item += next_aux
    if not next_entry:
        break
    at += next_entry
assert len(changes) == 2
data[old_version:old_version + 11] = b'GLIBC_2.7\0\0'
dest = destination
dest.parent.mkdir(exist_ok=True)
with tempfile.NamedTemporaryFile(dir=dest.parent, delete=False) as temp:
    temp.write(data)
    temporary = Path(temp.name)
temporary.replace(dest)
lib = ctypes.CDLL(str(dest))
lib.igGetVersion.restype = ctypes.c_char_p
lib.igCreateContext.argtypes = [ctypes.c_void_p]
lib.igCreateContext.restype = ctypes.c_void_p
lib.igDestroyContext.argtypes = [ctypes.c_void_p]
assert lib.igGetVersion() == b'1.91.6'
context = lib.igCreateContext(None)
assert context
lib.igDestroyContext(context)
manifest = {
    'source': str(source), 'source_sha256': hashlib.sha256(source.read_bytes()).hexdigest(),
    'output_sha256': hashlib.sha256(data).hexdigest(), 'version_changes': changes,
    'symbol_change': '__isoc23_sscanf -> __isoc99_sscanf',
    'verification': 'Library loads; ImGui version 1.91.6; context creation and destruction pass on glibc 2.35',
    'limitation': 'C23 binary integer input syntax is not provided by the C99 scanf implementation',
}
dest.with_suffix('.compatibility.json').write_text(json.dumps(manifest, indent=2) + '\n')
print('PASS: ImGui 1.91.6 loads and creates/destroys a context on glibc 2.35')
