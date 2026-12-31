import pefile, capstone, glob, os
files = glob.glob(r"C:\Program Files\Honor\PCManager\plugins\*.dll") + glob.glob(r"C:\Program Files\Honor\PCManager\*.dll")
for p in files:
    try:
        pe = pefile.PE(p, fast_load=True)
        data = pe.__data__
        if b'\x06\x14' not in data and b'\x06\x13' not in data: continue
        base = pe.OPTIONAL_HEADER.ImageBase
        md = capstone.Cs(capstone.CS_ARCH_X86, capstone.CS_MODE_64)
        for s in pe.sections:
            if not s.Name.startswith(b'.text'): continue
            raw = data[s.PointerToRawData: s.PointerToRawData + s.Misc_VirtualSize]
            tva = base + s.VirtualAddress
            for ins in md.disasm(raw, tva):
                if '0x1406' in ins.op_str or '0x1306' in ins.op_str:
                    print(os.path.basename(p), "%x: %s %s" % (ins.address, ins.mnemonic, ins.op_str))
    except Exception as e:
        pass
