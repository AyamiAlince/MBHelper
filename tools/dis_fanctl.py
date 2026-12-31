import pefile, capstone
path = r"C:\Program Files\Honor\HunterCamp\HNSDK.dll"
pe = pefile.PE(path, fast_load=False)
base = pe.OPTIONAL_HEADER.ImageBase
md = capstone.Cs(capstone.CS_ARCH_X86, capstone.CS_MODE_64)
syms = {e.name.decode(): e.address for e in pe.DIRECTORY_ENTRY_EXPORT.symbols if e.name}
for n in ["ctlEnumFans","ctlFanGetConfig","ctlFanGetProperties","ctlFanGetState","ctlFanSetDefaultMode","ctlFanSetFixedSpeedMode","ctlFanSetSpeedTableMode"]:
    va = base + syms[n]
    print("="*10, n, hex(va))
    off = pe.get_offset_from_rva(va - base)
    data = pe.__data__[off:off+0x160]
    for ins in md.disasm(data, va):
        print("  %x: %s %s" % (ins.address, ins.mnemonic, ins.op_str))
        if ins.mnemonic == "ret": break
