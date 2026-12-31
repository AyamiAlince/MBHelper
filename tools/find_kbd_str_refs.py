import pefile, capstone, struct
p = r"C:\Program Files\Honor\PCManager\plugins\MonSysPerfPlugin.dll"
pe = pefile.PE(p)
data = pe.__data__
base = pe.OPTIONAL_HEADER.ImageBase
# find strings
for s in [b"Get keyboardBacklightMode failed!", b"Set keyboardBacklightMode success!", b"Set keyboardBacklightTime failed!", b"Get keyboardBacklightTime failed!"]:
    i = data.find(s)
    print(s, hex(i))
    # find refs in .text via disp32 search
    text = None
    for sec in pe.sections:
        if sec.Name.startswith(b'.text'):
            text = sec
    rva = pe.get_rva_from_offset(i)
    va = base + rva
    start = text.VirtualAddress
    raw = data[text.PointerToRawData: text.PointerToRawData + text.Misc_VirtualSize]
    # instruction lea: 48 8d 0d/15/05/1d disp32 (rip) - search disp32 equals va - (instr_va+7) for lea len 7
    hits = []
    for off in range(len(raw)-4):
        disp = struct.unpack_from('<i', raw, off)[0]
        # candidate instr end = off+4, instruction start could be off-3 (lea len 7)
        for ilen in (6,7,8):
            if disp == va - (base + start + off + 4):
                hits.append(off - (ilen-4))
                break
    # dedupe
    hs = sorted(set(hits))
    print("refs at VAs:", [hex(base+start+h) for h in hs[:20]])
