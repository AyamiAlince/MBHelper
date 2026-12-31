import pefile, capstone
for p in [r"C:\Program Files\Honor\PCManager\plugins\hn_plugin_mysetting.dll"]:
    pe = pefile.PE(p)
    data = pe.__data__
    base = pe.OPTIONAL_HEADER.ImageBase
    md = capstone.Cs(capstone.CS_ARCH_X86, capstone.CS_MODE_64)
    text = [s for s in pe.sections if s.Name.startswith(b'.text')][0]
    raw = data[text.PointerToRawData: text.PointerToRawData + text.Misc_VirtualSize]
    tva = base + text.VirtualAddress
    for ins in md.disasm(raw, tva):
        if ins.mnemonic in ('mov',) and ('0x1406' in ins.op_str or '0x1306' in ins.op_str or '0x1106' in ins.op_str or '0x1206' in ins.op_str):
            print("%x: %s %s" % (ins.address, ins.mnemonic, ins.op_str))
