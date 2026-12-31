import pefile, capstone
path = r"C:\Program Files\Honor\HunterCamp\HNSDK.dll"
pe = pefile.PE(path, fast_load=False)
base = pe.OPTIONAL_HEADER.ImageBase
md = capstone.Cs(capstone.CS_ARCH_X86, capstone.CS_MODE_64)
syms = {e.name.decode(): e.address for e in pe.DIRECTORY_ENTRY_EXPORT.symbols if e.name}
for n in ["HNSDK_AdjustSmartFan","HNSDK_SetCosFanStatus","HNSDK_SetCostomFanData","HNSDK_SetFanFull","HNSDK_GetFanSpeed","HNSDK_GetHunterSurpportFanLevel","HNSDK_IsFanLevelEnable","HNSDK_GetPerformanceMode","HNSDK_GetSupportMode","HNSDK_SetPerformanceMode","HNSDK_IsHunterModAble"]:
    va = base + syms[n]
    print("="*10, n, hex(va))
    rva = va - base
    off = pe.get_offset_from_rva(rva)
    data = pe.__data__[off:off+0x120]
    for ins in md.disasm(data, va):
        print("  %x: %s %s" % (ins.address, ins.mnemonic, ins.op_str))
        if ins.mnemonic == "ret": break
