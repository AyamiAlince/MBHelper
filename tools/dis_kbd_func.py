import pefile, capstone
p = r"C:\Program Files\Honor\PCManager\plugins\MonSysPerfPlugin.dll"
pe = pefile.PE(p)
base = pe.OPTIONAL_HEADER.ImageBase
md = capstone.Cs(capstone.CS_ARCH_X86, capstone.CS_MODE_64)
start_va = 0x18007b000
size = 0x1100
off = pe.get_offset_from_rva(start_va - base)
data = pe.__data__[off:off+size]
for ins in md.disasm(data, start_va):
    print("%x: %s %s" % (ins.address, ins.mnemonic, ins.op_str))
