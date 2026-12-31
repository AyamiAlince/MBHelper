import pefile
p=r"C:\Program Files\Honor\BasicService\HardwareSdk.dll"
pe=pefile.PE(p,fast_load=True)
pe.parse_data_directories(directories=[pefile.DIRECTORY_ENTRY['IMAGE_DIRECTORY_ENTRY_EXPORT']])
names=[]
for e in pe.DIRECTORY_ENTRY_EXPORT.symbols:
    n=(e.name or b'').decode(errors='ignore')
    if any(k in n.lower() for k in ['kbd','key','light','back','led']):
        names.append(n)
print(len(names))
for n in names[:80]: print(n)
