# -*- coding: utf-8 -*-
import ctypes, sys
sys.stdout.reconfigure(encoding='utf-8')
p = r'C:\Program Files\Honor\PCManager\SpatialForManagerApi.dll'
try:
    dll = ctypes.WinDLL(p)
except Exception as e:
    print('load fail', e); raise SystemExit
sp = ctypes.c_int(0); hp = ctypes.c_int(0)
for fn in ['SwsGetSpeakerMode', 'SwsGetHpMode']:
    f = getattr(dll, fn)
    f.argtypes = [ctypes.POINTER(ctypes.c_int)]; f.restype = ctypes.c_int
    r = f(ctypes.byref(sp if 'Speaker' in fn else hp))
    print(fn, 'ret', r, 'sp', sp.value, 'hp', hp.value)

for fn, name in [('SwsSetSpeakerMode', 'speaker'), ('SwsSetHpMode', 'hp')]:
    f = getattr(dll, fn)
    f.argtypes = [ctypes.c_int]; f.restype = ctypes.c_int
    for mode in [0, 1, 2, 3, 4, 8, 0xb]:
        r = f(mode)
        print(fn, mode, '->', r)
        ctypes.windll.kernel32.Sleep(120)
