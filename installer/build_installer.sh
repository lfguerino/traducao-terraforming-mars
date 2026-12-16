#!/bin/sh
# Gera o instalador .exe com a tradução (pt/*.json) embutida.
# Uso: ./build_installer.sh [versao]   (padrão 1.0)
set -e
cd "$(dirname "$0")"
VER=${1:-1.0}
CSC=/c/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe
mkdir -p build ../release
python -c "
import gzip,glob,json,struct,sys
d={}
for f in sorted(glob.glob('../pt/*.json')): d.update(json.load(open(f,encoding='utf-8')))
with gzip.open('build/traducao.bin.gz','wb',9) as o:
    o.write(b'TMPT'+struct.pack('<i',len(d)))
    for k,v in d.items():
        for s in (k,v):
            b=s.encode('utf-8'); o.write(struct.pack('<i',len(b))+b)
print(len(d),'textos embutidos')
"
build() { # \$1 nível de execução, \$2 saída, \$3 alvo
  sed "s/LEVEL/$1/" app.manifest > build/app.manifest
  "$CSC" -nologo -target:$3 -codepage:65001 -optimize -win32manifest:build/app.manifest -out:"$2" \
    -r:System.Windows.Forms.dll -r:System.Drawing.dll \
    -resource:build/traducao.bin.gz,traducao.bin.gz \
    Instalador.cs Patcher.cs
}
build requireAdministrator "../release/Instalar_Traducao_Terraforming_Mars_v$VER.exe" winexe
build asInvoker build/teste_sem_admin.exe winexe
build asInvoker build/teste_console.exe exe
ls -la ../release
