import pefile, capstone, sys

path = r"C:\Program Files\Honor\HunterCamp\HNSDK.dll"
pe = pefile.PE(path, fast_load=False)
imgbase = pe.OPTIONAL_HEADER.ImageBase
exports = {}
for e in pe.DIRECTORY_ENTRY_EXPORT.symbols:
    if e.name:
        exports[e.name.decode(errors='ignore')] = imgbase + e.address
md = capstone.Cs(capstone.CS_ARCH_X86, capstone.CS_MODE_64)

name = sys.argv[1]
nbytes = int(sys.argv[2], 16) if len(sys.argv) > 2 else 0x300
addr = exports[name]
data = pe.get_data(addr - imgbase, nbytes)
print("=" * 20, name, hex(addr))
for ins in md.disasm(data, addr):
    print("  %x: %s %s" % (ins.address, ins.mnemonic, ins.op_str))
