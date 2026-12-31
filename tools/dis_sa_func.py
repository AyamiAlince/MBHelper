# -*- coding: utf-8 -*-
import pefile, capstone, sys
sys.stdout.reconfigure(encoding='utf-8')
path = r'C:\Program Files\Honor\PCManager\plugins\SmartAudioPlugin.dll'
pe = pefile.PE(path)
base = pe.OPTIONAL_HEADER.ImageBase
md = capstone.Cs(capstone.CS_ARCH_X86, capstone.CS_MODE_64)
start = 0x180018c00
data = pe.get_data(start - base, 0x400)
for ins in md.disasm(data, start):
    print('%x: %s %s' % (ins.address, ins.mnemonic, ins.op_str))
