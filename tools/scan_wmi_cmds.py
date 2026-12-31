import pefile, capstone, struct
path = r"C:\Program Files\Honor\HunterCamp\HNSDK.dll"
pe = pefile.PE(path, fast_load=False)
base = pe.OPTIONAL_HEADER.ImageBase
md = capstone.Cs(capstone.CS_ARCH_X86, capstone.CS_MODE_64)
md.detail = False
data = pe.__data__
# find call rel32 to 0x1800150f0
target = 0x1800150f0
hits = []
for i in range(0, len(data) - 5):
    if data[i] == 0xE8:
        rel = struct.unpack_from('<i', data, i + 1)[0]
        # approximate: need va; use sections
        pass
# iterate sections
for sec in pe.sections:
    va = base + sec.VirtualAddress
    raw = sec.get_data()
    for i in range(len(raw) - 5):
        if raw[i] == 0xE8:
            rel = struct.unpack_from('<i', raw, i + 1)[0]
            callva = va + i
            if callva + 5 + rel == target:
                hits.append(callva)
print("call sites:", len(hits))
def ctx(va, n=48):
    off = pe.get_offset_from_rva(va - base)
    return pe.__data__[off - n: off + 6]
import re
res = []
for h in hits:
    off = pe.get_offset_from_rva(h - base)
    chunk = pe.__data__[off - 40: off + 5]
    ins = list(md.disasm(chunk, h - 40))
    cl = dl = r8 = None
    for x in ins:
        if x.mnemonic == 'mov' and x.op_str.startswith('cl, '): cl = x.op_str.split(', ')[1]
        if x.mnemonic == 'mov' and x.op_str.startswith('dl, '): dl = x.op_str.split(', ')[1]
        if x.mnemonic == 'mov' and x.op_str.startswith('r8b, '): r8 = x.op_str.split(', ')[1]
    res.append((hex(h), cl, dl, r8))
for r in res:
    print(r)
