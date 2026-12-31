import pefile, capstone
path = r"C:\Program Files\Honor\HunterCamp\HNSDK.dll"
pe = pefile.PE(path, fast_load=False)
base = pe.OPTIONAL_HEADER.ImageBase
md = capstone.Cs(capstone.CS_ARCH_X86, capstone.CS_MODE_64)
syms = {e.name.decode(): e.address for e in pe.DIRECTORY_ENTRY_EXPORT.symbols if e.name}
for n in ["HNSDK_SetPerformanceMode","HNSDK_GetSupportMode"]:
    va = base + syms[n]
    print("="*8, n, hex(va))
    rva = va - base
    off = pe.get_offset_from_rva(rva)
    data = pe.__data__[off:off+0x200]
    for ins in md.disasm(data, va):
        if ins.mnemonic in ("call","cmp","mov","lea","test","jmp","je","jne","jbe","ja","ret") and ("rip" in ins.op_str or "eax" in ins.op_str or "word" in ins.op_str or "byte" in ins.op_str or ins.mnemonic=="call"):
            print("  %x: %s %s" % (ins.address, ins.mnemonic, ins.op_str))
