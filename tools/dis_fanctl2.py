import pefile, capstone, struct
path = r"C:\Program Files\Honor\HunterCamp\HNSDK.dll"
pe = pefile.PE(path, fast_load=False)
base = pe.OPTIONAL_HEADER.ImageBase
def rva_of(va): return va - base
def read_at(va, n=64):
    off = pe.get_offset_from_rva(va - base)
    d = pe.__data__[off:off+n]
    return d.split(b'\0')[0]
for va in [0x18000d814, 0x18000d8dc, 0x18000d87c, 0x18000da43, 0x18000d935, 0x18000d97c, 0x18000d9dc]:
    # instruction: lea rdx, [rip + disp] at va+3 (7-byte instr)
    off = pe.get_offset_from_rva(va - base + 3)
    disp = struct.unpack('<i', pe.__data__[off:off+4])[0]
    target = va + 3 + 4 + disp
    print(hex(va), '->', hex(target), read_at(target))
print("module global names:")
# find strings in .rdata containing dll names
for s in pe.__data__.split(b'\0'):
    if b'.dll' in s.lower() and len(s) < 60:
        print(s.decode('latin1'))
