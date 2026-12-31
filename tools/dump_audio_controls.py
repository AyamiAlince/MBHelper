# -*- coding: utf-8 -*-
import re, os, sys
sys.stdout.reconfigure(encoding='utf-8')
base = r'C:\Program Files\Honor\PCManager\res\layout'
files = ['SpeakerPlaybackEffect.xml', 'ExternalSoundEffects.xml', 'MicrophonePickupEffect.xml',
         'CallEndNoiseReduction.xml', 'AiVoiceprintNoiseReduction.xml',
         'SmartAudioPop.xml', 'DtsSoundEffectStyleSelectWnd.xml',
         'SmartAudioStereoStyleSelectWnd.xml', 'SmartAudioEarphoneStyleSelectWnd.xml']
for f in files:
    p = os.path.join(base, f)
    if not os.path.exists(p):
        print('MISS', f); continue
    d = open(p, encoding='utf-8', errors='replace').read()
    print('=' * 14, f, len(d))
    for m in re.finditer(r'name="([^"]+)"[^>]*text="([^"]*)"', d):
        print('   ', m.group(1), '=>', m.group(2)[:90])
    for m in re.finditer(r'name="([^"]+)"', d):
        if 'Switch' in m.group(1) or 'Toggle' in m.group(1) or 'Combo' in m.group(1) or 'Option' in m.group(1):
            print('   #', m.group(1))
