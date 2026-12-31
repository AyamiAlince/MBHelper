# -*- coding: utf-8 -*-
import re, os, sys
sys.stdout.reconfigure(encoding='utf-8')
base = r'C:\Program Files\Honor\PCManager\res'
for root, dirs, files in os.walk(base):
    for f in files:
        if f.lower().endswith('.xml'):
            p = os.path.join(root, f)
            try:
                d = open(p, encoding='utf-8', errors='replace').read()
            except Exception:
                continue
            if 'IDS_SMART_AUDIO' in d or 'SmartAudio' in d:
                print('==', os.path.relpath(p, base))
