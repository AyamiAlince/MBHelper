import pefile, capstone, sys

path = r"C:\Program Files\Honor\HunterCamp\HNSDK.dll"
pe = pefile.PE(path, fast_load=False)
imgbase = pe.OPTIONAL_HEADER.ImageBase

exports = {}
for e in pe.DIRECTORY_ENTRY_EXPORT.symbols:
    if e.name:
        exports[e.name.decode(errors='ignore')] = imgbase + e.address

md = capstone.Cs(capstone.CS_ARCH_X86, capstone.CS_MODE_64)

def get_str(addr):
    try:
        off = addr - imgbase
        data = pe.get_data(off, 80)
        s = data.split(b'\x00')[0]
        try:
            return s.decode('utf-8')
        except:
            return s.decode('latin1')
    except Exception:
        return None

def disasm(name, maxins=120):
    if name not in exports:
        print("no export", name); return
    addr = exports[name]
    data = pe.get_data(addr - imgbase, 0x800)
    print("=" * 24, name, hex(addr))
    n = 0
    for ins in md.disasm(data, addr):
        print("  %x: %s %s" % (ins.address, ins.mnemonic, ins.op_str))
        n += 1
        if ins.mnemonic == 'ret' and n > 4:
            break
        if n >= maxins:
            print("  ... truncated")
            break

for n in sys.argv[1:]:
    disasm(n)
