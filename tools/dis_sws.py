# -*- coding: utf-8 -*-
import pefile, capstone, sys
sys.stdout.reconfigure(encoding='utf-8')

path = r'C:\Program Files\Honor\PCManager\SpatialForManagerApi.dll'
pe = pefile.PE(path)
pe.parse_data_directories(directories=[pefile.DIRECTORY_ENTRY['IMAGE_DIRECTORY_ENTRY_EXPORT']])
base = pe.OPTIONAL_HEADER.ImageBase
md = capstone.Cs(capstone.CS_ARCH_X86, capstone.CS_MODE_64)

targets = {}
for e in pe.DIRECTORY_ENTRY_EXPORT.symbols:
    if e.name:
        nm = e.name.decode()
        if nm in ('SwsGetSpeakerMode', 'SwsGetHpMode', 'SwsSetSpeakerMode', 'SwsSetHpMode', 'SwsSetModeFromOSTurbo'):
            targets[nm] = e.address

for nm, rva in targets.items():
    print('==========', nm, hex(base + rva))
    data = pe.get_data(rva, 0x120)
    for ins in md.disasm(data, base + rva):
        print('  %x: %s %s' % (ins.address, ins.mnemonic, ins.op_str))
        if ins.mnemonic == 'ret':
            break
