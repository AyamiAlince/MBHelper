import pefile, capstone, sys, re

path = r"C:\Program Files\Honor\HunterCamp\HNSDK.dll"
pe = pefile.PE(path, fast_load=False)
imgbase = pe.OPTIONAL_HEADER.ImageBase

exports = {}
for e in pe.DIRECTORY_ENTRY_EXPORT.symbols:
    if e.name:
        exports[e.name.decode(errors='ignore')] = imgbase + e.address

md = capstone.Cs(capstone.CS_ARCH_X86, capstone.CS_MODE_64)

def scan(name, maxins=200):
    if name not in exports:
        print("no export", name); return
    addr = exports[name]
    data = pe.get_data(addr - imgbase, 0x1200)
    hits = []
    n = 0
    for ins in md.disasm(data, addr):
        t = ins.op_str
        m = re.search(r'0x([0-9a-f]{2,4})\b', t)
        if ins.mnemonic in ('mov', 'movzx', 'movabs', 'and', 'or', 'cmp') and ('word ptr' in t or 'byte ptr' in t) and m:
            hits.append("%x: %s %s" % (ins.address, ins.mnemonic, t))
        n += 1
        if n >= maxins: break
    print("=" * 24, name, hex(addr))
    for h in hits[:40]:
        print("  ", h)

for n in sys.argv[1:]:
    scan(n)
