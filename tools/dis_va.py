import pefile, capstone, sys

path = r"C:\Program Files\Honor\HunterCamp\HNSDK.dll"
pe = pefile.PE(path, fast_load=False)
imgbase = pe.OPTIONAL_HEADER.ImageBase
md = capstone.Cs(capstone.CS_ARCH_X86, capstone.CS_MODE_64)

addr = int(sys.argv[1], 16)
nbytes = int(sys.argv[2], 16) if len(sys.argv) > 2 else 0x300
# convert VA to file offset
rva = addr - imgbase
off = pe.get_offset_from_rva(rva)
data = pe.__data__[off:off + nbytes]
print("=" * 20, hex(addr))
for ins in md.disasm(data, addr):
    print("  %x: %s %s" % (ins.address, ins.mnemonic, ins.op_str))
