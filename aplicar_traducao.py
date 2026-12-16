"""
Aplica a tradução PT-BR ao Terraforming Mars (Steam / Asmodee Digital).

Substitui a coluna "English" do I2Languages (dentro de data.unity3d) pelos
textos em português da pasta pt/. Com o jogo em "English", tudo aparece em PT-BR.

Uso:
    python aplicar_traducao.py            -> aplica a tradução
    python aplicar_traducao.py --restaurar -> volta o arquivo original
    python aplicar_traducao.py --exportar  -> (re)gera en/*.json a partir do jogo

Requer: pip install UnityPy
Depois de uma atualização do jogo pela Steam, basta rodar de novo (o script
faz um novo backup se o arquivo original mudou).
"""
import glob
import hashlib
import json
import os
import shutil
import struct
import sys

import UnityPy

AQUI = os.path.dirname(os.path.abspath(__file__))
JOGO = r"D:\SteamLibrary\steamapps\common\Terraforming Mars\TerraformingMars_Data"
BUNDLE = os.path.join(JOGO, "data.unity3d")
BACKUP = os.path.join(AQUI, "backup", "data.unity3d.original")
MARCA = os.path.join(AQUI, "backup", "aplicado.sha1")
IDX_INGLES = 0
TAMANHO_CHUNK = 12000


# ---------- leitura/escrita do formato serializado do I2 LanguageSourceAsset ----------
class Leitor:
    def __init__(self, b):
        self.b, self.p = b, 0

    def i32(self):
        v = struct.unpack_from("<i", self.b, self.p)[0]
        self.p += 4
        return v

    def alinhar(self):
        self.p = (self.p + 3) & ~3

    def bruto(self):
        n = self.i32()
        v = self.b[self.p:self.p + n]
        self.p += n
        self.alinhar()
        return v

    def texto(self):
        return self.bruto().decode("utf-8")


def ser_texto(s):
    d = s.encode("utf-8")
    pad = (-len(d)) % 4
    return struct.pack("<i", len(d)) + d + b"\0" * pad


def ser_bytes(d):
    pad = (-len(d)) % 4
    return struct.pack("<i", len(d)) + d + b"\0" * pad


def analisar(b):
    r = Leitor(b)
    r.p = 12 + 4 + 12            # m_GameObject, m_Enabled, m_Script
    r.texto()                    # m_Name
    r.p += 12                    # flags do LanguageSourceData + lista vazia
    inicio_termos = r.p
    termos = []
    for _ in range(r.i32()):
        chave = r.texto()
        tipo = r.i32()
        idiomas = [r.texto() for _ in range(r.i32())]
        flags = r.bruto()
        toque = [r.texto() for _ in range(r.i32())]
        termos.append([chave, tipo, idiomas, flags, toque])
    return b[:inicio_termos], termos, b[r.p:]


def montar(cabeca, termos, cauda):
    out = [cabeca, struct.pack("<i", len(termos))]
    for chave, tipo, idiomas, flags, toque in termos:
        out.append(ser_texto(chave))
        out.append(struct.pack("<i", tipo))
        out.append(struct.pack("<i", len(idiomas)))
        out.extend(ser_texto(s) for s in idiomas)
        out.append(ser_bytes(flags))
        out.append(struct.pack("<i", len(toque)))
        out.extend(ser_texto(s) for s in toque)
    out.append(cauda)
    return b"".join(out)


# ---------- utilidades ----------
def sha1(caminho):
    h = hashlib.sha1()
    with open(caminho, "rb") as f:
        for bloco in iter(lambda: f.read(1 << 20), b""):
            h.update(bloco)
    return h.hexdigest()


def achar_i2(env):
    for obj in env.objects:
        if obj.type.name != "MonoBehaviour" or obj.byte_size < 100000:
            continue
        raw = obj.get_raw_data()
        if b"I2Languages" in raw[:64]:
            return obj, raw
    raise SystemExit("I2Languages não encontrado no bundle.")


def carregar_pt():
    pt = {}
    for arq in sorted(glob.glob(os.path.join(AQUI, "pt", "*.json"))):
        with open(arq, encoding="utf-8") as f:
            pt.update(json.load(f))
    return pt


def garantir_backup():
    os.makedirs(os.path.dirname(BACKUP), exist_ok=True)
    atual = sha1(BUNDLE)
    aplicado = open(MARCA).read().strip() if os.path.exists(MARCA) else None
    if not os.path.exists(BACKUP):
        shutil.copy2(BUNDLE, BACKUP)
    elif atual != aplicado and atual != sha1(BACKUP):
        # o jogo foi atualizado: o arquivo atual é o novo original
        print("Jogo atualizado detectado; renovando backup.")
        shutil.copy2(BUNDLE, BACKUP)


# ---------- comandos ----------
def exportar():
    env = UnityPy.load(BACKUP if os.path.exists(BACKUP) else BUNDLE)
    _, raw = achar_i2(env)
    _, termos, _ = analisar(raw)
    for f in glob.glob(os.path.join(AQUI, "en", "*.json")):
        os.remove(f)
    chunk, tam, n = {}, 0, 0
    for chave, _, idiomas, _, _ in termos:
        if chave.split("/")[0] in ("Legal", "Credits"):
            continue
        chunk[chave] = idiomas[IDX_INGLES]
        tam += len(idiomas[IDX_INGLES]) + len(chave)
        if tam >= TAMANHO_CHUNK:
            json.dump(chunk, open(os.path.join(AQUI, "en", f"{n:02d}.json"), "w", encoding="utf-8"),
                      ensure_ascii=False, indent=0)
            chunk, tam, n = {}, 0, n + 1
    if chunk:
        json.dump(chunk, open(os.path.join(AQUI, "en", f"{n:02d}.json"), "w", encoding="utf-8"),
                  ensure_ascii=False, indent=0)
    print(f"{len(termos)} termos exportados em {n + 1} arquivos.")


def aplicar():
    garantir_backup()
    pt = carregar_pt()
    env = UnityPy.load(BACKUP)
    obj, raw = achar_i2(env)
    cabeca, termos, cauda = analisar(raw)
    assert montar(cabeca, termos, cauda) == raw, "falha na verificação de ida-e-volta"
    trocados = 0
    for t in termos:
        novo = pt.get(t[0])
        if novo is not None and novo != t[2][IDX_INGLES]:
            t[2][IDX_INGLES] = novo
            trocados += 1
    novo_raw = montar(cabeca, termos, cauda)
    # verificação
    _, conf, _ = analisar(novo_raw)
    assert len(conf) == len(termos)
    obj.set_raw_data(novo_raw)
    tmp = BUNDLE + ".tmp"
    with open(tmp, "wb") as f:
        f.write(env.file.save(packer="lz4"))
    os.replace(tmp, BUNDLE)
    with open(MARCA, "w") as f:
        f.write(sha1(BUNDLE))
    print(f"Tradução aplicada: {trocados} de {len(termos)} textos em PT-BR.")


def restaurar():
    if not os.path.exists(BACKUP):
        raise SystemExit("Backup não encontrado.")
    shutil.copy2(BACKUP, BUNDLE)
    if os.path.exists(MARCA):
        os.remove(MARCA)
    print("Arquivo original restaurado.")


if __name__ == "__main__":
    if "--restaurar" in sys.argv:
        restaurar()
    elif "--exportar" in sys.argv:
        exportar()
    else:
        aplicar()
