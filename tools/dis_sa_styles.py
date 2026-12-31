# -*- coding: utf-8 -*-
import pefile, capstone, sys
sys.stdout.reconfigure(encoding='utf-8')

path = r'C:\Program Files\Honor\PCManager\plugins\AdjustSmartAudioScenes.dll'
pe = pefile.PE(path)
base = pe.OPTIONAL_HEADER.ImageBase
d = pe.get_memory_mapped_image()
md = capstone.Cs(capstone.CS_ARCH_X86, capstone.CS_MODE_64)
text = [s for s in pe.sections if s.Name.rstrip(b'\x00').decode() == '.text'][0]
code = pe.get_data(text.VirtualAddress, text.Misc_VirtualSize)

for name in ['StereoSoundStyle', 'DtsSoundStyle', 'PlayOutEffect', 'EarphoneStyle', 'DtsSoundEffectStatus', 'MicScene', 'CallNoiseStatus']:
    rva = d.find(name.encode('utf-16le'))
    print('=====', name, hex(rva) if rva >= 0 else None)
    if rva < 0:
        continue
    hits = []
    for ins in md.disasm(code, base + text.VirtualAddress):
        if ins.mnemonic == 'lea' and 'rip' in ins.op_str:
            try:
                t = ins.address + ins.size + int(ins.op_str.split('rip + ')[1].split(']')[0], 16)
            except Exception:
                continue
            if t == base + rva:
                hits.append(ins.address)
    print('refs', [hex(h) for h in hits])
    for h in hits[:6]:
        print('  ---', hex(h))
        off = h - base - 0x80
        for ins in md.disasm(pe.get_data(off, 0x1a0), h - 0x80):
            print('   %x: %s %s' % (ins.address, ins.mnemonic, ins.op_str))
