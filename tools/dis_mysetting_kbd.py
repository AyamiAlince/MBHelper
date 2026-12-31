import pefile, capstone, struct, sys
p = r"C:\Program Files\Honor\PCManager\plugins\hn_plugin_mysetting.dll"
pe = pefile.PE(p)
data = pe.__data__
base = pe.OPTIONAL_HEADER.ImageBase
text = None
for sec in pe.sections:
    if sec.Name.startswith(b'.text'):
        text = sec; break
raw = data[text.PointerToRawData: text.PointerToRawData + text.Misc_VirtualSize]
tva = base + text.VirtualAddress
md = capstone.Cs(capstone.CS_ARCH_X86, capstone.CS_MODE_64)
for needle in [b"KeyboardLightModeGetting", b"KeyboardLightGetting"]:
    i = data.find(needle)
    print("STRING", needle, hex(i))
    if i < 0: continue
    va = base + pe.get_rva_from_offset(i)
    refs = []
    for off in range(len(raw)-4):
        disp = struct.unpack_from('<i', raw, off)[0]
        if disp == va - (tva + off + 4):
            refs.append(tva + off)
    print("refs:", [hex(r) for r in refs])
    for r in refs[:2]:
        start = r - 0x120
        off = pe.get_offset_from_rva(start - base)
        for ins in md.disasm(data[off:off+0x300], start):
            print("%x: %s %s" % (ins.address, ins.mnemonic, ins.op_str))
        print("="*40)
