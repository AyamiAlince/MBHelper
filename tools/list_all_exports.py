import pefile
p=r"C:\Program Files\Honor\HunterCamp\HNSDK.dll"
pe=pefile.PE(p,fast_load=True)
pe.parse_data_directories(directories=[pefile.DIRECTORY_ENTRY['IMAGE_DIRECTORY_ENTRY_EXPORT']])
names=[e.name.decode(errors='ignore') for e in pe.DIRECTORY_ENTRY_EXPORT.symbols if e.name]
print(len(names))
for n in names: print(n)
