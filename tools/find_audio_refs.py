# -*- coding: utf-8 -*-
import pefile, capstone, sys, re
sys.stdout.reconfigure(encoding='utf-8')

def find_refs(path, needle, limit=40):
    pe = pefile.PE(path)
    base = pe.OPTIONAL_HEADER.ImageBase
    d = pe.get_memory_mapped_image()
    rva = d.find(needle.encode('utf-16le'))
    print('==', path, needle, 'rva', hex(rva) if rva >= 0 else None)
    if rva < 0:
        return
    text = None
    for s in pe.sections:
        name = s.Name.rstrip(b'\x00').decode()
        if name == '.text':
            text = s
    md = capstone.Cs(capstone.CS_ARCH_X86, capstone.CS_MODE_64)
    start = text.VirtualAddress
    code = pe.get_data(start, text.Misc_VirtualSize)
    hits = []
    for ins in md.disasm(code, base + start):
        if ins.mnemonic == 'lea' and 'rip' in ins.op_str:
            try:
                target = ins.address + ins.size + int(ins.op_str.split('rip + ')[1].split(']')[0], 16)
            except Exception:
                continue
            if target == base + rva:
                hits.append(ins.address)
    print('  refs:', [hex(h) for h in hits][:limit])
    for h in hits[:limit]:
        print('   --- around', hex(h))
        off = h - base
        data = pe.get_data(off - 0x60, 0x120)
        for ins in md.disasm(data, h - 0x60):
            if abs(ins.address - h) <= 0x50:
                print('     %x: %s %s' % (ins.address, ins.mnemonic, ins.op_str))

find_refs(r'C:\Program Files\Honor\PCManager\plugins\SmartAudioPlugin.dll', 'DtsSoundStyle')
find_refs(r'C:\Program Files\Honor\PCManager\plugins\SmartAudioPlugin.dll', 'StereoSoundStyle')
