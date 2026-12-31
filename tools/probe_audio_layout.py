# -*- coding: utf-8 -*-
import re, os, sys
sys.stdout.reconfigure(encoding='utf-8')
base = r'C:\Program Files\Honor\PCManager\res\layout'
files = ['DtsSoundEffectStyleSelectWnd.xml', 'SmartAudioStereoStyleSelectWnd.xml',
         'SmartAudioEarphoneStyleSelectWnd.xml', 'EarphoneSoundEffects.xml', 'SmartAudioMainNew.xml']
for f in files:
    p = os.path.join(base, f)
    if not os.path.exists(p):
        print('MISSING', f); continue
    d = open(p, encoding='utf-8', errors='replace').read()
    print('=' * 12, f, len(d))
    cn = sorted(set(re.findall(r'[\u4e00-\u9fff][\u4e00-\u9fffA-Za-z0-9 ]{0,20}', d)))
    print(' CN:', ' | '.join(cn)[:800])
    ids = sorted(set(re.findall(r'id="([^"]+)"', d)))
    print(' ids:', ' | '.join(ids)[:500])
