# Tradução Terraforming Mars

🌐 **Site:** https://lfguerino.github.io/traducao-terraforming-mars/

Tradução de fã para **português do Brasil** do jogo **Terraforming Mars** (versão Steam, PC).

> Projeto não oficial, sem vínculo com a Asmodee, a FryxGames ou a Lucky Hammers. Você precisa ter o jogo original.
> Nenhum arquivo do jogo é distribuído aqui, só a tradução.

## Download e instalação

1. Baixe o instalador na página de [**Releases**](../../releases/latest):
   `Instalar_Traducao_Terraforming_Mars_v1.0.exe`
2. Feche o jogo e execute o instalador. Ele encontra a pasta do jogo na Steam sozinho, mas você pode escolher outra.
3. Abra o jogo e, nas opções, deixe o idioma em **English**. Os textos aparecem em português.

Para remover, use **Configurações → Aplicativos instalados** do Windows ou o arquivo
`Desinstalar_Traducao_Terraforming_Mars.exe`, que fica na pasta do jogo. O arquivo original, guardado durante a instalação, é restaurado.

**Atualizações da Steam:** quando o jogo é atualizado (ou quando você usa "Verificar integridade dos arquivos"), o texto volta ao inglês. É só rodar o instalador de novo.

Opções de linha de comando do instalador:

| Comando | Efeito |
|---|---|
| `Instalar_...exe /silent [pasta]` | instala sem janelas |
| `Instalar_...exe /uninstall [pasta] [/silent]` | remove a tradução e restaura o original |

> O Windows SmartScreen pode avisar que o programa é de um "editor desconhecido", porque o instalador não tem assinatura digital.
> Clique em **Mais informações → Executar assim mesmo**.

## O que está traduzido

2.995 textos (34 mil palavras): todo o texto do jogo, menos os termos legais e os créditos.

| Parte | Situação |
|---|---|
| Cartas de projeto: nomes, efeitos, requisitos e ambientação | ✅ |
| Corporações e prelúdios | ✅ |
| Venus Next, Colônias, mapas Hellas e Elysium, cartas promocionais | ✅ |
| Regras completas e os 7 tutoriais | ✅ |
| Menus, opções, dicas, histórico, conquistas, loja e mensagens | ✅ |
| Nomes próprios (Olympus Mons, Ecoline, Stratopolis…) | mantidos no original |
| Termos de uso, privacidade e créditos | mantidos no original |
| Telas da conta Asmodee (login, chat, notificações) | em inglês (ficam fora do jogo) |

Convenções: TR (Classificação de Terraformação), MC (megacréditos), PV (pontos de vitória), peça (*tile*), nível (*step*),
símbolo (*tag*), projetos padrão, marcos, premiações, geração, Flutuador (*floater*), comprar carta (*draw*), "AÇÃO:" / "EFEITO:".

Achou um erro ou texto cortado? Abra uma [issue](../../issues) com a frase e onde ela aparece.

## Como funciona

O jogo é feito em Unity 6 e guarda todos os textos no recurso `I2Languages` (I2 Localization), dentro de
`TerraformingMars_Data/data.unity3d`. Os idiomas são fixos no código (en, fr, de, es, it, sv), então a tradução
**substitui a coluna English**.

O instalador (`installer/`, C# WinForms) leva só os textos em português, embutidos, e aplica tudo no computador do usuário:

1. Guarda uma cópia do `data.unity3d` original (`data.unity3d.original_backup`).
2. Lê o bundle UnityFS e descomprime (LZ4) só os blocos a partir do `resources.assets`.
3. Reescreve o objeto `I2Languages` com os textos em português e ajusta os offsets do SerializedFile.
4. Grava o bundle de novo. Os blocos anteriores são copiados byte a byte, e o trecho alterado fica sem compressão.

Assim o patch leva menos de um segundo e funciona mesmo se o jogo ganhar textos novos: as chaves são casadas por nome.
O número de versão e o código do jogo não são alterados, então o modo online continua funcionando.

## Gerar a partir do código-fonte

Requisitos: Windows com Git Bash e Python 3. Para o instalador, basta o `csc.exe` do .NET Framework 4, que já vem no Windows.

```sh
installer/build_installer.sh 1.0     # gera release/Instalar_Traducao_Terraforming_Mars_v1.0.exe
```

Para desenvolvimento, o `aplicar_traducao.py` (requer `pip install UnityPy`) exporta o inglês do jogo para `en/*.json`
(`--exportar`), aplica `pt/*.json` direto no jogo e restaura o original (`--restaurar`).

| Arquivo / pasta | Conteúdo |
|---|---|
| `pt/*.json` | traduções no formato `{ "chave do termo": "texto em português" }` |
| `installer/Instalador.cs` | assistente de instalação e desinstalação |
| `installer/Patcher.cs` | leitura e escrita do UnityFS, do SerializedFile e do I2 |
| `aplicar_traducao.py` | ferramenta de desenvolvimento (UnityPy) |
| `docs/` | site publicado no GitHub Pages |

## Créditos

- Tradução: **lfguerino**

*Terraforming Mars* © FryxGames. Versão digital © Asmodee Digital. Todos os direitos do jogo pertencem aos seus donos.
