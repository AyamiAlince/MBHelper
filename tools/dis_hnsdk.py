import pefile, capstone, sys, struct

path = r"C:\Program Files\Honor\HunterCamp\HNSDK.dll"
pe = pefile.PE(path, fast_load=True)
pe.parse_data_directories(directories=[pefile.DIRECTORY_ENTRY['IMAGE_DIRECTORY_ENTRY_EXPORT']])
imgbase = pe.OPTIONAL_HEADER.ImageBase

exports = {}
for e in pe.DIRECTORY_ENTRY_EXPORT.symbols:
    exports[e.name.decode(errors='ignore')] = imgbase + e.address

md = capstone.Cs(capstone.CS_ARCH_X86, capstone.CS_MODE_64)
md.detail = False

def disasm(name, maxbytes=0x300):
    if name not in exports:
        print("no export", name); return
    addr = exports[name]
    data = pe.get_data(addr - imgbase, maxbytes)
    print("=" * 20, name, hex(addr))
    for ins in md.disasm(data, addr):
        line = "  %x: %s %s" % (ins.address, ins.mnemonic, ins.op_str)
        print(line)
        if ins.mnemonic == 'ret' or ins.mnemonic == 'int3':
            break

for n in sys.argv[1:]:
    disasm(n)
