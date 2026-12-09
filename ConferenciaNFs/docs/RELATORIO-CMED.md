# Relatório técnico — Consulta CMED/ANVISA e integração ao ConferenciaNFs

> Estado em 07/12/2026: a consulta CMED entrou no ConferenciaNFs na versão 1.0.40. Este arquivo permanece o registro técnico de como o protótipo Python foi lido e portado. Não é a lista do que falta fazer. O estado do aplicativo e os próximos passos estão em `PONTO-CLASSES.md` e no `README.md`.

**Data do relatório original:** 16/11/2026
**Autor:** sessão de engenharia (OpenCode)
**Escopo:** documentar, função por função, como o aplicativo de teste `consulta-cmed` foi construído e como portá-lo para o `ConferenciaNFs` (C# / .NET 8 / WPF / PostgreSQL), sem escrever nada no ERP VSM.

> Este documento foi escrito para ser executado por outro agente (Cursor). Todos os caminhos, assinaturas, DDLs e trechos de código são copiáveis. Onde houver decisão de projeto, o motivo está explicitado.

---

## Índice

1. [Resumo executivo](#1-resumo-executivo)
2. [O que foi construído](#2-o-que-foi-construído)
3. [A fonte de dados CMED/ANVISA](#3-a-fonte-de-dados-cmedanvisa)
4. [Formato exato da planilha](#4-formato-exato-da-planilha)
5. [Modelo de dados SQLite (base do teste)](#5-modelo-de-dados-sqlite-base-do-teste)
6. [Referência completa das funções — `cmed_db.py`](#6-referência-completa-das-funções--cmed_dbpy)
7. [Referência completa — `app.py` (GUI e CLI)](#7-referência-completa--apppy-gui-e-cli)
8. [Algoritmos, decisões e armadilhas](#8-algoritmos-decisões-e-armadilhas)
9. [Valores de ouro para teste](#9-valores-de-ouro-para-teste)
10. [Integração no ConferenciaNFs — visão geral](#10-integração-no-conferencianfs--visão-geral)
11. [DDL PostgreSQL](#11-ddl-postgresql)
12. [Código C# — modelos e utilitários](#12-código-c--modelos-e-utilitários)
13. [Código C# — importador ClosedXML](#13-código-c--importador-closedxml)
14. [Código C# — repositório](#14-código-c--repositório)
15. [Código C# — comparador de preços](#15-código-c--comparador-de-preços)
16. [Código C# — tela de consulta](#16-código-c--tela-de-consulta)
17. [Pontos de enganche no app existente](#17-pontos-de-enganche-no-app-existente)
18. [Checklist de execução](#18-checklist-de-execução)
19. [Testes de aceitação](#19-testes-de-aceitação)
20. [Riscos, limites e manutenção](#20-riscos-limites-e-manutenção)
21. [Apêndice A — colunas da planilha](#21-apêndice-a--colunas-da-planilha)
22. [Apêndice B — PBM e fabricante (fora do escopo CMED)](#22-apêndice-b--pbm-e-fabricante-fora-do-escopo-cmed)

---

## 1. Resumo executivo

O `consulta-cmed` é um aplicativo **independente** (Python 3.10+, Tkinter, SQLite, openpyxl) que:

1. baixa as duas planilhas oficiais mensais da CMED/ANVISA (`lista_pmc_*.xlsx` e `lista_pmvg_*.xlsx`);
2. lê as planilhas **pelo nome do cabeçalho**, nunca pela posição da coluna;
3. une as duas listas em um catálogo único de **26.694 apresentações**;
4. indexa **27.977 pares EAN↔produto** (27.815 EANs distintos, incluindo `EAN 2` e `EAN 3`);
5. guarda os preços **PF, PMC e PMVG em 26 alíquotas de ICMS** por apresentação;
6. permite consulta por EAN (leitor de código de barras), registro, nome, substância ou laboratório, com seleção de alíquota;
7. funciona offline depois do primeiro download e se atualiza com um clique.

A integração recomendada no `ConferenciaNFs` **não usa o SQLite**: o catálogo é importado para o PostgreSQL central (`conferencia_nfs_1`) e consultado por EAN, para que todas as máquinas vejam a mesma publicação. O SQLite permanece como implementação de referência e como plano B (uma cópia local por máquina).

O que a CMED **resolve**: teto de preço de fábrica/distribuidora (PF), teto de venda ao consumidor (PMC) e teto de venda ao governo (PMVG), com a alíquota de ICMS do estado.

O que a CMED **não resolve**:
- preço real praticado por cada distribuidora (isso está no histórico `myouro.itens_compra` do VSM);
- PBM e fabricante por produto (isso está em `myouro.PRODUTOSPBM`/`PBMS`/`LABORATORIOS`, acesso hoje bloqueado por falta de `SELECT`);
- perfumaria, dermocosméticos, suplementos e correlatos (fora da lista regulada).

---

## 2. O que foi construído

Diretório: `C:\Users\User\Documents\Projeto Padrão\consulta-cmed\`

| Arquivo | Tamanho atual | Função |
|---|---|---|
| `cmed_db.py` | 17,7 KB | download, leitura das planilhas, montagem do SQLite, consultas |
| `app.py` | 22,4 KB | interface Tkinter + modo linha de comando |
| `importar.py` | 1,4 KB | CLI que monta/reconstrói o `cmed.db` |
| `testar_api_anvisa.py` | 3,6 KB | teste opcional do endpoint JSON oficial (exige token) |
| `cmed.db` | 55,1 MB | base SQLite gerada (dados corrigidos em 16/11/2026 12:18) |
| `cache/lista_pmc.xlsx` | ~25 MB | planilha PMC baixada da ANVISA |
| `cache/lista_pmvg.xlsx` | ~25 MB | planilha PMVG baixada da ANVISA |
| `README.md` | 4,6 KB | uso e limitações |
| `requirements.txt` | `openpyxl>=3.1` | única dependência externa |
| `executar.bat` | — | abre a GUI com `pythonw` |
| `atualizar-base.bat` | — | roda `python importar.py` |

Comandos:

```bat
cd /d "C:\Users\User\Documents\Projeto Padrão\consulta-cmed"
python -m pip install -r requirements.txt

python importar.py                         :: baixa e monta a base
python app.py                              :: interface grafica
python app.py --ean 7891106000956          :: consulta direta
python app.py --nome dipirona --limite 5 --aliquota 12%
```

Saída típica do `importar.py`:

```
Base pronta.
------------------------------------------------------------
Produtos : 26694
Codigos EAN: 27977
Publicacao CMED: 09/11/2026
Aliquotas: Sem Impostos, 0%, 12%, 12% ALC, 17%, 17% ALC ...
Arquivo: C:\Users\User\Documents\Projeto Padrão\consulta-cmed\cmed.db
------------------------------------------------------------
```

---

## 3. A fonte de dados CMED/ANVISA

### 3.1 Página e arquivos

Página consultada:

```
https://www.gov.br/anvisa/pt-br/assuntos/medicamentos/cmed/precos/precos-de-medicamentos
```

Links vigentes em 16/11/2026 (publicação de **09/11/2026 17h30min**):

```
https://www.gov.br/anvisa/pt-br/assuntos/medicamentos/cmed/precos/arquivos/lista_pmc_20261109_111901662.xlsx/@@download/file
https://www.gov.br/anvisa/pt-br/assuntos/medicamentos/cmed/precos/arquivos/lista_pmvg_20261109_111901662.xlsx/@@download/file
```

O nome do arquivo carrega a data: `lista_pmc_AAAAMMDD_HHMMSSmmm.xlsx`. É de lá que sai a data de publicação usada como fallback (`publicacao`), porque a aba “Cabeçalho” também a informa.

Cada arquivo tem **26.694 linhas de dados** e **74 colunas**. Não há autenticação, token, cadastro ou limite de download. São dados públicos.

### 3.2 Semântica oficial dos três preços

Texto literal da aba “Cabeçalho” (a frase do PF é truncada pela própria ANVISA no arquivo, terminando em “...e para entes”):

> **O Preço Fábrica (PF) é o preço a ser praticado pelas empresas fabricantes, importadoras ou distribuidoras. O PF é o preço máximo permitido para venda às farmácias, drogarias e para entes**
>
> **O Preço Máximo ao Consumidor (PMC) é o preço a ser praticado pelo comércio varejista de medicamentos, ou seja, farmácias e drogarias.**

PMVG não aparece nessa frase; é o teto nas vendas ao poder público (compras governamentais), presente na lista PMVG.

Consequências práticas para o `ConferenciaNFs`:

| Preço | Serve para comparar | Regra de negócio |
|---|---|---|
| **PF** | custo de compra da farmácia (NF da distribuidora) | acima do PF = cobrança acima do teto legal de fábrica |
| **PMC** | preço de venda ao consumidor | acima do PMC = infração; abaixo é permitido |
| **PMVG** | venda ao governo | só relevante em licitação |

`PF` é **teto**, não preço praticado. A distribuidora quase sempre cobra menos. O valor real pago está em `itens_compra.VALORITEMCOMPRA`/`VALORITEMFABRICA`/`CUSTOUNIT`.

### 3.3 Alíquotas de ICMS

São **26 alíquotas** publicadas em colunas separadas:

```
Sem Impostos, 0%, 12%, 12% ALC, 17%, 17% ALC, 17,5%, 17,5% ALC,
18%, 18% ALC, 19%, 19% ALC, 19,5%, 19,5% ALC, 20%, 20% ALC,
20,5%, 20,5% ALC, 21%, 21% ALC, 22%, 22% ALC, 22,5%, 22,5% ALC,
23%, 23% ALC
```

- A coluna “Sem Impostos” é o preço sem ICMS.
- `ALC` = **Área de Livre Comércio** (Manaus e regiões de fronteira), com benefício fiscal próprio.
- O cabeçalho da planilha escreve `PF 12 %`, `PF 12 %  ALC` (com espaço antes do `%` e espaço duplo antes de `ALC`). O parser normaliza para `12%` e `12% ALC`.
- A escolha da alíquota é **por operação/estado**, não por produto. Usar a alíquota errada desloca todos os preços.

### 3.4 O asterisco nas células de preço

Achado durante a validação: **todas** as células de preço das duas planilhas são **texto** com vírgula decimal, e algumas terminam em `*`. O asterisco marca apresentação isenta de ICMS (nota viii do cabeçalho) e **não altera o valor**.

Exemplos reais:

| Produto | Célula PF 18% | Célula PMVG 18% |
|---|---|---|
| ORENCIA | `8224,28*` | `6596,70*` |
| ACETATO DE ABIRATERONA | `10020,36*` | `8037,33*` |
| ACETATO DE CIPROTERONA | `113,98*` | `91,42*` |

Contagem de células terminadas em `*` na alíquota 18%:

| Arquivo | PF/PMC/PMVG com `*` |
|---|---|
| `lista_pmc.xlsx` | 1.631 |
| `lista_pmvg.xlsx` | 7.490 |

O parser original descartava esses valores (o `float()` falhava). Depois da correção (`numero()` remove `*`):

- **+3.727** produtos passaram a ter PMVG;
- **+1.181** produtos passaram a ter PF;
- **+446** produtos passaram a ter PMC.

Isso é obrigatório no port para C#: **remover `R$` e `*`, aceitar vírgula decimal e NBSP**.

### 3.5 Produtos sem PMC

3.982 apresentações não têm PMC em nenhuma alíquota (medicamentos de uso hospitalar/restrito). Nesses casos PF e PMVG existem, PMC fica vazio. A UI mostra “—” e nunca deve tratar ausência como zero.

### 3.6 O que a planilha NÃO traz

- preço praticado por distribuidora;
- PBM;
- fabricante como campo separado (vem em `LABORATÓRIO`, que é o detentor do registro, normalmente o fabricante);
- produtos não registrados (perfumaria, suplementos etc.).

---

## 4. Formato exato da planilha

### 4.1 Abas

| Aba | Conteúdo |
|---|---|
| primeira (`Cabeçalho`) | título, data de publicação (`Publicada em DD/MM/YYYY HHhMMmin.`), definições de PF/PMC, tipos de produto, notas |
| última (`Lista PMC` ou `Lista PMVG`) | dados, cabeçalho na **linha 1** |

Regra: a aba de dados é **sempre a última** (`workbook.sheetnames[-1]`). Não use “segunda aba”: se a ANVISA acrescentar uma aba de notas no meio, o código quebra.

### 4.2 Cabeçalho e colunas

- Linha 1 = cabeçalho, 74 colunas.
- Identificadores e preços: ver Apêndice A.
- Colunas 13 a 38 = **PF** nas 26 alíquotas.
- Colunas 39 a 64 = **PMC** (arquivo PMC) **ou PMVG** (arquivo PMVG), nas mesmas 26 alíquotas e na mesma ordem.
- Colunas 65 a 73 = metadados regulatórios (restrição hospitalar, CAP, CONFAZ 87, ICMS 0%, análise recursal, crédito PIS/COFINS, comercialização 2025, tarja, destinação comercial).

O parser mapeia: `SUBSTÂNCIA`, `CNPJ`, `LABORATÓRIO`, `CÓDIGO GGREM`, `REGISTRO`, `EAN 1`, `EAN 2`, `EAN 3`, `PRODUTO`, `APRESENTAÇÃO`, `CLASSE TERAPÊUTICA`, `TIPO DE PRODUTO (STATUS DO PRODUTO)`, `REGIME DE PREÇO`, `RESTRIÇÃO HOSPITALAR`, `CAP`, `CONFAZ 87`, `TARJA`, além de qualquer cabeçalho que comece com `DESTINAÇÃO COMERCIAL`.

As colunas 68–71 (`ICMS 0%`, `ANÁLISE RECURSAL`, `LISTA DE CONCESSÃO...`, `COMERCIALIZAÇÃO 2025`) **não são importadas**. Se quiser, o port pode adicioná-las, mas não são necessárias para preço.

### 4.3 Normalização de cabeçalho

Ordem exata (idêntica no Python e proposta para o C#):

1. trocar `NBSP` (`\u00A0`) por espaço comum;
2. `trim()`;
3. remover acentos (NFKD + descartar marcas combinantes);
4. uppercase;
5. colapsar espaços repetidos em um só.

Resultado: `CÓDIGO GGREM` → `CODIGO GGREM`; `TIPO DE PRODUTO (STATUS DO PRODUTO)` fica igual; `PF 12 %  ALC` → `PF 12 % ALC`.

### 4.4 Células

| Tipo de célula | Exemplo | Tratamento |
|---|---|---|
| texto identificador | `7891106000956` | manter como texto; **nunca** converter EAN para número (perde zeros à esquerda) |
| texto de preço | `37,48`, `8224,28*`, `R$ 27,44` | `numero()` |
| número | raro, mas possível | aceitar `int`/`float`/`decimal` |
| vazio | `None` | guardar `NULL`, não zero |
| `0` | preço inexistente na prática | **não** tratar como preço válido na exibição/comparação |

---

## 5. Modelo de dados SQLite (base do teste)

`cmed_db.SCHEMA` (texto literal):

```sql
CREATE TABLE produto (
    id          INTEGER PRIMARY KEY,
    registro    TEXT,
    ggrem       TEXT,
    ean1        TEXT,
    ean2        TEXT,
    ean3        TEXT,
    substancia  TEXT,
    laboratorio TEXT,
    cnpj        TEXT,
    produto     TEXT,
    apresentacao TEXT,
    classe      TEXT,
    tipo        TEXT,
    regime      TEXT,
    restricao   TEXT,
    tarja       TEXT,
    destinacao  TEXT,
    cap         TEXT,
    confaz87    TEXT,
    precos      TEXT
);

CREATE TABLE ean_index (
    ean        TEXT NOT NULL,
    produto_id INTEGER NOT NULL,
    PRIMARY KEY (ean, produto_id)
);

CREATE TABLE meta (
    chave TEXT PRIMARY KEY,
    valor TEXT
);

CREATE INDEX idx_ean ON ean_index (ean);
CREATE INDEX idx_registro ON produto (registro);
CREATE INDEX idx_produto ON produto (produto);
CREATE INDEX idx_substancia ON produto (substancia);
CREATE INDEX idx_laboratorio ON produto (laboratorio);
```

Formato de `produto.precos` (JSON compacto, chaves em pt-BR exatamente como na planilha):

```json
{
  "PF":   {"Sem Impostos": 27.44, "0%": 30.73, "12%": 34.92, "12% ALC": 31.18, "18%": 37.48},
  "PMC":  {"Sem Impostos": 37.93, "0%": 41.22, "12%": 46.84, "18%": 50.28},
  "PMVG": {"Sem Impostos": 22.01, "0%": 24.65, "12%": 28.01, "18%": 30.06}
}
```

(Para legibilidade o exemplo está indentado; no banco é `json.dumps` sem espaços.)

`meta` contém:

| chave | exemplo |
|---|---|
| `fonte_pmc` | URL completa ou `local:lista_pmc.xlsx` |
| `fonte_pmvg` | URL completa ou `local:lista_pmvg.xlsx` |
| `publicacao` | `09/11/2026` |
| `atualizado_em` | `16/11/2026 12:18` |
| `total_produtos` | `26694` |
| `total_eans` | `27977` |
| `aliquotas` | JSON array com as 26 chaves, na ordem |

Por que JSON e não uma tabela normalizada de preços: 26.694 × até 78 preços ≈ 1,9 milhão de linhas. Como toda consulta é “me dê os preços destes EANs”, o JSON por produto resolve com uma linha por apresentação e evita 1,9M de linhas no PostgreSQL de cada instalação.

---

## 6. Referência completa das funções — `cmed_db.py`

Constantes do módulo:

```python
BASE_DIR   = Path(__file__).resolve().parent
DB_PATH    = BASE_DIR / "cmed.db"
CACHE_DIR  = BASE_DIR / "cache"
PAGINA_PRECOS = "https://www.gov.br/anvisa/.../precos-de-medicamentos"
URL_PMC_FALLBACK  = ".../lista_pmc_20261109_111901662.xlsx/@@download/file"
URL_PMGV_FALLBACK = ".../lista_pmvg_20261109_111901662.xlsx/@@download/file"
HEADERS = {
    "User-Agent": "Mozilla/5.0 (Windows NT 10.0; Win64; x64) ... Chrome/126.0 Safari/537.36",
    "Accept": "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8",
    "Accept-Language": "pt-BR,pt;q=0.9",
}
```

### `sem_acento(texto: str) -> str`

Remove diacríticos via `unicodedata.normalize("NFKD", texto)` e descarta caracteres cuja categoria é `combining`. Usada para comparar cabeçalhos (`SUBSTÂNCIA` → `SUBSTANCIA`). Não altera maiúsculas/minúsculas.

### `_abrir(url: str, timeout: int = 180)`

Cria `urllib.request.Request` com os `HEADERS` e retorna `urlopen(req, timeout=timeout)`. O timeout alto (180 s) cobre os ~25 MB de cada planilha. O objeto retornado é usado como context manager em `baixar()`.

### `numero(valor) -> float | None`

Converte célula de preço em `float`. Comportamento exato:

1. `None` → `None`;
2. `int`/`float` → `float(valor)`;
3. `str`: troca NBSP por espaço, `strip()`;
4. remove `"R$"` e `"*"`, `strip()`;
5. se vazio ou composto só por `-`, espaço e `.` → `None`;
6. remove espaços internos;
7. se contém vírgula: remove todos os `.` e troca `,` por `.` (formato brasileiro);
8. `float()`; `ValueError` → `None`.

Exemplos:

| Entrada | Saída |
|---|---|
| `"37,48"` | `37.48` |
| `"1.234,56"` | `1234.56` |
| `"8224,28*"` | `8224.28` |
| `"R$ 27,44"` | `27.44` |
| `"—"` | `None` |
| `""` | `None` |
| `27.44` | `27.44` |

Essa é a correção do bug do asterisco descrita em 3.4.

### `normalizar_ean(valor) -> str | None`

`None` → `None`. Remove tudo que não é dígito (`re.sub(r"\D", "", str(valor))`). Retorna a string se tiver **pelo menos 8 dígitos**, senão `None`. **Preserva zeros à esquerda** (essencial: 134 produtos têm EAN começando com `0`).

### `_rotulo_preco(cabecalho: str, prefixo: str) -> str`

Remove o prefixo (`"PF "`, `"PMC "`, `"PMVG "`), colapsa espaços (`re.sub(r"\s+", " ", resto).strip()`) e troca `" %"` por `"%"`.

| Cabeçalho | Prefixo | Rótulo |
|---|---|---|
| `PF 18 %` | `PF ` | `18%` |
| `PF 12 %  ALC` | `PF ` | `12% ALC` |
| `PF Sem Impostos` | `PF ` | `Sem Impostos` |
| `PMC 0 %` | `PMC ` | `0%` |
| `PMVG 19,5 %  ALC` | `PMVG ` | `19,5% ALC` |

### `descobrir_urls() -> tuple[str, str, str | None]`

1. Tenta ler a página (`timeout=60`). Qualquer exceção → `html = ""`.
2. Com HTML, procura `href="([^"]*lista_pmc[^"]*\.xlsx[^"]*)"` e o equivalente para `lista_pmvg`, com `re.IGNORECASE`.
3. Resolve URL relativa com `urljoin(PAGINA_PRECOS, href)`.
4. Sem achado (ou sem HTML), usa `URL_PMC_FALLBACK` e `URL_PMGV_FALLBACK`.
5. Extrai a publicação do nome do PMC com `lista_pmc_(\d{8})_` → `DD/MM/YYYY`.
6. Retorna `(url_pmc, url_pmvg, publicacao)`.

Ponto frágil: os fallbacks têm data fixa. Quando a ANVISA publicar a próxima lista, a página deve ser lida com sucesso; se não for, é preciso atualizar as constantes.

### `baixar(url: str, destino: Path, progresso=None) -> Path`

1. `destino.parent.mkdir(parents=True, exist_ok=True)`.
2. `progresso("Baixando <nome>...")` se houver callback.
3. Baixa para `<destino>.part` em blocos de 256 KB (`1024 * 256`).
4. Se `Content-Length` existir, reporta percentual a cada bloco.
5. `os.replace(temporario, destino)` — troca atômica.
6. Reporta tamanho final em MB.
7. Retorna `destino`.

O `.part` evita que um download interrompido deixe um XLSX corrompido no cache.

### `_publicacao_da_capa(livro) -> str | None`

Varre as **primeiras 40 linhas** da primeira aba, célula por célula, procurando `re.search(r"Publicada em\s+(\d{2}/\d{2}/\d{4})", celula, re.I)`. Retorna a data ou `None`. Engole qualquer exceção (aba ausente, célula estranha).

### `ler_planilha(caminho: Path, progresso=None) -> tuple[list[dict], list[str], str | None]`

Coração do parser. Passo a passo:

1. `openpyxl.load_workbook(caminho, read_only=True, data_only=True)` — somente leitura, valores calculados (sem fórmulas).
2. `publicacao = _publicacao_da_capa(livro)`.
3. `aba = livro[livro.sheetnames[-1]]` (última aba).
4. `linhas = aba.iter_rows(values_only=True)`; `cabecalho = next(linhas)` (linha 1).
5. Monta `indice_campo` (nome interno → posição) e `colunas_preco` (posição, tipo, rótulo) percorrendo o cabeçalho:
   - normaliza cada título (`NBSP`→espaço, `strip`, sem acento, `upper`);
   - se está no dicionário de campos fixos, guarda a posição;
   - se começa com `DESTINACAO COMERCIAL`, guarda em `destinacao`;
   - se começa com `PF `, `PMC ` ou `PMVG `, guarda `(posicao, tipo, rotulo)` e, para `PF`, adiciona o rótulo em `aliquotas` (ordem de aparição).
6. Percorre as linhas a partir da 2:
   - `if not any(linha): continue` (linha totalmente vazia);
   - para cada campo, `texto(linha[posicao])` (NBSP→espaço, `strip`, vazio→`None`);
   - normaliza `ean1`, `ean2`, `ean3`;
   - para cada coluna de preço, `numero(linha[posicao])`; se não for `None`, grava em `precos[tipo][rotulo]`;
   - guarda `_linha` (número da linha, só para depuração);
   - a cada 5.000 linhas chama `progresso(...)`.
7. `livro.close()`.
8. Retorna `(registros, aliquotas, publicacao)`.

Observações:
- `aliquotas` lista apenas as colunas **PF** daquele arquivo; é a ordem canônica.
- Linhas com produto mas sem nenhum preço entram no catálogo (importante para `TARJA`/`RESTRIÇÃO` e para responder “está na CMED, mas sem preço nesta alíquota”).
- A leitura é sequencial em streaming; o pico de memória é o do `openpyxl` read-only (~centenas de MB).

### `_aplicar_base(origem: Path, db_path: Path) -> str`

Troca a base recém-gerada pela base em uso, no Windows, mesmo com o app aberto.

1. Tenta `os.replace(origem, db_path)`. Sucesso → retorna `"troca"`.
2. Em `PermissionError` (arquivo travado por outra janela):
   - abre `sqlite3.connect(db_path, timeout=60)`;
   - `ATTACH DATABASE <origem> AS nova`;
   - `BEGIN IMMEDIATE`;
   - `DELETE FROM produto`, `ean_index`, `meta`;
   - `INSERT INTO ... SELECT * FROM nova....` nas três tabelas (mesma ordem);
   - `COMMIT`, `DETACH DATABASE nova`;
   - fecha;
   - apaga o `.tmp`;
   - retorna `"copia"`.

Detalhe importante: o `ATTACH` é feito **antes** do `BEGIN IMMEDIATE` porque o SQLite não permite anexar banco dentro de transação. Quem já estava com a base aberta passa a ler os dados novos sem reiniciar.

No port para C# isso não existe: o PostgreSQL resolve com uma transação única (ver seção 14).

### `construir(db_path=DB_PATH, progresso=None, arquivo_pmc=None, arquivo_pmvg=None) -> dict`

1. `aviso = progresso or (lambda _msg: None)`.
2. Se `arquivo_pmc` e `arquivo_pmvg` foram informados:
   - `url_pmc = f"local:{arquivo_pmc.name}"`, idem PMVG;
   - `publicacao = None`.
   Senão:
   - `descobrir_urls()`;
   - `CACHE_DIR.mkdir(...)`;
   - baixa para `cache/lista_pmc.xlsx` e `cache/lista_pmvg.xlsx`.
3. `ler_planilha` no PMC → `dados_pmc`, `aliquotas`, `publicacao_capa`.
4. `ler_planilha` no PMVG → `dados_pmvg`, `aliquotas_pmvg`.
5. `publicacao = publicacao or publicacao_capa or "desconhecida"`.
6. Acrescenta alíquotas do PMVG que não estejam na lista (defensivo; em 2026 são idênticas).
7. Unificação:
   - chave = `(registro or "", ggrem or "", ean1 or "", produto.upper(), apresentacao.upper())`;
   - primeiro insere todos os PMC no dicionário `unificados`;
   - depois, para cada PMVG: se a chave existe, mescla preços com `precos.setdefault(tipo, {}).update(valores)` (o PF do PMVG sobrescreve o do PMC; os valores são idênticos na prática); se não existe, insere o registro inteiro.
8. `registros = list(unificados.values())` (ordem de inserção: PMC primeiro).
9. Remove `db_path.tmp` se sobrou de execução anterior.
10. Cria `con = sqlite3.connect(temporario)` e roda `executescript(SCHEMA)`.
11. Insere produtos com `id` sequencial 1..N (`INSERT INTO produto (id, <campos>, precos) VALUES (?, ..., ?)`), `precos` via `json.dumps`.
12. Monta `ean_index`: para cada produto, para `ean1/ean2/ean3`, ignora vazios e duplicados do próprio produto (`vistos`), grava `(ean, id)`. `total_eans` conta **pares**.
13. Insere `meta` (7 chaves).
14. `commit`, `close`.
15. `_aplicar_base(temporario, db_path)`.
16. Retorna `{"produtos", "eans", "publicacao", "aliquotas"}`.

### `abrir(db_path=DB_PATH) -> sqlite3.Connection`

Se o arquivo não existe, levanta `FileNotFoundError("Base nao encontrada em ... Rode: python importar.py")`. Abre conexão e define `row_factory = sqlite3.Row` (acesso por nome de coluna).

### `metadados(con) -> dict`

Lê `SELECT chave, valor FROM meta`, monta dicionário e tenta `json.loads` em `aliquotas` (em caso de erro, lista vazia).

### `buscar_por_ean(con, ean: str) -> list[sqlite3.Row]`

1. `limpo = normalizar_ean(ean) or ""`; vazio → `[]`.
2. Candidatos:
   - `[limpo]`;
   - se `len(limpo) < 13`, acrescenta `limpo.zfill(13)`;
   - se `len(limpo) > 13`, acrescenta `limpo.lstrip("0")`.
3. Para cada candidato, executa:

```sql
SELECT p.* FROM ean_index e
JOIN produto p ON p.id = e.produto_id
WHERE e.ean = ?
ORDER BY p.produto
```

4. Retorna o primeiro resultado não vazio; se nenhum, `[]`.

É isso que faz `742832304825` (12 dígitos) encontrar `0742832304825` (13 dígitos com zero à esquerda).

### `buscar_por_texto(con, texto: str, limite: int = 300) -> list[sqlite3.Row]`

1. `termos = [t for t in re.split(r"\s+", texto.strip()) if len(t) >= 2]`; vazio → `[]`.
2. Para cada termo, condição `(p.produto LIKE ? OR p.substancia LIKE ? OR p.laboratorio LIKE ? OR p.registro LIKE ?)` com `%termo%` nos quatro parâmetros.
3. Junta as condições com `AND` (todos os termos precisam aparecer em algum campo).
4. `ORDER BY p.produto LIMIT ?`.

`LIKE` no SQLite é case-insensitive para ASCII; acentos precisam ser digitados como estão na base. No port para PostgreSQL, usar `ILIKE` (melhor).

### `preco(precos: dict, tipo: str, aliquota: str) -> float | None`

`(precos.get(tipo) or {}).get(aliquota)`. Nunca levanta exceção; devolve `None` quando não há preço naquela alíquota.

---

## 7. Referência completa — `app.py` (GUI e CLI)

### `moeda(valor: float | None) -> str`

`None` → `"—"`. Senão formata com duas casas e devolve `"R$ 1.234,56"` (troca proposital de separadores para pt-BR).

### Classe `Aplicativo`

#### `__init__()`

- importa Tkinter localmente (`tk`, `messagebox`, `ttk`);
- tenta `ctypes.windll.shcore.SetProcessDpiAwareness(1)` (nitidez em escala > 100%);
- cria janela `1200x780`, mínimo `1000x640`, título “Consulta CMED — Preços de Medicamentos”;
- estado: `self.con = None`, `self.meta = {}`, `self.aliquotas = []`, `self.resultados = {}`, `self.cache_precos = {}` (JSON já parseado por id);
- `StringVar`s: `var_busca`, `var_aliquota`, `var_status`;
- chama `_estilo()`, `_layout()`, `_abrir_base(inicial=True)`.

#### `_estilo()`

Usa tema `clam` se disponível; fonte base `Segoe UI 10`; estilos `Titulo.TLabel` (20 bold), `Sub.TLabel` (9 cinza), `Campo.TLabel`, `Banner.TLabel`, `Valor.TLabel` (15 bold azul `#1351b4`), `Treeview` rowheight 24 e cabeçalho 9 bold.

#### `_layout()`

Constrói, de cima para baixo:

1. **topo**: título, subtítulo, botão “Atualizar base”;
2. **busca**: `Entry` grande (`Segoe UI 13`) com `<Return>` ligado a `buscar()`; botão “Buscar”; rótulo “Alíquota ICMS:”; `Combobox` readonly (12 chars) ligado a `<<ComboboxSelected>>` → `_recalcular()`; botão “Copiar EAN”;
3. **faixa de destaque** (`#eef4fd`, 64 px): nome+apresentação e, abaixo, `PF · PMC · PMVG (ICMS x%)`;
4. **painel vertical** (`Panedwindow`):
   - lista de resultados (`Treeview`: EAN, Produto, Apresentação, Laboratório, PF, PMC), seleção única, evento `<<TreeviewSelect>>` → `_ao_selecionar`;
   - detalhe: `Text` read-only em Consolas 9 (16 campos) + `Treeview` de preços por alíquota (Alíquota, PF, PMC, PMVG), linha atual realçada (`tag "selecionada"`);
5. **rodapé**: `var_status`.

#### `_abrir_base(inicial: bool = False) -> bool`

Fecha conexão anterior, tenta `cmed_db.abrir()`. Se `FileNotFoundError`:
- status “Base não encontrada. Clique em 'Atualizar base'.”;
- na abertura inicial, pergunta “Baixar agora? São cerca de 25 MB...” e chama `atualizar_base(confirmar=False)`.

Se abrir: lê `metadados`, popula `aliquotas` e o `Combobox`, escolhe `18%` se existir (senão a primeira), monta o status (“Base local: 26694 produtos | 27977 códigos EAN | CMED publicada em ... | montada em ...”) e retorna `True`.

#### `atualizar_base(confirmar: bool = True)`

Confirma com o usuário, fecha a conexão, desabilita o botão, muda o status e dispara **thread daemon**:

```python
def trabalho():
    try:
        cmed_db.construir(progresso=lambda m: self.janela.after(0, self._status, m))
        self.janela.after(0, self._fim_atualizacao, None)
    except Exception as erro:
        self.janela.after(0, self._fim_atualizacao, erro)
```

Toda atualização de widget é feita na thread da UI via `after`.

#### `_fim_atualizacao(erro)`

Reabilita o botão. Com erro: reabre a base anterior (`_abrir_base()`), status “Falha ao atualizar a base. A base anterior segue disponível.” e `showerror`. Sem erro: `_abrir_base()`, status “Base atualizada. ...”, e refaz a busca atual.

#### `_status(mensagem)`

Seta `var_status`.

#### `buscar()`

1. Sem conexão → `showinfo` “Sem base”.
2. `termo = var_busca.get().strip()`; vazio → retorna.
3. `cache_precos.clear()`.
4. Decide o tipo:
   - `digitos = re.sub(r"\D", "", termo)`;
   - `somente_numero = bool(digitos) and digitos == re.sub(r"\s", "", termo)`;
   - se `somente_numero and len(digitos) >= 8` → `buscar_por_ean`; senão `buscar_por_texto(..., 300)`.
5. Limpa a lista e `resultados`.
6. Sem linhas: limpa detalhe, faixa mostra “Nada encontrado para ...”, status idem.
7. Com linhas: para cada `linha`, guarda `resultados[str(linha["id"])] = linha` e insere na `Treeview` com EAN, produto, apresentação, laboratório, PF e PMC **da alíquota atual**.
8. Seleciona o primeiro, status “N resultado(s) para ...”, chama `_ao_selecionar()`.

#### `_precos(linha) -> dict`

Cache por `linha["id"]`: parseia `linha["precos"]` uma única vez. `JSONDecodeError` → `{}`.

#### `_selecionado()`

Retorna `resultados[selecao[0]]` ou `None`.

#### `_ao_selecionar(_evento=None)`

- faixa: `"{produto} — {apresentacao}"`;
- faixa de preços: `PF R$ ... · PMC R$ ... · PMVG R$ ... (ICMS x%)`;
- `_preencher_detalhe(linha, precos)`;
- `_preencher_tabela_precos(precos, aliquota)`.

#### `_preencher_detalhe(linha, precos)`

Monta 16 linhas alinhadas (`f"{rotulo:<20}{valor}"`): EAN, [Outros EAN], Produto, Apresentação, Laboratório, CNPJ, Registro ANVISA, Código GGREM, Substância, Classe, Tipo, Regime de preço, Tarja, Restrição hospitalar, CAP, CONFAZ 87, Destinação comercial. Sem alíquotas, acrescenta “(esta apresentação não possui preço publicado)”. Escreve no `Text` entre `state=normal` e `state=disabled`.

#### `_preencher_tabela_precos(precos, aliquota_atual)`

Para cada alíquota da base, insere uma linha `(aliquota, PF, PMC, PMVG)`; a linha da alíquota atual recebe `tags=("selecionada",)` (fundo `#dbe8fb`, negrito) e `see(aliquota)`.

#### `_recalcular()`

Sem resultados → retorna. Para cada item da lista, reescreve PF/PMC com a nova alíquota (usa o cache de preços) e chama `_ao_selecionar()`. Não refaz consulta ao banco.

#### `_limpar_detalhe()`

Limpa `Text` e `Treeview` de preços.

#### `copiar_ean()`

Copia `ean1 or ean2 or ean3` do selecionado; sem EAN → `showinfo`. Status “EAN ... copiado.”.

#### `executar()`

`entrada.focus_set()` e `janela.mainloop()`.

### `modo_cli(args) -> int`

1. `cmed_db.abrir()`; `FileNotFoundError` → imprime e retorna `1`.
2. Lê `metadados`; escolhe alíquota `args.aliquota` ou `18%` (se existir) ou a primeira.
3. Alíquota inválida → lista as disponíveis e retorna `1`.
4. Busca por `args.ean` ou `args.nome` (limite `args.limite`).
5. Sem resultado → “Nenhum produto encontrado.” e retorna `2`.
6. Imprime publicação e alíquota, e para cada resultado: nome/apresentação, EAN, outros EANs, laboratório, registro/GGREM, substância, PF, PMC, PMVG com os rótulos “teto da distribuidora / da farmácia / venda ao governo”.
7. Retorna `0`.

### `main() -> int`

`argparse` com `--ean`, `--nome`, `--limite` (default 10), `--aliquota`. Se `--ean` ou `--nome`, reconfigura `stdout` para UTF-8 e chama `modo_cli`. Senão abre a GUI. `raise SystemExit(main())`.

---

## 8. Algoritmos, decisões e armadilhas

### 8.1 Por que ler pelo nome do cabeçalho

A ANVISA já mudou a ordem/nomes de colunas entre publicações. Posição fixa quebra silenciosamente (preço de outra coluna). O parser normaliza o texto do cabeçalho e localiza cada campo pelo nome. Se a ANVISA renomear, o campo fica ausente (não trocado).

### 8.2 Chave de unificação PMC × PMVG

```
(REGISTRO, CÓDIGO GGREM, EAN 1, PRODUTO.upper(), APRESENTAÇÃO.upper())
```

Por que não só EAN: existem EANs repetidos entre apresentações; a chave completa evita colisão. Por que não só registro: um registro tem várias apresentações.

Efeito colateral aceito: se `EAN 1` estiver vazio em uma das listas, as duas linhas não se unem. Em 16/11/2026, `EAN 1` vazio = 0 nas duas planilhas.

### 8.3 PF do PMVG sobrescreve PF do PMC

`update()` sobrescreve chaves existentes. Na prática os PFs são idênticos; a escolha é determinística e documentada. Se um dia divergirem, o valor do PMVG prevalece.

### 8.4 EANs múltiplos

- 1.222 produtos têm `EAN 2`;
- 61 têm `EAN 3`;
- 134 têm `EAN 1` começando com `0`;
- 27.977 pares para 27.815 EANs distintos (alguns EANs apontam para mais de uma apresentação).

O índice `ean_index` permite que a NF traga qualquer um dos três códigos.

### 8.5 Ambiente e acentos

O console do PowerShell mostra `Pre�o` por causa do code page, não porque os dados estão corrompidos. Na GUI e no banco os acentos estão corretos. No C#, `Console.OutputEncoding = Encoding.UTF8` resolve o mesmo problema em ferramentas de linha de comando.

### 8.6 Base travada no Windows

O `.db` fica aberto enquanto a GUI roda. `os.replace` falha com `WinError 5`. A solução (`_aplicar_base`) copia em transação para dentro do arquivo aberto. Isso é específico de SQLite/Windows e **não deve ser portado**; no PostgreSQL a troca é transacional.

### 8.7 O que foi validado e o que não foi

Validado com dados reais de 09/11/2026:

- contagens (26.694 / 27.977 / 27.815 / 1.222 / 61 / 134 / 3.982);
- 26 alíquotas;
- preços de 6 produtos em 4 alíquotas (seção 9);
- busca por EAN de 12 dígitos com zero à esquerda;
- produto hospitalar sem PMC;
- reimportação com a GUI aberta.

Não validado:

- endpoint JSON oficial da ANVISA (exige token; a SPA de documentação não foi renderizada);
- PBM/fabricante no MySQL (sem `SELECT` em `myfront`/`myouro` central);
- contratos de uso dos dados (a CMED é pública; o risco é contratual em relação a APIs de terceiros, não à CMED).

---

## 9. Valores de ouro para teste

Publicação CMED de **09/11/2026**. Use estes números para provar que o port está correto. Tolerância de comparação: `0,001`.

### 9.1 BAYCUTEN N — EAN `7891106000956`

| Alíquota | PF | PMC | PMVG |
|---|---:|---:|---:|
| Sem Impostos | 27,44 | 37,93 | 22,01 |
| 0% | 30,73 | 41,22 | 24,65 |
| 12% | 34,92 | 46,84 | 28,01 |
| 18% | 37,48 | 50,28 | 30,06 |

### 9.2 ORENCIA — EAN `7896016808197`

| Alíquota | PF | PMC | PMVG |
|---|---:|---:|---:|
| Sem Impostos | 6.662,98 | 9.211,18 | 5.344,38 |
| 0% | 6.743,91 | 9.295,78 | 5.409,29 |
| 12% | 7.663,54 | 10.563,39 | 6.146,93 |
| 18% | 8.224,28 | 11.336,31 | 6.596,70 |

Na planilha, as células de 18% são `8224,28*` e `6596,70*` — teste obrigatório do asterisco.

### 9.3 ACETATO DE ABIRATERONA — EAN `8901148274129`

| Alíquota | PF | PMC | PMVG |
|---|---:|---:|---:|
| Sem Impostos | 7.336,34 | 10.142,06 | 5.884,48 |
| 0% | 8.216,70 | 11.022,41 | 6.590,62 |
| 12% | 9.337,16 | 12.525,47 | 7.489,34 |
| 18% | 10.020,36 | 13.441,96 | 8.037,33 |

### 9.4 ACETATO DE CIPROTERONA — EAN `7898149934514`

| Alíquota | PF | PMC | PMVG |
|---|---:|---:|---:|
| Sem Impostos | 92,34 | 127,65 | 74,07 |
| 0% | 93,46 | 128,82 | 74,96 |
| 12% | 106,20 | 146,39 | 85,18 |
| 18% | 113,98 | 157,11 | 91,42 |

### 9.5 AGLUCOSE 50 MG — EAN `7894916503754` (EAN 2 `7896004771793`)

| Alíquota | PF | PMC | PMVG |
|---|---:|---:|---:|
| Sem Impostos | 26,61 | 36,78 | 21,34 |
| 0% | 26,93 | 37,12 | 21,60 |
| 12% | 30,60 | 42,18 | 24,54 |
| 18% | 32,84 | 45,27 | 26,34 |

Este é o caso de teste do **EAN 2**: buscar `7896004771793` deve devolver a mesma apresentação.

### 9.6 DEXAGREEN 1 MG/G — EAN `0742832304825`

| Alíquota | PF | PMC | PMVG |
|---|---:|---:|---:|
| Sem Impostos | 8,58 | 11,86 | 6,88 |
| 0% | 8,68 | 11,96 | 6,96 |
| 12% | 9,86 | 13,59 | 7,91 |
| 18% | 10,59 | 14,60 | 8,50 |

Este é o caso de teste do **zero à esquerda**: buscar `742832304825` (12 dígitos) deve encontrar `0742832304825` (13 dígitos).

### 9.7 Casos negativos

| Teste | Resultado esperado |
|---|---|
| EAN `0000000000000` | nenhum produto |
| EAN com letras (`789abc`) | nenhum produto, sem exceção |
| Produto hospitalar sem PMC | PMC `null` em todas as alíquotas; UI mostra `—` |
| Alíquota `15%` | inválida: a UI não deve permitir; a API lança/retorna erro tratado |
| Planilha vazia | importação aborta com mensagem, catálogo anterior intacto |

---

## 10. Integração no ConferenciaNFs — visão geral

### 10.1 Princípios

1. **Somente leitura no VSM.** Nada nesta integração escreve no MySQL. O catálogo CMED vai para o PostgreSQL do próprio `ConferenciaNFs` (`conferencia_nfs_1`), que já é o banco de dados do app.
2. **O download é opcional e manual.** O importador recebe dois arquivos `.xlsx` já baixados. Não coloque download automático no app: a ANVISA pode exigir cabeçalhos, mudar URL ou bloquear; quem baixa é o usuário (ou um script à parte), e o app só importa.
3. **JSON por produto, não tabela normalizada.** 26.694 apresentações × até 78 preços ≈ 1,9 milhão de linhas. Guardar `{"PF":{...},"PMC":{...},"PMVG":{...}}` em uma coluna `TEXT` mantém a importação em segundos e a consulta em uma única linha.
4. **Alíquota é configuração da máquina.** Lojas em estados diferentes (PR 18%, SP 18%, etc.) precisam de alíquotas diferentes. Por isso `AliquotaIcmsCmed` fica em `app-settings.json` (local), não no PostgreSQL.
5. **Substituição atômica.** Toda importação roda em uma transação que apaga e recarrega `CmedProdutos`/`CmedEans`; ou a base nova entra inteira, ou a antiga permanece.
6. **Nada de dependência nova.** `ClosedXML` já é usado por `PrecoTabelaExcelImportador`; `Dapper`/`Npgsql` já são usados pelo repositório. Nenhum pacote adicional.

### 10.2 Arquivos a criar

| Caminho (relativo a `C:\Users\User\Conferencia\ConferenciaNFs\`) | Conteúdo |
|---|---|
| `Models/CmedProduto.cs` | entidade do catálogo + dicionário de preços |
| `Models/CmedPrecos.cs` | `CmedPrecos`/`CmedPrecoTipo` + serialização JSON |
| `Models/CmedConsultaResultado.cs` | linha da tela de consulta (produto + preços da alíquota) |
| `Infrastructure/CmedNumero.cs` | parser de número pt-BR com `R$`/`*`/NBSP |
| `Infrastructure/CmedTexto.cs` | normalização de cabeçalho, rótulo de alíquota e EAN |
| `Infrastructure/CmedCatalogoImportador.cs` | leitura das duas planilhas + unificação |
| `Data/NotaFiscalRepository.Cmed.cs` | DDL, gravação transacional, consultas por EAN/texto |
| `Infrastructure/CmedPrecoComparador.cs` | compara PF/PMC contra custo/preço de venda |
| `ViewModels/ConsultaCmedViewModel.cs` | busca, seleção de alíquota, detalhe |
| `Views/ConsultaCmedWindow.xaml` + `.xaml.cs` | janela WPF |

### 10.3 Arquivos a alterar (pontos exatos)

| Arquivo | Linha/região | Alteração |
|---|---|---|
| `Data/NotaFiscalRepository.cs` | `InicializarBanco()`, depois da linha 180 (`InicializarTabelaPrecos(connection);`) | acrescentar `InicializarTabelaCmed(connection);` |
| `Infrastructure/AppSettingsStore.cs` | classe `AppSettings`, depois da linha 182 | acrescentar `public string AliquotaIcmsCmed { get; set; } = "18%";` |
| `app-settings.example.json` | fim do objeto | acrescentar `"AliquotaIcmsCmed": "18%"` |
| `ViewModels/DashboardViewModel.cs` | junto dos comandos (linhas 65–79), propriedade em ~1182–1190, método em ~1324–1342 | novo `ConsultaCmedCommand` + `AbrirConsultaCmed()` |
| `MainWindow.xaml` | bloco do menu lateral (linhas 61–110) | novo botão “Consulta CMED” |
| `docs/RELATORIO-CMED.md` | — | este documento |

### 10.4 Fluxo de dados

```
ANVISA (xlsx PMC)  ─┐
                    ├─► CmedCatalogoImportador.Ler()
ANVISA (xlsx PMVG) ─┘        │
                             ├─► List<CmedProduto> (26.694)
                             │        │
                             │        └─► NotaFiscalRepository.SubstituirCatalogoCmedAsync()
                             │                     │
                             │                     ├─► DELETE CmedProdutos / CmedEans  (transação)
                             │                     ├─► COPY/INSERT em lote
                             │                     └─► AppConfig: Cmed.Publicacao, Cmed.ImportadoEm, ...
                             ▼
              ConsultaCmedViewModel.BuscarAsync(ean|texto)
                             │
                             ├─► ObterCmedPorEansAsync(eans)  → CmedConsultaResultado
                             └─► alíquota de AppSettings.AliquotaIcmsCmed
```

### 10.5 Onde a integração encaixa no uso real

Três consumidores, em ordem de valor:

1. **Consulta avulsa** (`ConsultaCmedWindow`): digitar/ler EAN e ver PF/PMC/PMVG na alíquota da loja. É o equivalente ao `consulta-cmed` Python.
2. **Comparação na conferência de NF** (`PreNotaViewModel`/`DetalheNotaViewModel`): o custo da NF (`CustoNota`) contra o **PF**. Já existe o colorido verde/azul/vermelho em `ComparacaoPrecoTabela`; o CMED entra como uma segunda fonte de tabela, sem substituir as tabelas importadas.
3. **Alerta de venda acima do PMC** (futuro): cruzar o preço praticado (VSM) com o PMC. Depende de acesso de leitura ao VSM, que hoje está bloqueado.

O item 2 é o de maior retorno imediato e o de menor risco: não altera nada existente, só acrescenta uma coluna/linha “CMED PF”.

---
## 11. DDL PostgreSQL

Executado por `InicializarTabelaCmed(connection)` dentro de `InicializarBanco()`. É idempotente (`IF NOT EXISTS`), portanto roda em toda abertura.

```sql
CREATE TABLE IF NOT EXISTS CmedProdutos (
    Id            BIGINT GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
    Registro      TEXT NOT NULL DEFAULT '',
    Ggrem         TEXT NOT NULL DEFAULT '',
    Ean1          TEXT NULL,
    Ean2          TEXT NULL,
    Ean3          TEXT NULL,
    Substancia    TEXT NOT NULL DEFAULT '',
    Laboratorio   TEXT NOT NULL DEFAULT '',
    Cnpj          TEXT NOT NULL DEFAULT '',
    Produto       TEXT NOT NULL DEFAULT '',
    Apresentacao  TEXT NOT NULL DEFAULT '',
    Classe        TEXT NOT NULL DEFAULT '',
    Tipo          TEXT NOT NULL DEFAULT '',
    Regime        TEXT NOT NULL DEFAULT '',
    Restricao     TEXT NOT NULL DEFAULT '',
    Tarja         TEXT NOT NULL DEFAULT '',
    Destinacao    TEXT NOT NULL DEFAULT '',
    Cap           TEXT NOT NULL DEFAULT '',
    Confaz87      TEXT NOT NULL DEFAULT '',
    PrecosJson    TEXT NOT NULL DEFAULT '{}',
    LinhaOrigem   TEXT NOT NULL DEFAULT ''
);

CREATE TABLE IF NOT EXISTS CmedEans (
    Ean       TEXT NOT NULL,
    ProdutoId BIGINT NOT NULL REFERENCES CmedProdutos(Id) ON DELETE CASCADE,
    PRIMARY KEY (Ean, ProdutoId)
);

CREATE INDEX IF NOT EXISTS IX_CmedEans_Ean
    ON CmedEans (Ean);
CREATE INDEX IF NOT EXISTS IX_CmedProdutos_Registro
    ON CmedProdutos (Registro);
CREATE INDEX IF NOT EXISTS IX_CmedProdutos_Produto
    ON CmedProdutos (Produto);
CREATE INDEX IF NOT EXISTS IX_CmedProdutos_Substancia
    ON CmedProdutos (Substancia);
CREATE INDEX IF NOT EXISTS IX_CmedProdutos_Laboratorio
    ON CmedProdutos (Laboratorio);
```

Chaves em `AppConfig` (todas `TEXT`):

| Chave | Conteúdo | Exemplo |
|---|---|---|
| `Cmed.Publicacao` | data da publicação (dd/MM/yyyy) | `09/11/2026` |
| `Cmed.ImportadoEm` | quando foi importado (dd/MM/yyyy HH:mm) | `16/11/2026 14:02` |
| `Cmed.FontePmc` | nome/URL do arquivo PMC | `lista_pmc_20261109_111901662.xlsx` |
| `Cmed.FontePmvg` | nome/URL do arquivo PMVG | `lista_pmvg_20261109_111901662.xlsx` |
| `Cmed.TotalProdutos` | contagem | `26694` |
| `Cmed.TotalEans` | pares EAN↔produto | `27977` |
| `Cmed.Aliquotas` | array JSON na ordem da planilha | `["Sem Impostos","0%","12%",...]` |

Observações de modelagem:

- `PrecosJson` guarda **apenas** os tipos existentes. Um produto hospitalar pode ter `{"PF":{...},"PMVG":{...}}` sem a chave `PMC`.
- `Ean1`/`Ean2`/`Ean3` são `TEXT` **sem** normalização destrutiva: o zero à esquerda é preservado. `CmedEans` recebe o EAN como texto, e a busca usa a mesma normalização de `EanNormalizer` já existente no app.
- `LinhaOrigem` é diagnóstico (`PMC:4821` = linha 4821 da planilha PMC). Serve para reconciliação quando a ANVISA mudar algo.
- Não existe FK de `CmedEans` para produtos do VSM: o VSM é outro servidor e não é gravável.
- `ON DELETE CASCADE` permite `DELETE FROM CmedProdutos` sem tocar em `CmedEans`; a importação usa isso.

---

## 12. Código C# — modelos e utilitários

### 12.1 `Models/CmedPrecos.cs`

```csharp
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ConferenciaNFs.Models;

/// <summary>
/// Precos de uma apresentacao CMED, por tipo e por aliquota de ICMS.
/// Chaves exatamente como publicadas: "Sem Impostos", "0%", "12%", "12% ALC", ...
/// </summary>
public sealed class CmedPrecos
{
    public const string TipoPf = "PF";
    public const string TipoPmc = "PMC";
    public const string TipoPmvg = "PMVG";

    private static readonly JsonSerializerOptions JsonOpcoes = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false
    };

    public Dictionary<string, decimal> Pf { get; init; } = new(StringComparer.Ordinal);
    public Dictionary<string, decimal> Pmc { get; init; } = new(StringComparer.Ordinal);
    public Dictionary<string, decimal> Pmvg { get; init; } = new(StringComparer.Ordinal);

    public decimal? Obter(string tipo, string aliquota) => tipo switch
    {
        TipoPf => Pf.TryGetValue(aliquota, out var pf) ? pf : null,
        TipoPmc => Pmc.TryGetValue(aliquota, out var pmc) ? pmc : null,
        TipoPmvg => Pmvg.TryGetValue(aliquota, out var pmvg) ? pmvg : null,
        _ => null
    };

    public bool Vazio => Pf.Count == 0 && Pmc.Count == 0 && Pmvg.Count == 0;

    public string Serializar()
    {
        var mapa = new Dictionary<string, Dictionary<string, decimal>>(StringComparer.Ordinal);
        if (Pf.Count > 0) mapa[TipoPf] = Pf;
        if (Pmc.Count > 0) mapa[TipoPmc] = Pmc;
        if (Pmvg.Count > 0) mapa[TipoPmvg] = Pmvg;
        return JsonSerializer.Serialize(mapa, JsonOpcoes);
    }

    public static CmedPrecos Desserializar(string? json)
    {
        var precos = new CmedPrecos();
        if (string.IsNullOrWhiteSpace(json))
            return precos;

        try
        {
            var mapa = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, decimal>>>(json);
            if (mapa is null)
                return precos;

            foreach (var (tipo, valores) in mapa)
            {
                var destino = tipo switch
                {
                    TipoPf => precos.Pf,
                    TipoPmc => precos.Pmc,
                    TipoPmvg => precos.Pmvg,
                    _ => null
                };

                if (destino is null || valores is null)
                    continue;

                foreach (var (aliquota, valor) in valores)
                    destino[aliquota] = valor;
            }
        }
        catch (JsonException)
        {
            // JSON invalido nao derruba a tela: produto fica sem preco.
        }

        return precos;
    }
}
```

### 12.2 `Models/CmedProduto.cs`

```csharp
namespace ConferenciaNFs.Models;

public sealed class CmedProduto
{
    public long Id { get; set; }
    public string Registro { get; set; } = string.Empty;
    public string Ggrem { get; set; } = string.Empty;
    public string? Ean1 { get; set; }
    public string? Ean2 { get; set; }
    public string? Ean3 { get; set; }
    public string Substancia { get; set; } = string.Empty;
    public string Laboratorio { get; set; } = string.Empty;
    public string Cnpj { get; set; } = string.Empty;
    public string Produto { get; set; } = string.Empty;
    public string Apresentacao { get; set; } = string.Empty;
    public string Classe { get; set; } = string.Empty;
    public string Tipo { get; set; } = string.Empty;
    public string Regime { get; set; } = string.Empty;
    public string Restricao { get; set; } = string.Empty;
    public string Tarja { get; set; } = string.Empty;
    public string Destinacao { get; set; } = string.Empty;
    public string Cap { get; set; } = string.Empty;
    public string Confaz87 { get; set; } = string.Empty;
    public string PrecosJson { get; set; } = "{}";
    public string LinhaOrigem { get; set; } = string.Empty;

    public CmedPrecos Precos => CmedPrecos.Desserializar(PrecosJson);

    public string EanPrincipal
        => !string.IsNullOrWhiteSpace(Ean1) ? Ean1!
         : !string.IsNullOrWhiteSpace(Ean2) ? Ean2!
         : !string.IsNullOrWhiteSpace(Ean3) ? Ean3!
         : string.Empty;

    public IEnumerable<string> Eans()
    {
        if (!string.IsNullOrWhiteSpace(Ean1)) yield return Ean1!;
        if (!string.IsNullOrWhiteSpace(Ean2)) yield return Ean2!;
        if (!string.IsNullOrWhiteSpace(Ean3)) yield return Ean3!;
    }
}
```

### 12.3 `Models/CmedConsultaResultado.cs`

```csharp
namespace ConferenciaNFs.Models;

/// <summary>
/// Linha pronta para a tela: produto + os tres precos ja resolvidos na aliquota escolhida.
/// </summary>
public sealed class CmedConsultaResultado
{
    public CmedProduto Produto { get; init; } = new();
    public string Aliquota { get; init; } = string.Empty;

    public decimal? Pf { get; init; }
    public decimal? Pmc { get; init; }
    public decimal? Pmvg { get; init; }

    public string Ean => Produto.EanPrincipal;
    public string Nome => Produto.Produto;
    public string Apresentacao => Produto.Apresentacao;
    public string Laboratorio => Produto.Laboratorio;

    public string PfTexto => Formatar(Pf);
    public string PmcTexto => Formatar(Pmc);
    public string PmvgTexto => Formatar(Pmvg);

    public bool TemPrecos => Pf.HasValue || Pmc.HasValue || Pmvg.HasValue;

    private static string Formatar(decimal? valor)
        => valor.HasValue ? valor.Value.ToString("C2", System.Globalization.CultureInfo.GetCultureInfo("pt-BR")) : "—";
}
```

### 12.4 `Infrastructure/CmedNumero.cs`

Porta fiel de `numero()` do Python, incluindo a correção do `*`.

```csharp
using System.Globalization;

namespace ConferenciaNFs.Infrastructure;

/// <summary>
/// Converte celulas de preco da CMED. Todas as celulas vem como TEXTO com virgula
/// decimal e, em alguns produtos isentos, um asterisco no fim ("8224,28*").
/// O asterisco marca isencao de ICMS e NAO altera o valor.
/// </summary>
public static class CmedNumero
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public static decimal? Converter(object? valor)
    {
        switch (valor)
        {
            case null:
                return null;
            case decimal d:
                return d;
            case double db:
                return (decimal)db;
            case float f:
                return (decimal)f;
            case int i:
                return i;
            case long l:
                return l;
            default:
                return Converter(valor.ToString());
        }
    }

    public static decimal? Converter(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
            return null;

        var limpo = texto.Replace('\u00A0', ' ').Trim();
        limpo = limpo.Replace("R$", string.Empty, StringComparison.OrdinalIgnoreCase);
        limpo = limpo.Replace("*", string.Empty).Trim();

        if (limpo.Length == 0)
            return null;

        // "---", "-", ". ." etc. nao sao preco.
        if (limpo.Trim(' ', '-', '.').Length == 0)
            return null;

        limpo = limpo.Replace(" ", string.Empty);

        if (limpo.Contains(','))
            limpo = limpo.Replace(".", string.Empty).Replace(',', '.');

        if (decimal.TryParse(limpo, NumberStyles.Number, CultureInfo.InvariantCulture, out var convertido))
            return convertido;

        return decimal.TryParse(limpo, NumberStyles.Number, PtBr, out convertido) ? convertido : null;
    }

    public static string Formatar(decimal? valor)
        => valor.HasValue ? valor.Value.ToString("C2", PtBr) : "—";
}
```

Tabela de teste (deve passar 100%):

| Entrada | Saída |
|---|---|
| `"37,48"` | `37.48` |
| `"1.234,56"` | `1234.56` |
| `"8224,28*"` | `8224.28` |
| `"R$ 27,44"` | `27.44` |
| `"—"` | `null` |
| `""` | `null` |
| `null` | `null` |
| `27.44` (double) | `27.44` |

### 12.5 `Infrastructure/CmedTexto.cs`

Normalização de cabeçalho e de EAN compartilhada pelo importador e pela consulta.

```csharp
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ConferenciaNFs.Infrastructure;

public static partial class CmedTexto
{
    [GeneratedRegex(@"\s+")]
    private static partial Regex EspacosRegex();

    [GeneratedRegex(@"\D")]
    private static partial Regex NaoDigitoRegex();

    /// <summary>
    /// NBSP -> espaco, trim, remove acentos, maiusculas, colapsa espacos.
    /// "PF 12 %  ALC" -> "PF 12 % ALC"; "CÓDIGO GGREM" -> "CODIGO GGREM".
    /// </summary>
    public static string NormalizarCabecalho(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
            return string.Empty;

        var simples = texto.Replace('\u00A0', ' ').Trim();
        var decomposto = simples.Normalize(NormalizationForm.FormD);
        var construtor = new StringBuilder(decomposto.Length);

        foreach (var caractere in decomposto)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(caractere) != UnicodeCategory.NonSpacingMark)
                construtor.Append(caractere);
        }

        var semAcento = construtor.ToString().Normalize(NormalizationForm.FormC);
        return EspacosRegex().Replace(semAcento.ToUpperInvariant(), " ").Trim();
    }

    /// <summary>
    /// "PF 18 %" com prefixo "PF " -> "18%"; "PF 12 %  ALC" -> "12% ALC".
    /// </summary>
    public static string RotuloPreco(string cabecalhoNormalizado, string prefixo)
    {
        if (!cabecalhoNormalizado.StartsWith(prefixo, StringComparison.Ordinal))
            return string.Empty;

        var resto = cabecalhoNormalizado[prefixo.Length..].Trim();
        resto = EspacosRegex().Replace(resto, " ");
        return resto.Replace(" %", "%").Trim();
    }

    /// <summary>
    /// Mantem somente digitos e exige pelo menos 8 (mesma regra do consulta-cmed).
    /// Preserva zeros a esquerda.
    /// </summary>
    public static string? NormalizarEan(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor))
            return null;

        var digitos = NaoDigitoRegex().Replace(valor, string.Empty);
        return digitos.Length >= 8 ? digitos : null;
    }
}
```

> `EanNormalizer` do app já normaliza para comparação de tabelas importadas. Use `CmedTexto.NormalizarEan` **na importação** (para montar `CmedEans`) e `EanNormalizer.ChaveComparacao` **na consulta**, exatamente como `DetalheNotaViewModel` faz hoje com `ObterPrecosPorEansAsync`. Assim o casamento CMED × NF segue a mesma regra das tabelas de preço.

---
## 13. Código C# — importador ClosedXML

### 13.1 `Infrastructure/CmedCatalogoImportador.cs`

Responsabilidades: abrir os dois `.xlsx`, localizar a aba de dados, mapear colunas **por nome**, ler linhas, unificar PMC+PMVG e devolver a lista pronta para gravação. Não toca em banco.

```csharp
using System.Globalization;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using ConferenciaNFs.Models;

namespace ConferenciaNFs.Infrastructure;

public sealed record CmedImportacaoResultado(
    IReadOnlyList<CmedProduto> Produtos,
    int TotalParesEan,
    IReadOnlyList<string> Aliquotas,
    string Publicacao,
    string FontePmc,
    string FontePmvg,
    IReadOnlyList<string> Avisos);

public static class CmedCatalogoImportador
{
    private static readonly Regex PublicacaoRegex = new(
        @"Publicada em\s+(\d{2}/\d{2}/\d{4})",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex DataNoNomeRegex = new(
        @"lista_(?:pmc|pmvg)_(\d{4})(\d{2})(\d{2})_",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Dictionary<string, string> CamposFixos = new(StringComparer.Ordinal)
    {
        ["SUBSTANCIA"] = "Substancia",
        ["CNPJ"] = "Cnpj",
        ["LABORATORIO"] = "Laboratorio",
        ["CODIGO GGREM"] = "Ggrem",
        ["REGISTRO"] = "Registro",
        ["EAN 1"] = "Ean1",
        ["EAN 2"] = "Ean2",
        ["EAN 3"] = "Ean3",
        ["PRODUTO"] = "Produto",
        ["APRESENTACAO"] = "Apresentacao",
        ["CLASSE TERAPEUTICA"] = "Classe",
        ["TIPO DE PRODUTO (STATUS DO PRODUTO)"] = "Tipo",
        ["REGIME DE PRECO"] = "Regime",
        ["RESTRICAO HOSPITALAR"] = "Restricao",
        ["CAP"] = "Cap",
        ["CONFAZ 87"] = "Confaz87",
        ["TARJA"] = "Tarja"
    };

    private const string PrefixoDestinacao = "DESTINACAO COMERCIAL";

    /// <summary>
    /// Le as duas planilhas e devolve o catalogo unificado.
    /// A PMC entra primeiro; a PMVG complementa PMC/PMVG e sobrescreve o PF (valores identicos na pratica).
    /// </summary>
    public static CmedImportacaoResultado Ler(
        string caminhoPmc,
        string caminhoPmvg,
        IProgress<string>? progresso = null)
    {
        if (!File.Exists(caminhoPmc))
            throw new FileNotFoundException("Planilha PMC nao encontrada.", caminhoPmc);
        if (!File.Exists(caminhoPmvg))
            throw new FileNotFoundException("Planilha PMVG nao encontrada.", caminhoPmvg);

        progresso?.Report("Lendo planilha PMC...");
        var pmc = LerPlanilha(caminhoPmc, "PMC", progresso);

        progresso?.Report("Lendo planilha PMVG...");
        var pmvg = LerPlanilha(caminhoPmvg, "PMVG", progresso);

        var avisos = new List<string>();

        if (pmc.Produtos.Count == 0)
            throw new InvalidOperationException(
                "Nenhuma linha de dados na planilha PMC. Arquivo errado ou layout novo da ANVISA.");
        if (pmvg.Produtos.Count == 0)
            throw new InvalidOperationException(
                "Nenhuma linha de dados na planilha PMVG. Arquivo errado ou layout novo da ANVISA.");

        if (pmc.Aliquotas.Count == 0)
            throw new InvalidOperationException(
                "Nenhuma coluna de preco PF reconhecida. O cabecalho da ANVISA mudou.");

        if (pmc.Produtos.Count < 1000)
            avisos.Add($"ATENCAO: apenas {pmc.Produtos.Count} produtos na PMC (esperado ~26.694).");

        // Ordem canonica = ordem das colunas PF na planilha PMC.
        var aliquotas = new List<string>(pmc.Aliquotas);
        foreach (var aliquota in pmvg.Aliquotas)
        {
            if (!aliquotas.Contains(aliquota, StringComparer.Ordinal))
                aliquotas.Add(aliquota);
        }

        progresso?.Report($"Unificando {pmc.Produtos.Count} PMC + {pmvg.Produtos.Count} PMVG...");

        var unificados = new Dictionary<string, CmedProduto>(StringComparer.Ordinal);
        foreach (var produto in pmc.Produtos)
            unificados[Chave(produto)] = produto;

        var novos = 0;
        foreach (var produto in pmvg.Produtos)
        {
            var chave = Chave(produto);
            if (!unificados.TryGetValue(chave, out var existente))
            {
                unificados[chave] = produto;
                novos++;
                continue;
            }

            // Mescla: mantem descritores da PMC, acrescenta PMC/PMVG e sobrescreve PF.
            var destino = CmedPrecos.Desserializar(existente.PrecosJson);
            var origem = CmedPrecos.Desserializar(produto.PrecosJson);

            foreach (var (aliquota, valor) in origem.Pf) destino.Pf[aliquota] = valor;
            foreach (var (aliquota, valor) in origem.Pmc) destino.Pmc[aliquota] = valor;
            foreach (var (aliquota, valor) in origem.Pmvg) destino.Pmvg[aliquota] = valor;

            existente.PrecosJson = destino.Serializar();
            existente.LinhaOrigem = $"{existente.LinhaOrigem}+{produto.LinhaOrigem}";
        }

        var produtos = unificados.Values.ToList();
        var pares = produtos.Sum(p => p.Eans().Distinct(StringComparer.Ordinal).Count());

        var publicacao = pmc.Publicacao ?? pmvg.Publicacao ?? DataDoNome(caminhoPmc) ?? "desconhecida";

        if (aliquotas.Count != 26)
            avisos.Add($"ATENCAO: {aliquotas.Count} aliquotas reconhecidas (esperado 26).");

        progresso?.Report(
            $"Catalogo pronto: {produtos.Count} produtos, {pares} EANs, {novos} exclusivos da PMVG.");

        return new CmedImportacaoResultado(
            produtos,
            pares,
            aliquotas,
            publicacao,
            Path.GetFileName(caminhoPmc),
            Path.GetFileName(caminhoPmvg),
            avisos);
    }

    private sealed record PlanilhaLida(
        List<CmedProduto> Produtos,
        List<string> Aliquotas,
        string? Publicacao);

    private static PlanilhaLida LerPlanilha(string caminho, string sigla, IProgress<string>? progresso)
    {
        using var livro = new XLWorkbook(caminho);

        var publicacao = LerPublicacao(livro);
        var aba = LocalizarAbaDados(livro);
        var ultimaColuna = aba.LastColumnUsed()?.ColumnNumber() ?? 0;
        var ultimaLinha = aba.LastRowUsed()?.RowNumber() ?? 0;

        if (ultimaColuna == 0 || ultimaLinha < 2)
            return new PlanilhaLida(new List<CmedProduto>(), new List<string>(), publicacao);

        var campos = new Dictionary<string, int>(StringComparer.Ordinal);
        var colunasPreco = new List<(int Coluna, string Tipo, string Rotulo)>();
        var aliquotas = new List<string>();

        for (var coluna = 1; coluna <= ultimaColuna; coluna++)
        {
            var titulo = CmedTexto.NormalizarCabecalho(aba.Cell(1, coluna).GetString());
            if (titulo.Length == 0)
                continue;

            if (CamposFixos.TryGetValue(titulo, out var campo))
                campos[campo] = coluna;

            if (titulo.StartsWith(PrefixoDestinacao, StringComparison.Ordinal))
            {
                campos["Destinacao"] = coluna;
                continue;
            }

            if (titulo.StartsWith("PF ", StringComparison.Ordinal))
            {
                var rotulo = CmedTexto.RotuloPreco(titulo, "PF ");
                colunasPreco.Add((coluna, CmedPrecos.TipoPf, rotulo));
                aliquotas.Add(rotulo);
            }
            else if (titulo.StartsWith("PMC ", StringComparison.Ordinal))
            {
                colunasPreco.Add((coluna, CmedPrecos.TipoPmc, CmedTexto.RotuloPreco(titulo, "PMC ")));
            }
            else if (titulo.StartsWith("PMVG ", StringComparison.Ordinal))
            {
                colunasPreco.Add((coluna, CmedPrecos.TipoPmvg, CmedTexto.RotuloPreco(titulo, "PMVG ")));
            }
        }

        var produtos = new List<CmedProduto>(capacidade: Math.Max(0, ultimaLinha - 1));

        for (var linha = 2; linha <= ultimaLinha; linha++)
        {
            var produto = new CmedProduto
            {
                LinhaOrigem = $"{sigla}:{linha}",
                Registro = Texto(aba, linha, campos, "Registro") ?? string.Empty,
                Ggrem = Texto(aba, linha, campos, "Ggrem") ?? string.Empty,
                Ean1 = CmedTexto.NormalizarEan(Texto(aba, linha, campos, "Ean1")),
                Ean2 = CmedTexto.NormalizarEan(Texto(aba, linha, campos, "Ean2")),
                Ean3 = CmedTexto.NormalizarEan(Texto(aba, linha, campos, "Ean3")),
                Substancia = Texto(aba, linha, campos, "Substancia") ?? string.Empty,
                Laboratorio = Texto(aba, linha, campos, "Laboratorio") ?? string.Empty,
                Cnpj = Texto(aba, linha, campos, "Cnpj") ?? string.Empty,
                Produto = Texto(aba, linha, campos, "Produto") ?? string.Empty,
                Apresentacao = Texto(aba, linha, campos, "Apresentacao") ?? string.Empty,
                Classe = Texto(aba, linha, campos, "Classe") ?? string.Empty,
                Tipo = Texto(aba, linha, campos, "Tipo") ?? string.Empty,
                Regime = Texto(aba, linha, campos, "Regime") ?? string.Empty,
                Restricao = Texto(aba, linha, campos, "Restricao") ?? string.Empty,
                Tarja = Texto(aba, linha, campos, "Tarja") ?? string.Empty,
                Destinacao = Texto(aba, linha, campos, "Destinacao") ?? string.Empty,
                Cap = Texto(aba, linha, campos, "Cap") ?? string.Empty,
                Confaz87 = Texto(aba, linha, campos, "Confaz87") ?? string.Empty
            };

            // Linha totalmente vazia: ignora.
            if (produto.Produto.Length == 0
                && produto.Registro.Length == 0
                && produto.Ean1 is null && produto.Ean2 is null)
            {
                continue;
            }

            var precos = new CmedPrecos();
            foreach (var (coluna, tipo, rotulo) in colunasPreco)
            {
                var valor = Preco(aba.Cell(linha, coluna));
                if (!valor.HasValue)
                    continue;

                switch (tipo)
                {
                    case CmedPrecos.TipoPf: precos.Pf[rotulo] = valor.Value; break;
                    case CmedPrecos.TipoPmc: precos.Pmc[rotulo] = valor.Value; break;
                    case CmedPrecos.TipoPmvg: precos.Pmvg[rotulo] = valor.Value; break;
                }
            }

            produto.PrecosJson = precos.Serializar();
            produtos.Add(produto);

            if (linha % 5000 == 0)
                progresso?.Report($"{sigla}: {linha} linhas lidas...");
        }

        return new PlanilhaLida(produtos, aliquotas, publicacao);
    }

    private static IXLWorksheet LocalizarAbaDados(XLWorkbook livro)
    {
        foreach (var aba in livro.Worksheets)
        {
            var primeira = aba.FirstRowUsed();
            if (primeira is null)
                continue;

            var titulos = new HashSet<string>(StringComparer.Ordinal);
            foreach (var celula in primeira.CellsUsed())
                titulos.Add(CmedTexto.NormalizarCabecalho(celula.GetString()));

            if (titulos.Contains("REGISTRO") && titulos.Contains("EAN 1") && titulos.Contains("PRODUTO"))
                return aba;
        }

        return livro.Worksheets.Last();
    }

    private static string? LerPublicacao(XLWorkbook livro)
    {
        var aba = livro.Worksheets.First();
        var ultimaLinha = Math.Min(aba.LastRowUsed()?.RowNumber() ?? 0, 40);
        var ultimaColuna = Math.Min(aba.LastColumnUsed()?.ColumnNumber() ?? 0, 20);

        for (var linha = 1; linha <= ultimaLinha; linha++)
        {
            for (var coluna = 1; coluna <= ultimaColuna; coluna++)
            {
                var texto = aba.Cell(linha, coluna).GetString();
                if (string.IsNullOrWhiteSpace(texto))
                    continue;

                var achado = PublicacaoRegex.Match(texto);
                if (achado.Success)
                    return achado.Groups[1].Value;
            }
        }

        return null;
    }

    private static string? DataDoNome(string caminho)
    {
        var achado = DataNoNomeRegex.Match(Path.GetFileName(caminho));
        return achado.Success
            ? $"{achado.Groups[3].Value}/{achado.Groups[2].Value}/{achado.Groups[1].Value}"
            : null;
    }

    private static string? Texto(IXLWorksheet aba, int linha, IReadOnlyDictionary<string, int> campos, string campo)
    {
        if (!campos.TryGetValue(campo, out var coluna))
            return null;

        var celula = aba.Cell(linha, coluna);
        if (celula.IsEmpty())
            return null;

        string texto;
        if (celula.DataType == XLDataType.Text)
        {
            texto = celula.GetString();
        }
        else if (celula.DataType == XLDataType.Number)
        {
            texto = celula.GetDouble().ToString("0.############", CultureInfo.InvariantCulture);
        }
        else
        {
            texto = celula.GetFormattedString();
        }

        texto = texto.Replace('\u00A0', ' ').Trim();
        return texto.Length == 0 ? null : texto;
    }

    private static decimal? Preco(IXLCell celula)
    {
        if (celula.IsEmpty())
            return null;

        if (celula.DataType == XLDataType.Number)
            return CmedNumero.Converter(celula.GetDouble().ToString("R", CultureInfo.InvariantCulture));

        return CmedNumero.Converter(celula.GetString());
    }

    private static string Chave(CmedProduto produto) => string.Join(
        '\u001F',
        produto.Registro,
        produto.Ggrem,
        produto.Ean1 ?? string.Empty,
        produto.Produto.ToUpperInvariant(),
        produto.Apresentacao.ToUpperInvariant());
}
```

### 13.2 Decisões e diferenças em relação ao Python

| Tema | Python | C# proposto | Motivo |
|---|---|---|---|
| Aba de dados | sempre a última | primeira aba cujo cabeçalho tenha `REGISTRO`+`EAN 1`+`PRODUTO`; fallback última | mais robusto se a ANVISA inserir aba de notas |
| Cabeçalho | linha 1 fixa | linha 1 fixa (mantido) | os dois arquivos atuais têm exatamente isso |
| Preço numérico | `float()` | `GetDouble` → string invariante → `CmedNumero` | evita artefato de `double→decimal` |
| EAN | `re.sub(r"\D","")`, mínimo 8 | idêntico em `CmedTexto.NormalizarEan` | preserva zero à esquerda |
| Unificação | `setdefault+update` | merge explícito tipo a tipo | mesma semântica, explícita |
| Publicação | capa + nome do arquivo | capa → nome → `"desconhecida"` | idêntico |
| Memória | streaming `read_only` | ClosedXML carrega tudo (~300–500 MB no pico) | limitação conhecida do ClosedXML |

> Se o consumo de memória do ClosedXML incomodar em máquinas de 4 GB, a alternativa é
> importar em um utilitário separado (console) e publicar o catálogo no PostgreSQL uma vez
> por mês. O Windows do caixa não precisa abrir os 50 MB de XLSX.

---
## 14. Código C# — repositório

Arquivo novo `Data/NotaFiscalRepository.Cmed.cs`. `NotaFiscalRepository` já é `public sealed partial class`, então basta usar o mesmo namespace; nada em `NotaFiscalRepository.cs` precisa mudar além da chamada de DDL.

```csharp
using System.Text.Json;
using ConferenciaNFs.Infrastructure;
using ConferenciaNFs.Models;
using Dapper;
using Npgsql;
using NpgsqlTypes;

namespace ConferenciaNFs.Data;

public sealed partial class NotaFiscalRepository
{
    private const string CmedChavePublicacao = "Cmed.Publicacao";
    private const string CmedChaveImportadoEm = "Cmed.ImportadoEm";
    private const string CmedChaveFontePmc = "Cmed.FontePmc";
    private const string CmedChaveFontePmvg = "Cmed.FontePmvg";
    private const string CmedChaveTotalProdutos = "Cmed.TotalProdutos";
    private const string CmedChaveTotalEans = "Cmed.TotalEans";
    private const string CmedChaveAliquotas = "Cmed.Aliquotas";

    private static void InicializarTabelaCmed(NpgsqlConnection connection)
    {
        connection.Execute("""
            CREATE TABLE IF NOT EXISTS CmedProdutos (
                Id            BIGINT GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
                Registro      TEXT NOT NULL DEFAULT '',
                Ggrem         TEXT NOT NULL DEFAULT '',
                Ean1          TEXT NULL,
                Ean2          TEXT NULL,
                Ean3          TEXT NULL,
                Substancia    TEXT NOT NULL DEFAULT '',
                Laboratorio   TEXT NOT NULL DEFAULT '',
                Cnpj          TEXT NOT NULL DEFAULT '',
                Produto       TEXT NOT NULL DEFAULT '',
                Apresentacao  TEXT NOT NULL DEFAULT '',
                Classe        TEXT NOT NULL DEFAULT '',
                Tipo          TEXT NOT NULL DEFAULT '',
                Regime        TEXT NOT NULL DEFAULT '',
                Restricao     TEXT NOT NULL DEFAULT '',
                Tarja         TEXT NOT NULL DEFAULT '',
                Destinacao    TEXT NOT NULL DEFAULT '',
                Cap           TEXT NOT NULL DEFAULT '',
                Confaz87      TEXT NOT NULL DEFAULT '',
                PrecosJson    TEXT NOT NULL DEFAULT '{}',
                LinhaOrigem   TEXT NOT NULL DEFAULT ''
            );

            CREATE TABLE IF NOT EXISTS CmedEans (
                Ean       TEXT NOT NULL,
                ProdutoId BIGINT NOT NULL REFERENCES CmedProdutos(Id) ON DELETE CASCADE,
                PRIMARY KEY (Ean, ProdutoId)
            );

            CREATE INDEX IF NOT EXISTS IX_CmedEans_Ean ON CmedEans (Ean);
            CREATE INDEX IF NOT EXISTS IX_CmedProdutos_Registro ON CmedProdutos (Registro);
            CREATE INDEX IF NOT EXISTS IX_CmedProdutos_Produto ON CmedProdutos (Produto);
            CREATE INDEX IF NOT EXISTS IX_CmedProdutos_Substancia ON CmedProdutos (Substancia);
            CREATE INDEX IF NOT EXISTS IX_CmedProdutos_Laboratorio ON CmedProdutos (Laboratorio);
            """);
    }

    // ---------------------------------------------------------------- importacao

    /// <summary>
    /// Le as duas planilhas em segundo plano e substitui o catalogo no PostgreSQL.
    /// Nada e apagado antes de a leitura terminar: se o XLSX estiver corrompido,
    /// o catalogo anterior continua valido.
    /// </summary>
    public async Task<CmedImportacaoResultado> ImportarCatalogoCmedAsync(
        string caminhoPmc,
        string caminhoPmvg,
        IProgress<string>? progresso = null,
        CancellationToken cancellationToken = default)
    {
        var resultado = await Task.Run(
            () => CmedCatalogoImportador.Ler(caminhoPmc, caminhoPmvg, progresso),
            cancellationToken);

        foreach (var aviso in resultado.Avisos)
            progresso?.Report(aviso);

        await SubstituirCatalogoCmedAsync(resultado, cancellationToken);
        return resultado;
    }

    public async Task SubstituirCatalogoCmedAsync(
        CmedImportacaoResultado resultado,
        CancellationToken cancellationToken = default)
    {
        await using var connection = CriarConexao();
        await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        try
        {
            await connection.ExecuteAsync(new CommandDefinition(
                "DELETE FROM CmedEans; DELETE FROM CmedProdutos;",
                transaction: transaction,
                cancellationToken: cancellationToken));

            // IDs explicitos 1..N: permite montar CmedEans sem round-trip.
            long id = 0;

            await using (var copia = await connection.BeginBinaryImportAsync("""
                COPY CmedProdutos (Id, Registro, Ggrem, Ean1, Ean2, Ean3, Substancia,
                    Laboratorio, Cnpj, Produto, Apresentacao, Classe, Tipo, Regime,
                    Restricao, Tarja, Destinacao, Cap, Confaz87, PrecosJson, LinhaOrigem)
                FROM STDIN (FORMAT BINARY)
                """, cancellationToken))
            {
                foreach (var produto in resultado.Produtos)
                {
                    id++;
                    produto.Id = id;

                    await copia.StartRowAsync(cancellationToken);
                    await copia.WriteAsync(id, NpgsqlDbType.Bigint, cancellationToken);
                    await copia.WriteAsync(produto.Registro, NpgsqlDbType.Text, cancellationToken);
                    await copia.WriteAsync(produto.Ggrem, NpgsqlDbType.Text, cancellationToken);
                    await EscreverTextoOuNuloAsync(copia, produto.Ean1, cancellationToken);
                    await EscreverTextoOuNuloAsync(copia, produto.Ean2, cancellationToken);
                    await EscreverTextoOuNuloAsync(copia, produto.Ean3, cancellationToken);
                    await copia.WriteAsync(produto.Substancia, NpgsqlDbType.Text, cancellationToken);
                    await copia.WriteAsync(produto.Laboratorio, NpgsqlDbType.Text, cancellationToken);
                    await copia.WriteAsync(produto.Cnpj, NpgsqlDbType.Text, cancellationToken);
                    await copia.WriteAsync(produto.Produto, NpgsqlDbType.Text, cancellationToken);
                    await copia.WriteAsync(produto.Apresentacao, NpgsqlDbType.Text, cancellationToken);
                    await copia.WriteAsync(produto.Classe, NpgsqlDbType.Text, cancellationToken);
                    await copia.WriteAsync(produto.Tipo, NpgsqlDbType.Text, cancellationToken);
                    await copia.WriteAsync(produto.Regime, NpgsqlDbType.Text, cancellationToken);
                    await copia.WriteAsync(produto.Restricao, NpgsqlDbType.Text, cancellationToken);
                    await copia.WriteAsync(produto.Tarja, NpgsqlDbType.Text, cancellationToken);
                    await copia.WriteAsync(produto.Destinacao, NpgsqlDbType.Text, cancellationToken);
                    await copia.WriteAsync(produto.Cap, NpgsqlDbType.Text, cancellationToken);
                    await copia.WriteAsync(produto.Confaz87, NpgsqlDbType.Text, cancellationToken);
                    await copia.WriteAsync(produto.PrecosJson, NpgsqlDbType.Text, cancellationToken);
                    await copia.WriteAsync(produto.LinhaOrigem, NpgsqlDbType.Text, cancellationToken);
                }

                await copia.CompleteAsync(cancellationToken);
            }

            await using (var copia = await connection.BeginBinaryImportAsync("""
                COPY CmedEans (Ean, ProdutoId) FROM STDIN (FORMAT BINARY)
                """, cancellationToken))
            {
                foreach (var produto in resultado.Produtos)
                {
                    foreach (var ean in produto.Eans().Distinct(StringComparer.Ordinal))
                    {
                        await copia.StartRowAsync(cancellationToken);
                        await copia.WriteAsync(ean, NpgsqlDbType.Text, cancellationToken);
                        await copia.WriteAsync(produto.Id, NpgsqlDbType.Bigint, cancellationToken);
                    }
                }

                await copia.CompleteAsync(cancellationToken);
            }

            // A coluna e identity: reposiciona a sequence para o proximo INSERT manual.
            await connection.ExecuteAsync(new CommandDefinition(
                "SELECT setval(pg_get_serial_sequence('cmedprodutos', 'id'), @Id, true)",
                new { Id = Math.Max(1, id) },
                transaction,
                cancellationToken: cancellationToken));

            var agora = DateTime.Now;
            var metadados = new (string Chave, string Valor)[]
            {
                (CmedChavePublicacao, resultado.Publicacao),
                (CmedChaveImportadoEm, agora.ToString("dd/MM/yyyy HH:mm")),
                (CmedChaveFontePmc, resultado.FontePmc),
                (CmedChaveFontePmvg, resultado.FontePmvg),
                (CmedChaveTotalProdutos, resultado.Produtos.Count.ToString()),
                (CmedChaveTotalEans, resultado.TotalParesEan.ToString()),
                (CmedChaveAliquotas, JsonSerializer.Serialize(resultado.Aliquotas))
            };

            foreach (var (chave, valor) in metadados)
            {
                await connection.ExecuteAsync(new CommandDefinition("""
                    INSERT INTO AppConfig (Chave, Valor)
                    VALUES (@Chave, @Valor)
                    ON CONFLICT (Chave) DO UPDATE SET Valor = EXCLUDED.Valor
                    """,
                    new { Chave = chave, Valor = valor },
                    transaction,
                    cancellationToken: cancellationToken));
            }

            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    private static async Task EscreverTextoOuNuloAsync(
        NpgsqlBinaryImporter copia,
        string? valor,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(valor))
            await copia.WriteNullAsync(cancellationToken);
        else
            await copia.WriteAsync(valor, NpgsqlDbType.Text, cancellationToken);
    }

    // ---------------------------------------------------------------- metadados

    public sealed record CmedMetadados(
        bool Importado,
        string Publicacao,
        string ImportadoEm,
        string FontePmc,
        string FontePmvg,
        int TotalProdutos,
        int TotalEans,
        IReadOnlyList<string> Aliquotas);

    private sealed class CmedConfigItem
    {
        public string Chave { get; set; } = string.Empty;
        public string Valor { get; set; } = string.Empty;
    }

    public async Task<CmedMetadados> ObterCmedMetadadosAsync(
        CancellationToken cancellationToken = default)
    {
        await using var connection = CriarConexao();
        await connection.OpenAsync(cancellationToken);

        var valores = (await connection.QueryAsync<CmedConfigItem>(
            new CommandDefinition(
                "SELECT Chave, Valor FROM AppConfig WHERE Chave LIKE 'Cmed.%'",
                cancellationToken: cancellationToken)))
            .ToDictionary(x => x.Chave, x => x.Valor, StringComparer.Ordinal);

        var total = await connection.ExecuteScalarAsync<long?>(new CommandDefinition(
            "SELECT COUNT(*) FROM CmedProdutos",
            cancellationToken: cancellationToken)) ?? 0;

        var eans = await connection.ExecuteScalarAsync<long?>(new CommandDefinition(
            "SELECT COUNT(*) FROM CmedEans",
            cancellationToken: cancellationToken)) ?? 0;

        var aliquotas = new List<string>();
        if (valores.TryGetValue(CmedChaveAliquotas, out var jsonAliquotas))
        {
            try
            {
                aliquotas = JsonSerializer.Deserialize<List<string>>(jsonAliquotas) ?? new List<string>();
            }
            catch (JsonException)
            {
                aliquotas = new List<string>();
            }
        }

        return new CmedMetadados(
            Importado: total > 0,
            Publicacao: valores.GetValueOrDefault(CmedChavePublicacao, string.Empty),
            ImportadoEm: valores.GetValueOrDefault(CmedChaveImportadoEm, string.Empty),
            FontePmc: valores.GetValueOrDefault(CmedChaveFontePmc, string.Empty),
            FontePmvg: valores.GetValueOrDefault(CmedChaveFontePmvg, string.Empty),
            TotalProdutos: (int)total,
            TotalEans: (int)eans,
            Aliquotas: aliquotas);
    }

    // ---------------------------------------------------------------- consulta

    private static string[] CmedCandidatosEan(string ean)
    {
        var limpo = CmedTexto.NormalizarEan(ean);
        if (limpo is null)
            return Array.Empty<string>();

        var candidatos = new List<string> { limpo };

        if (limpo.Length < 13)
            candidatos.Add(limpo.PadLeft(13, '0'));
        else if (limpo.Length > 13)
            candidatos.Add(limpo.TrimStart('0'));

        return candidatos.Distinct(StringComparer.Ordinal).ToArray();
    }

    /// <summary>
    /// Busca por EAN com a mesma tolerancia do consulta-cmed: 12 digitos acham o
    /// codigo de 13 com zero a esquerda e vice-versa.
    /// </summary>
    public async Task<IReadOnlyList<CmedProduto>> BuscarCmedPorEanAsync(
        string ean,
        CancellationToken cancellationToken = default)
    {
        var candidatos = CmedCandidatosEan(ean);
        if (candidatos.Length == 0)
            return Array.Empty<CmedProduto>();

        await using var connection = CriarConexao();
        await connection.OpenAsync(cancellationToken);

        var linhas = await connection.QueryAsync<CmedProduto>(new CommandDefinition("""
            SELECT DISTINCT p.*
            FROM CmedEans e
            JOIN CmedProdutos p ON p.Id = e.ProdutoId
            WHERE e.Ean = ANY(@Eans)
            ORDER BY p.Produto
            """,
            new { Eans = candidatos },
            cancellationToken: cancellationToken));

        return linhas.ToList();
    }

    public async Task<IReadOnlyList<CmedConsultaResultado>> ConsultarCmedAsync(
        string termo,
        string aliquota,
        int limite = 100,
        CancellationToken cancellationToken = default)
    {
        var texto = (termo ?? string.Empty).Trim();
        if (texto.Length == 0)
            return Array.Empty<CmedConsultaResultado>();

        var digitos = new string(texto.Where(char.IsDigit).ToArray());
        var somenteNumero = digitos.Length > 0 && !texto.Any(c => !char.IsDigit(c) && !char.IsWhiteSpace(c));

        IReadOnlyList<CmedProduto> produtos;
        if (somenteNumero && digitos.Length >= 8)
        {
            produtos = await BuscarCmedPorEanAsync(digitos, cancellationToken);
        }
        else
        {
            produtos = await BuscarCmedPorTextoAsync(texto, limite, cancellationToken);
        }

        return produtos.Select(p => MontarResultadoCmed(p, aliquota)).ToList();
    }

    private async Task<IReadOnlyList<CmedProduto>> BuscarCmedPorTextoAsync(
        string texto,
        int limite,
        CancellationToken cancellationToken)
    {
        var termos = texto
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Where(t => t.Length >= 2)
            .Take(6)
            .ToList();

        if (termos.Count == 0)
            return Array.Empty<CmedProduto>();

        var parametros = new DynamicParameters();
        var condicoes = new List<string>();

        for (var indice = 0; indice < termos.Count; indice++)
        {
            var nome = $"@T{indice}";
            parametros.Add($"T{indice}", $"%{termos[indice]}%");
            condicoes.Add($"""
                (Produto ILIKE {nome} OR Substancia ILIKE {nome}
                 OR Laboratorio ILIKE {nome} OR Registro ILIKE {nome})
                """);
        }

        parametros.Add("Limite", Math.Clamp(limite, 1, 500));

        var sql = $"""
            SELECT * FROM CmedProdutos
            WHERE {string.Join(" AND ", condicoes)}
            ORDER BY Produto
            LIMIT @Limite
            """;

        await using var connection = CriarConexao();
        await connection.OpenAsync(cancellationToken);

        var linhas = await connection.QueryAsync<CmedProduto>(
            new CommandDefinition(sql, parametros, cancellationToken: cancellationToken));

        return linhas.ToList();
    }

    /// <summary>
    /// Precos de varios EANs de uma vez (usado na conferencia de NF).
    /// Usa a MESMA chave de ObterPrecosPorEansAsync (EanNormalizer.ChaveComparacao:
    /// so digitos, sem zeros a esquerda), para cruzar NF x CMED x tabela importada.
    /// </summary>
    public async Task<IReadOnlyDictionary<string, IReadOnlyList<CmedConsultaResultado>>> ObterCmedPorEansAsync(
        IEnumerable<string> eans,
        string aliquota,
        CancellationToken cancellationToken = default)
    {
        var chaves = eans
            .Where(EanNormalizer.EhValido)
            .Select(EanNormalizer.ChaveComparacao)
            .Where(chave => chave.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        var resultado = new Dictionary<string, IReadOnlyList<CmedConsultaResultado>>(StringComparer.Ordinal);
        if (chaves.Length == 0)
            return resultado;

        var conjunto = chaves.ToHashSet(StringComparer.Ordinal);

        await using var connection = CriarConexao();
        await connection.OpenAsync(cancellationToken);

        var produtos = await connection.QueryAsync<CmedProduto>(new CommandDefinition("""
            SELECT DISTINCT p.*
            FROM CmedEans e
            JOIN CmedProdutos p ON p.Id = e.ProdutoId
            WHERE ltrim(e.Ean, '0') = ANY(@Chaves)
            """,
            new { Chaves = chaves },
            cancellationToken: cancellationToken));

        var porChave = new Dictionary<string, List<CmedConsultaResultado>>(StringComparer.Ordinal);

        foreach (var produto in produtos)
        {
            var linha = MontarResultadoCmed(produto, aliquota);
            foreach (var ean in produto.Eans())
            {
                var chave = EanNormalizer.ChaveComparacao(ean);
                if (chave.Length == 0 || !conjunto.Contains(chave))
                    continue;

                if (!porChave.TryGetValue(chave, out var lista))
                    porChave[chave] = lista = new List<CmedConsultaResultado>();

                lista.Add(linha);
            }
        }

        foreach (var (chave, lista) in porChave)
            resultado[chave] = lista;

        return resultado;
    }

    private static CmedConsultaResultado MontarResultadoCmed(CmedProduto produto, string aliquota)
    {
        var precos = produto.Precos;
        return new CmedConsultaResultado
        {
            Produto = produto,
            Aliquota = aliquota,
            Pf = precos.Obter(CmedPrecos.TipoPf, aliquota),
            Pmc = precos.Obter(CmedPrecos.TipoPmc, aliquota),
            Pmvg = precos.Obter(CmedPrecos.TipoPmvg, aliquota)
        };
    }
}
```

### 14.1 Por que `CriarConexao()` e não `AbrirConexao()`

`AbrirConexao()` (linha 100 de `NotaFiscalRepository.cs`) tenta 3 vezes com `ClearAllPools` e `Thread.Sleep`, o que é adequado só à inicialização. `CriarConexao()` (linha 3647) apenas instancia. Métodos assíncronos de tela devem usar `CriarConexao()` + `OpenAsync`, como `ListarPrecosImportacoesAsync` já faz.

### 14.2 Custo de cada operação

| Operação | Volume | Tempo medido/estimado |
|---|---|---|
| Ler 2 XLSX (ClosedXML) | 53 mil linhas | 25–60 s |
| `COPY` de 26.694 produtos | ~27 MB de texto | 1–3 s |
| `COPY` de 27.977 EANs | — | < 1 s |
| `DELETE` + `COMMIT` | — | < 1 s |
| Busca por EAN | índice único | < 5 ms |
| Busca por texto (`ILIKE`) | 26 mil linhas | 50–200 ms |

Para comparação: a tela `ListarPrecosImportacoesAsync` já carrega tabelas inteiras na memória. O CMED não precisa disso.

### 14.3 Chamada de inicialização

Em `NotaFiscalRepository.cs`, linha 180:

```csharp
        InicializarTabelaPrecos(connection);
        InicializarTabelaCmed(connection);          // <-- acrescentar
        CorrigirNotasLojasVsm2a5(connection);
```

---
## 15. Código C# — comparador de preços

### 15.1 `Infrastructure/CmedPrecoComparador.cs`

Reaproveita as cores, a tolerância e o fator azul já usados por `ComparacaoPrecoTabela` (`ComparacaoPrecoValores.ToleranciaReais = 0,02m`, `FaixaAzulFator = 1,10m`), para que a leitura visual da tela seja idêntica.

```csharp
using System.Globalization;
using ConferenciaNFs.Models;

namespace ConferenciaNFs.Infrastructure;

public sealed record CmedAvaliacao(
    string Cor,
    string Texto,
    string Tipo,
    string Aliquota,
    decimal? Teto,
    decimal? PercentualSobreTeto);

public static class CmedPrecoComparador
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>
    /// Custo da NF (o que a distribuidora cobrou) contra o PF (teto de fabrica/distribuidora).
    /// </summary>
    public static CmedAvaliacao AvaliarCusto(
        decimal? custoNf,
        CmedConsultaResultado? cmed,
        bool notaIncluiSt)
    {
        if (cmed is null)
            return new CmedAvaliacao(ComparacaoPrecoValores.Cinza, "Fora da CMED", "PF", string.Empty, null, null);

        if (!cmed.Pf.HasValue || cmed.Pf.Value <= 0)
            return new CmedAvaliacao(ComparacaoPrecoValores.Cinza, "CMED sem PF", "PF", cmed.Aliquota, null, null);

        if (!custoNf.HasValue || custoNf.Value <= 0)
            return new CmedAvaliacao(ComparacaoPrecoValores.Cinza, "Sem custo", "PF", cmed.Aliquota, cmed.Pf, null);

        // PF nao inclui ICMS-ST/FCP-ST. Se o custo da NF ja traz ST, a comparacao mentiria.
        if (notaIncluiSt)
            return new CmedAvaliacao(
                ComparacaoPrecoValores.Cinza,
                "NF com ST: PF nao comparavel",
                "PF",
                cmed.Aliquota,
                cmed.Pf,
                null);

        var teto = cmed.Pf.Value;
        var custo = custoNf.Value;
        var diferencaPercentual = (custo / teto - 1m) * 100m;
        var textoBase = $"PF {teto.ToString("C2", PtBr)} ({cmed.Aliquota})";

        if (custo <= teto + ComparacaoPrecoValores.ToleranciaReais)
            return new CmedAvaliacao(ComparacaoPrecoValores.Verde, textoBase, "PF", cmed.Aliquota, teto, diferencaPercentual);

        if (custo <= teto * ComparacaoPrecoValores.FaixaAzulFator + ComparacaoPrecoValores.ToleranciaReais)
        {
            var texto = $"{textoBase} — custo {diferencaPercentual.ToString("0,0", PtBr)}% acima";
            return new CmedAvaliacao(ComparacaoPrecoValores.AzulClaro, texto, "PF", cmed.Aliquota, teto, diferencaPercentual);
        }

        var acima = $"{textoBase} — custo {diferencaPercentual.ToString("0,0", PtBr)}% ACIMA DO TETO";
        return new CmedAvaliacao(ComparacaoPrecoValores.Vermelho, acima, "PF", cmed.Aliquota, teto, diferencaPercentual);
    }

    /// <summary>
    /// Preco de venda ao consumidor contra o PMC (teto de varejo). Acima do PMC e infracao,
    /// nao apenas alerta comercial.
    /// </summary>
    public static CmedAvaliacao AvaliarVenda(decimal? precoVenda, CmedConsultaResultado? cmed)
    {
        if (cmed is null)
            return new CmedAvaliacao(ComparacaoPrecoValores.Cinza, "Fora da CMED", "PMC", string.Empty, null, null);

        if (!cmed.Pmc.HasValue || cmed.Pmc.Value <= 0)
            return new CmedAvaliacao(ComparacaoPrecoValores.Cinza, "CMED sem PMC (uso hospitalar)", "PMC", cmed.Aliquota, null, null);

        if (!precoVenda.HasValue || precoVenda.Value <= 0)
            return new CmedAvaliacao(ComparacaoPrecoValores.Cinza, "Sem preco de venda", "PMC", cmed.Aliquota, cmed.Pmc, null);

        var teto = cmed.Pmc.Value;
        var venda = precoVenda.Value;
        var diferenca = (venda / teto - 1m) * 100m;
        var textoBase = $"PMC {teto.ToString("C2", PtBr)} ({cmed.Aliquota})";

        if (venda <= teto + ComparacaoPrecoValores.ToleranciaReais)
            return new CmedAvaliacao(ComparacaoPrecoValores.Verde, textoBase, "PMC", cmed.Aliquota, teto, diferenca);

        if (venda <= teto * ComparacaoPrecoValores.FaixaAzulFator)
        {
            var texto = $"{textoBase} — venda {diferenca.ToString("0,0", PtBr)}% acima";
            return new CmedAvaliacao(ComparacaoPrecoValores.AzulClaro, texto, "PMC", cmed.Aliquota, teto, diferenca);
        }

        var acima = $"{textoBase} — venda {diferenca.ToString("0,0", PtBr)}% ACIMA DO PMC";
        return new CmedAvaliacao(ComparacaoPrecoValores.Vermelho, acima, "PMC", cmed.Aliquota, teto, diferenca);
    }

    /// <summary>
    /// Aliquota efetiva da maquina, com fallback seguro. Nunca devolve vazio.
    /// </summary>
    public static string AliquotaConfigurada(IReadOnlyList<string> aliquotasDisponiveis)
    {
        var configurada = (AppSettingsStore.Instance.Data.AliquotaIcmsCmed ?? string.Empty).Trim();

        if (configurada.Length > 0
            && (aliquotasDisponiveis.Count == 0
                || aliquotasDisponiveis.Contains(configurada, StringComparer.Ordinal)))
        {
            return configurada;
        }

        if (aliquotasDisponiveis.Contains("18%", StringComparer.Ordinal))
            return "18%";

        return aliquotasDisponiveis.Count > 0 ? aliquotasDisponiveis[0] : "18%";
    }
}
```

### 15.2 Gancho na pré-nota (conferência de NF)

Este é o ponto de maior retorno. Hoje, quando o item não está em nenhuma tabela importada, `PreNotaViewModel` pinta de cinza “Fora da planilha” (linha 456). Com o CMED, o item passa a ser comparado ao **PF** mesmo sem tabela importada.

**Passo 1** — em `ViewModels/PreNotaLinha.cs`, depois de `AplicarForaDaPlanilha()` (linha 77):

```csharp
    public void AplicarCmed(CmedAvaliacao avaliacao)
    {
        ComparacaoResultado = avaliacao.Cor;
        TextoVsTabela = avaliacao.Texto;
    }
```

**Passo 2** — em `ViewModels/PreNotaViewModel.cs`, logo após `var mapa = await _repository.ObterPrecosPorEansAsync(ids, eans);` (linha 432):

```csharp
            // Fonte adicional: CMED (PF/PMC/PMVG). Falha aqui nao pode impedir a conferencia.
            IReadOnlyDictionary<string, IReadOnlyList<CmedConsultaResultado>> cmedPorChave;
            try
            {
                var metadadosCmed = await _repository.ObterCmedMetadadosAsync();
                var aliquotaCmed = CmedPrecoComparador.AliquotaConfigurada(metadadosCmed.Aliquotas);
                cmedPorChave = metadadosCmed.Importado
                    ? await _repository.ObterCmedPorEansAsync(eans, aliquotaCmed)
                    : new Dictionary<string, IReadOnlyList<CmedConsultaResultado>>(StringComparer.Ordinal);
            }
            catch
            {
                cmedPorChave = new Dictionary<string, IReadOnlyList<CmedConsultaResultado>>(StringComparer.Ordinal);
            }
```

**Passo 3** — substituir o bloco `if (escolha is null)` (linhas 454–459) por:

```csharp
                if (escolha is null)
                {
                    var chaveEan = EanNormalizer.ChaveComparacao(linha.BarrasEan);
                    var chaveTrib = EanNormalizer.ChaveComparacao(linha.BarrasEanTrib);

                    CmedConsultaResultado? cmed = null;
                    if (chaveEan.Length > 0 && cmedPorChave.TryGetValue(chaveEan, out var porEan))
                        cmed = porEan.FirstOrDefault();
                    else if (chaveTrib.Length > 0 && cmedPorChave.TryGetValue(chaveTrib, out var porTrib))
                        cmed = porTrib.FirstOrDefault();

                    if (cmed is not null)
                    {
                        var avaliacao = CmedPrecoComparador.AvaliarCusto(
                            linha.CustoNota,
                            cmed,
                            ComparacaoPrecoTabela.NotaIncluiSt(0, _nota.ApelidoLoja));

                        linha.AplicarCmed(avaliacao);

                        switch (avaliacao.Cor)
                        {
                            case ComparacaoPrecoValores.Verde: verde++; break;
                            case ComparacaoPrecoValores.AzulClaro: azul++; break;
                            case ComparacaoPrecoValores.Vermelho: vermelho++; break;
                            default: cinza++; break;
                        }

                        continue;
                    }

                    linha.AplicarForaDaPlanilha();
                    cinza++;
                    continue;
                }
```

Isso mantém a prioridade atual: **tabela importada primeiro, CMED como reserva**. Se quiser CMED sempre (inclusive quando há tabela), basta inverter a ordem e rodar o CMED antes de `escolha is null`.

**Passo 4** (opcional) — mesma ideia em `ViewModels/DetalheNotaViewModel.cs` (`CompararPrecosAsync`, linha 150): o mapa de `ObterCmedPorEansAsync` alimenta `ItemNotaPrecoLinha` quando a tabela não tem o EAN, usando `AplicarCmed` equivalente. Faça só depois de validar a pré-nota; a pós-conferência tem menos urgência.

### 15.3 Regras de negócio embutidas (e o porquê)

| Situação | Classificação | Motivo |
|---|---|---|
| custo ≤ PF + R$ 0,02 | verde | dentro do teto legal |
| PF < custo ≤ PF × 1,10 | azul | acima do teto, mas dentro da faixa tolerada já usada pelo app |
| custo > PF × 1,10 | vermelho | cobrança acima do teto de fábrica |
| NF com ICMS-ST (`CustoItemNota.CodLojaParana = 29`) | cinza informativo | PF não embute ST; comparar inflaria o custo |
| produto sem PMC (hospitalar) | cinza “CMED sem PMC” | ausência não é zero |
| venda > PMC × 1,10 | vermelho | infração de preço máximo ao consumidor |
| venda entre PMC e PMC × 1,10 | azul | acima do teto com margem de arredondamento |

> A tolerância de R$ 0,02 e o fator 1,10 são **os mesmos** de `ComparacaoPrecoTabela`. Não invente números novos: o usuário já aprendeu a ler essas cores.

### 15.4 Alerta de venda acima do PMC (fase futura)

Exige dados de venda do VSM. A consulta seria `myouro.itens_venda`/`produtos`, hoje **sem `SELECT`** para o usuário `compras` (apenas `compras`, `itens_compra`, `pedido`, `pedidoitens`, `sugestoes`, `sugestaoitens`). Sem grant, não implemente: a tela mostraria “sem dados” e o usuário perderia confiança no recurso.

Ordem recomendada quando houver acesso:
1. pedir `SELECT` em uma **view** `vw_conferencia_vendas` (produto, EAN, data, preço unitário, loja), nunca nas tabelas cruas;
2. `pmc` do catálogo pela mesma chave `ltrim(ean,'0')`;
3. listar somente as vendas com `preco_unitario > pmc * 1.10` e data dentro do período.

---

## 16. Código C# — tela de consulta

### 16.1 `ViewModels/ConsultaCmedViewModel.cs`

```csharp
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using ConferenciaNFs.Data;
using ConferenciaNFs.Infrastructure;
using ConferenciaNFs.Models;

namespace ConferenciaNFs.ViewModels;

public sealed class ConsultaCmedViewModel : ViewModelBase
{
    private readonly NotaFiscalRepository _repository;
    private string _termo = string.Empty;
    private string _mensagem = "Digite ou leia o codigo de barras (EAN).";
    private string _aliquota = "18%";
    private bool _isCarregando;
    private CmedConsultaResultado? _selecionado;

    public ConsultaCmedViewModel(NotaFiscalRepository repository)
    {
        _repository = repository;

        BuscarCommand = new AsyncRelayCommand(_ => BuscarAsync());
        CopiarEanCommand = new RelayCommand(_ => CopiarEan());
        ImportarCommand = new AsyncRelayCommand(_ => ImportarAsync());

        Resultados = new ObservableCollection<CmedConsultaResultado>();
        Aliquotas = new ObservableCollection<string>();
    }

    public ObservableCollection<CmedConsultaResultado> Resultados { get; }
    public ObservableCollection<string> Aliquotas { get; }

    public ICommand BuscarCommand { get; }
    public ICommand CopiarEanCommand { get; }
    public ICommand ImportarCommand { get; }

    public string Termo
    {
        get => _termo;
        set => SetProperty(ref _termo, value);
    }

    public string Mensagem
    {
        get => _mensagem;
        private set => SetProperty(ref _mensagem, value);
    }

    public string Aliquota
    {
        get => _aliquota;
        set
        {
            if (!SetProperty(ref _aliquota, value))
                return;

            AplicarAliquotaNosResultados();
        }
    }

    public bool IsCarregando
    {
        get => _isCarregando;
        private set => SetProperty(ref _isCarregando, value);
    }

    public CmedConsultaResultado? Selecionado
    {
        get => _selecionado;
        set
        {
            if (SetProperty(ref _selecionado, value))
                OnPropertyChanged(nameof(Detalhe));
        }
    }

    public string Detalhe => Selecionado is null
        ? "Selecione um produto."
        : string.Join(Environment.NewLine, new[]
        {
            $"Produto        {Selecionado.Produto.Produto}",
            $"Apresentacao   {Selecionado.Produto.Apresentacao}",
            $"Laboratorio    {Selecionado.Produto.Laboratorio}",
            $"CNPJ           {Selecionado.Produto.Cnpj}",
            $"Registro       {Selecionado.Produto.Registro}",
            $"GGREM          {Selecionado.Produto.Ggrem}",
            $"Substancia     {Selecionado.Produto.Substancia}",
            $"Classe         {Selecionado.Produto.Classe}",
            $"Tipo           {Selecionado.Produto.Tipo}",
            $"Regime         {Selecionado.Produto.Regime}",
            $"Tarja          {Selecionado.Produto.Tarja}",
            $"Restricao      {Selecionado.Produto.Restricao}",
            $"CAP            {Selecionado.Produto.Cap}",
            $"CONFAZ 87      {Selecionado.Produto.Confaz87}",
            $"Destinacao     {Selecionado.Produto.Destinacao}",
            $"EANs           {string.Join(", ", Selecionado.Produto.Eans())}",
            string.Empty,
            $"PF             {Selecionado.PfTexto}   (teto distribuidora, ICMS {Selecionado.Aliquota})",
            $"PMC            {Selecionado.PmcTexto}   (teto farmacia, ICMS {Selecionado.Aliquota})",
            $"PMVG           {Selecionado.PmvgTexto}   (venda ao governo)"
        });

    public async Task CarregarAsync()
    {
        try
        {
            var metadados = await _repository.ObterCmedMetadadosAsync();

            Aliquotas.Clear();
            foreach (var aliquota in metadados.Aliquotas)
                Aliquotas.Add(aliquota);

            if (!metadados.Importado)
            {
                Mensagem = "Catalogo CMED nao importado. Use Importar planilhas.";
                return;
            }

            _aliquota = CmedPrecoComparador.AliquotaConfigurada(metadados.Aliquotas);
            OnPropertyChanged(nameof(Aliquota));

            Mensagem =
                $"CMED {metadados.Publicacao} | {metadados.TotalProdutos:N0} produtos | " +
                $"{metadados.TotalEans:N0} EANs | importado em {metadados.ImportadoEm}";
        }
        catch (Exception ex)
        {
            Mensagem = $"Falha ao ler o catalogo CMED: {ex.Message}";
        }
    }

    private async Task BuscarAsync()
    {
        if (IsCarregando)
            return;

        var termo = (Termo ?? string.Empty).Trim();
        if (termo.Length == 0)
            return;

        try
        {
            IsCarregando = true;
            var linhas = await _repository.ConsultarCmedAsync(termo, Aliquota);

            Resultados.Clear();
            foreach (var linha in linhas)
                Resultados.Add(linha);

            Selecionado = Resultados.FirstOrDefault();
            Mensagem = Resultados.Count == 0
                ? $"Nada encontrado para \"{termo}\"."
                : $"{Resultados.Count} resultado(s) para \"{termo}\" (ICMS {Aliquota}).";
        }
        catch (Exception ex)
        {
            Mensagem = $"Falha na consulta: {ex.Message}";
        }
        finally
        {
            IsCarregando = false;
        }
    }

    private void AplicarAliquotaNosResultados()
    {
        if (Resultados.Count == 0)
            return;

        // Recalcula sem ir ao banco: o JSON ja esta na memoria de cada produto.
        for (var indice = 0; indice < Resultados.Count; indice++)
        {
            var atual = Resultados[indice];
            Resultados[indice] = new CmedConsultaResultado
            {
                Produto = atual.Produto,
                Aliquota = Aliquota,
                Pf = atual.Produto.Precos.Obter(CmedPrecos.TipoPf, Aliquota),
                Pmc = atual.Produto.Precos.Obter(CmedPrecos.TipoPmc, Aliquota),
                Pmvg = atual.Produto.Precos.Obter(CmedPrecos.TipoPmvg, Aliquota)
            };
        }

        Selecionado = Resultados.FirstOrDefault();
        Mensagem = $"{Resultados.Count} resultado(s) (ICMS {Aliquota}).";
    }

    private void CopiarEan()
    {
        if (Selecionado is null)
            return;

        var ean = Selecionado.Produto.EanPrincipal;
        if (ean.Length == 0)
            return;

        Clipboard.SetText(ean);
        Mensagem = $"EAN {ean} copiado.";
    }

    private async Task ImportarAsync()
    {
        var dialogoPmc = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Planilha PMC da CMED",
            Filter = "Planilha Excel (*.xlsx)|*.xlsx",
            CheckFileExists = true
        };
        if (dialogoPmc.ShowDialog() != true)
            return;

        var dialogoPmvg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Planilha PMVG da CMED",
            Filter = "Planilha Excel (*.xlsx)|*.xlsx",
            CheckFileExists = true
        };
        if (dialogoPmvg.ShowDialog() != true)
            return;

        try
        {
            IsCarregando = true;
            var progresso = new Progress<string>(texto => Mensagem = texto);
            var resultado = await _repository.ImportarCatalogoCmedAsync(
                dialogoPmc.FileName,
                dialogoPmvg.FileName,
                progresso);

            await CarregarAsync();
            Mensagem =
                $"Importado: {resultado.Produtos.Count:N0} produtos, " +
                $"{resultado.TotalParesEan:N0} EANs, publicacao {resultado.Publicacao}.";
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Nao foi possivel importar a CMED.\n\n{ex.Message}",
                "Importar CMED",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Mensagem = "Importacao cancelada. O catalogo anterior segue valido.";
        }
        finally
        {
            IsCarregando = false;
        }
    }
}
```

> `AsyncRelayCommand` (linha 29 de `ViewModels/RelayCommand.cs`) já impede execução concorrente e faz `RaiseCanExecuteChanged`. Use-o para `Buscar` e `Importar`; `RelayCommand` simples para copiar.

### 16.2 `Views/ConsultaCmedWindow.xaml`

Estrutura enxuta, usando os estilos que o app já tem (`PageTitleStyle`, `PageSubtitleStyle`, `ModernDataGridStyle`, `Brush.Background`, `Brush.Accent`, `Font.Primary`).

```xml
<Window x:Class="ConferenciaNFs.Views.ConsultaCmedWindow"
        xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="Consulta CMED — preços de medicamentos"
        Height="720" Width="1020"
        MinHeight="560" MinWidth="820"
        Icon="pack://application:,,,/Assets/app.ico"
        WindowStartupLocation="CenterOwner"
        Background="{DynamicResource Brush.Background}"
        FontFamily="{StaticResource Font.Primary}">

    <Grid Margin="22,20">
        <Grid.RowDefinitions>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="*"/>
            <RowDefinition Height="Auto"/>
        </Grid.RowDefinitions>

        <DockPanel Grid.Row="0" Margin="0,0,0,12">
            <StackPanel DockPanel.Dock="Left">
                <TextBlock Text="Consulta CMED"
                           Style="{StaticResource PageTitleStyle}"
                           FontSize="22"/>
                <TextBlock Text="{Binding Mensagem}"
                           Style="{StaticResource PageSubtitleStyle}"
                           FontSize="12"
                           TextWrapping="Wrap"/>
            </StackPanel>

            <StackPanel Orientation="Horizontal" HorizontalAlignment="Right" VerticalAlignment="Top">
                <TextBlock Text="ICMS"
                           VerticalAlignment="Center"
                           Margin="0,0,6,0"/>
                <ComboBox Width="120"
                          ItemsSource="{Binding Aliquotas}"
                          SelectedItem="{Binding Aliquota, Mode=TwoWay}"/>
                <Button Content="Importar planilhas"
                        Command="{Binding ImportarCommand}"
                        Margin="10,0,0,0"/>
            </StackPanel>
        </DockPanel>

        <DockPanel Grid.Row="1" Margin="0,0,0,12">
            <Button DockPanel.Dock="Right"
                    Content="Buscar"
                    Command="{Binding BuscarCommand}"
                    IsDefault="True"
                    MinWidth="96"
                    Margin="8,0,0,0"/>
            <Button DockPanel.Dock="Right"
                    Content="Copiar EAN"
                    Command="{Binding CopiarEanCommand}"
                    MinWidth="96"
                    Margin="8,0,0,0"/>
            <TextBox Text="{Binding Termo, UpdateSourceTrigger=PropertyChanged}"
                     FontSize="15"
                     Padding="8,6"
                     VerticalContentAlignment="Center"
                     ToolTip="EAN, registro, nome, substância ou laboratório"/>
        </DockPanel>

        <Grid Grid.Row="2">
            <Grid.ColumnDefinitions>
                <ColumnDefinition Width="2*"/>
                <ColumnDefinition Width="1.1*"/>
            </Grid.ColumnDefinitions>

            <DataGrid Grid.Column="0"
                      ItemsSource="{Binding Resultados}"
                      SelectedItem="{Binding Selecionado, Mode=TwoWay}"
                      Style="{StaticResource ModernDataGridStyle}"
                      AutoGenerateColumns="False"
                      IsReadOnly="True"
                      SelectionMode="Single">
                <DataGrid.Columns>
                    <DataGridTextColumn Header="EAN" Binding="{Binding Ean}" Width="130"/>
                    <DataGridTextColumn Header="Produto" Binding="{Binding Nome}" Width="*"/>
                    <DataGridTextColumn Header="Apresentação" Binding="{Binding Apresentacao}" Width="2*"/>
                    <DataGridTextColumn Header="Laboratório" Binding="{Binding Laboratorio}" Width="1.4*"/>
                    <DataGridTextColumn Header="PF" Binding="{Binding PfTexto}" Width="96"/>
                    <DataGridTextColumn Header="PMC" Binding="{Binding PmcTexto}" Width="96"/>
                </DataGrid.Columns>
            </DataGrid>

            <Border Grid.Column="1"
                    Margin="12,0,0,0"
                    Padding="14"
                    CornerRadius="8"
                    Background="{DynamicResource Brush.Surface}">
                <ScrollViewer VerticalScrollBarVisibility="Auto">
                    <TextBlock Text="{Binding Detalhe}"
                               FontFamily="Consolas"
                               FontSize="12"
                               TextWrapping="Wrap"/>
                </ScrollViewer>
            </Border>
        </Grid>

        <TextBlock Grid.Row="3"
                   Margin="0,10,0,0"
                   FontSize="11"
                   Opacity="0.7"
                   TextWrapping="Wrap"
                   Text="PF = teto da distribuidora | PMC = teto da farmácia | PMVG = venda ao governo. Fonte: lista CMED/ANVISA (dados públicos)."/>
    </Grid>
</Window>
```

### 16.3 `Views/ConsultaCmedWindow.xaml.cs`

```csharp
using System.Windows;
using ConferenciaNFs.Data;
using ConferenciaNFs.ViewModels;

namespace ConferenciaNFs.Views;

public partial class ConsultaCmedWindow : Window
{
    private readonly ConsultaCmedViewModel _viewModel;

    public ConsultaCmedWindow(NotaFiscalRepository repository)
    {
        InitializeComponent();

        _viewModel = new ConsultaCmedViewModel(repository);
        DataContext = _viewModel;

        WindowPinService.Instance.RegistrarJanela(this);
        Loaded += async (_, _) => await _viewModel.CarregarAsync();
    }
}
```

O construtor segue exatamente o padrão de `GerenciarPrecosWindow.xaml.cs` (linhas 1–16), inclusive `WindowPinService.Instance.RegistrarJanela(this)`.

### 16.4 Ajuste no `async void` do `Loaded`

`LoadError`/exceção em `CarregarAsync` já é capturada dentro do método, portanto o `async void` não derruba o app. Se preferir rigor, troque por:

```csharp
        Loaded += OnLoaded;

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        await _viewModel.CarregarAsync();
    }
```

---
## 17. Pontos de enganche no app existente

### 17.1 `Infrastructure/AppSettingsStore.cs` — alíquota por máquina

Depois da propriedade `DuploCliqueCopiaNumero` (linha 182), antes do bloco `UltimoIntervalo*`:

```csharp
    /// <summary>
    /// Aliquota de ICMS usada para ler a CMED nesta maquina: "18%", "12%", "18% ALC", ...
    /// Local — cada loja pode estar em um estado diferente.
    /// </summary>
    public string AliquotaIcmsCmed { get; set; } = "18%";
```

Em `app-settings.example.json`:

```json
{
  "JanelaFixadaNoTopo": false,
  "TemaEscuro": false,
  "DuploCliqueCopiaNumero": false,
  "ConnectionString": "Host=127.0.0.1;Port=5432;Database=conferencia_nfs_1;Username=conferencia;Password=1234",
  "MysqlConnectionString": "Server=192.168.21.2;Port=33021;Database=myouro;User ID=compras;Password=",
  "SincronizarVsm": false,
  "PessoaIdNestePc": 0,
  "AliquotaIcmsCmed": "18%"
}
```

O arquivo real fica em `%AppData%\ConferenciaNFs\app-settings.json` (`AppSettingsStore.PastaDados`, linha 31). Como o JSON é desserializado com `JsonSerializer` padrão, chaves ausentes assumem o valor inicial `"18%"` — nenhuma migração é necessária.

> `ALC` = Área de Livre Comércio. Se a loja estiver em Manaus ou faixa de fronteira, use a variante `ALC` da alíquota (`18% ALC`). A UI mostra as 26 opções exatamente como publicadas.

### 17.2 `ViewModels/DashboardViewModel.cs` — comando e abertura da janela

**a)** No construtor, depois de `PesquisarProdutoCommand` (linha 79):

```csharp
        ConsultaCmedCommand = new RelayCommand(AbrirConsultaCmed);
```

**b)** Na declaração das propriedades, depois de `PesquisarProdutoCommand` (linha 333):

```csharp
    public ICommand ConsultaCmedCommand { get; }
```

**c)** Junto de `PesquisarProduto` (linha 1324), acrescentar:

```csharp
    private void AbrirConsultaCmed(object? parameter)
    {
        var janela = new ConsultaCmedWindow(_repository)
        {
            Owner = Application.Current.MainWindow
        };

        janela.ShowDialog();
    }
```

`DashboardViewModel` já tem `using ConferenciaNFs.Views;` (usa `PesquisarProdutoWindow` na linha 1336), então o novo `using` não é necessário.

### 17.3 `MainWindow.xaml` — item de menu

Existem **dois** lugares com o mesmo menu: a barra lateral fixa (linhas 61–110) e o menu flutuante (linhas ~750–805). Coloque nos dois, senão o botão desaparece em janela estreita.

**a)** Barra lateral — depois do botão “Tabelas de preço” (linha 103):

```xml
                    <Button Content="  Consulta CMED"
                            Command="{Binding ConsultaCmedCommand}"
                            Style="{StaticResource SidebarNavButtonStyle}"
                            Margin="0,0,0,4"
                            ToolTip="Preços oficiais PF/PMC/PMVG por EAN (lista CMED/ANVISA)."/>
```

**b)** Menu flutuante — depois do botão “Tabelas de preço” (linha 799), **com** o handler de fechamento:

```xml
                    <Button Content="  Consulta CMED"
                            Command="{Binding ConsultaCmedCommand}"
                            Click="FecharMenuFlutuante_Click"
                            Style="{StaticResource SidebarNavButtonStyle}"
                            Margin="0,0,0,4"
                            ToolTip="Preços oficiais PF/PMC/PMVG por EAN (lista CMED/ANVISA)."/>
```

### 17.4 `ConferenciaNFs.csproj`

Nenhuma alteração. `ClosedXML`, `Dapper` e `Npgsql` já estão referenciados. Os arquivos novos entram por glob (`**/*.cs`), padrão do SDK.

### 17.5 Ordem de implementação sugerida

1. `Models/CmedPrecos.cs`, `Models/CmedProduto.cs`, `Models/CmedConsultaResultado.cs`, `Infrastructure/CmedNumero.cs`, `Infrastructure/CmedTexto.cs` → compila sozinho.
2. `Infrastructure/CmedCatalogoImportador.cs` → teste unitário/manual com os dois XLSX, **sem banco** (imprimir contagens e valores de ouro da seção 9).
3. `Data/NotaFiscalRepository.Cmed.cs` + linha em `InicializarBanco` → o app sobe criando as tabelas vazias.
4. Importação via código (um teste de console ou um botão temporário) → conferir `SELECT COUNT(*)` e os valores de ouro consultando o banco.
5. `ConsultaCmedWindow` + comando + menu → validação visual.
6. `CmedPrecoComparador` + gancho na pré-nota → validação com uma NF real conhecida.
7. `AliquotaIcmsCmed` no `app-settings.json` da máquina → conferir que mudar a alíquota muda os três preços.

### 17.6 Como validar o XLSX sem o app

Um teste rápido em `dotnet script`/console, ou um `[Fact]` se houver projeto de teste:

```csharp
var resultado = CmedCatalogoImportador.Ler(
    @"C:\cmed\lista_pmc_20261109_111901662.xlsx",
    @"C:\cmed\lista_pmvg_20261109_111901662.xlsx",
    new Progress<string>(Console.WriteLine));

Console.WriteLine($"Produtos: {resultado.Produtos.Count}");        // 26694
Console.WriteLine($"EANs:     {resultado.TotalParesEan}");         // 27977
Console.WriteLine($"Publicacao: {resultado.Publicacao}");          // 09/11/2026
Console.WriteLine($"Aliquotas: {resultado.Aliquotas.Count}");      // 26

var orencia = resultado.Produtos.First(p => p.Ean1 == "7896016808197");
var precos = orencia.Precos;
Console.WriteLine(precos.Obter("PF", "18%"));                      // 8224,28
Console.WriteLine(precos.Obter("PMVG", "18%"));                    // 6596,70
```

Se `ORENCIA` vier sem PMVG, o parser **não** removeu o `*` — volte a `CmedNumero`.

---

## 18. Checklist de execução

### 18.1 Antes de começar

- [ ] Confirmar que o projeto compila hoje: `dotnet build ConferenciaNFs.csproj -c Debug`.
- [ ] Baixar as duas planilhas vigentes em `gov.br/anvisa > Medicamentos > CMED > Preços de medicamentos`.
- [ ] Guardar os arquivos com o nome original (`lista_pmc_AAAAMMDD_*.xlsx`), porque a data de publicação é extraída dele como fallback.
- [ ] Anotar a alíquota de ICMS da loja desta máquina (PR: 18%; conferir a da filial).
- [ ] Fazer backup do PostgreSQL (`pg_dump`) antes da primeira importação em produção.

### 18.2 Código

- [ ] Criar os 10 arquivos novos da seção 10.2 (11, contando `ConsultaCmedWindow.xaml` + `.xaml.cs`).
- [ ] `InicializarTabelaCmed(connection);` em `NotaFiscalRepository.cs` linha 181.
- [ ] `AliquotaIcmsCmed` em `AppSettings` + `app-settings.example.json`.
- [ ] `ConsultaCmedCommand` no `DashboardViewModel` (3 pontos).
- [ ] Dois botões no `MainWindow.xaml` (linha ~104 e ~800).
- [ ] `dotnet build` sem warnings novos.

### 18.3 Banco

```sql
-- depois de subir o app uma vez
SELECT COUNT(*) FROM CmedProdutos;          -- 0 (tabelas criadas, catalogo vazio)
SELECT COUNT(*) FROM CmedEans;              -- 0
```

Depois de importar:

```sql
SELECT COUNT(*) FROM CmedProdutos;          -- 26694
SELECT COUNT(*) FROM CmedEans;              -- 27977
SELECT COUNT(DISTINCT Ean) FROM CmedEans;   -- 27815

SELECT Valor FROM AppConfig WHERE Chave LIKE 'Cmed.%' ORDER BY Chave;

SELECT p.Produto, p.Apresentacao, p.PrecosJson
FROM CmedEans e
JOIN CmedProdutos p ON p.Id = e.ProdutoId
WHERE e.Ean = '7896016808197';
-- PrecosJson deve conter "PF":{"Sem Impostos":6662.98,...,"18%":8224.28}
--                        "PMVG":{...,"18%":6596.7}
```

### 18.4 Testes manuais mínimos

- [ ] Buscar `7891106000956` → BAYCUTEN N, PF 37,48 / PMC 50,28 / PMVG 30,06 em 18%.
- [ ] Trocar a alíquota para 12% → 34,92 / 46,84 / 28,01, **sem** refazer a busca.
- [ ] Buscar `742832304825` → encontra DEXAGREEN (zero à esquerda).
- [ ] Buscar `7896004771793` → encontra AGLUCOSE 50 MG (EAN 2).
- [ ] Buscar `orencia` → encontra o produto por nome.
- [ ] Abrir um produto sem PMC → mostra `—` em PMC e não quebra.
- [ ] Copiar EAN → área de transferência contém o código.
- [ ] Reimportar com o app aberto → contagens continuam corretas, sem duplicar.
- [ ] Simular XLSX errado (renomear um arquivo qualquer para `.xlsx`) → mensagem de erro, catálogo anterior intacto.

### 18.5 Critérios de aceite

| Critério | Medida |
|---|---|
| Fidelidade dos dados | 6 produtos da seção 9 batem em 4 alíquotas, tolerância 0,001 |
| Cobertura | ≥ 26.600 produtos e ≥ 27.900 pares EAN |
| Desempenho da busca | < 200 ms por EAN em máquina de caixa |
| Importação | < 90 s para os dois arquivos |
| Atomicidade | falha no meio da importação mantém o catálogo anterior |
| Não invasivo | zero `INSERT/UPDATE/DELETE` no MySQL do VSM |
| Compatibilidade | coexiste com `PrecosImportacoes`/`PrecosItens` sem alterá-las |

### 18.6 Publicação (Velopack)

- O app é distribuído por Velopack; `dist/` é gerado no build. Nada específico do CMED precisa entrar no pacote — **os XLSX não devem ser embarcados**.
- Se a versão for incrementada (hoje `1.0.39` no `ConferenciaNFs.csproj`), siga o fluxo de release já usado no projeto.
- O `app-settings.json` do usuário **não** é sobrescrito pela atualização (fica em `%AppData%`), então `AliquotaIcmsCmed` sobrevive.

---
## 19. Testes de aceitação detalhados

Os testes abaixo são executáveis manualmente, sem framework. Se houver projeto de teste, cada linha vira um `[Theory]`.

### 19.1 `CmedNumero.Converter`

```csharp
Assert.Equal(37.48m,  CmedNumero.Converter("37,48"));
Assert.Equal(1234.56m, CmedNumero.Converter("1.234,56"));
Assert.Equal(8224.28m, CmedNumero.Converter("8224,28*"));
Assert.Equal(8224.28m, CmedNumero.Converter("R$ 8224,28*"));
Assert.Equal(27.44m,  CmedNumero.Converter("27,44"));
Assert.Equal(27.44m,  CmedNumero.Converter(27.44d));
Assert.Null(CmedNumero.Converter((string?)null));
Assert.Null(CmedNumero.Converter(""));
Assert.Null(CmedNumero.Converter("—"));
Assert.Null(CmedNumero.Converter("0")); // zero e tratado como ausencia na exibicao, nao aqui
```

> Atenção: `Converter("0")` devolve `0m` (o parser é fiel). Quem trata zero como “sem preço” é a camada de exibição/comparação (`<= 0`). Não misture as duas responsabilidades.

### 19.2 `CmedTexto`

```csharp
Assert.Equal("CODIGO GGREM", CmedTexto.NormalizarCabecalho("Código GGREM"));
Assert.Equal("PF 12 % ALC", CmedTexto.NormalizarCabecalho("PF 12 %  ALC"));
Assert.Equal("12% ALC", CmedTexto.RotuloPreco("PF 12 % ALC", "PF "));
Assert.Equal("18%", CmedTexto.RotuloPreco("PF 18 %", "PF "));
Assert.Equal("Sem Impostos", CmedTexto.RotuloPreco("PF SEM IMPOSTOS", "PF "));
Assert.Equal("0742832304825", CmedTexto.NormalizarEan("0742832304825"));
Assert.Equal("7891106000956", CmedTexto.NormalizarEan("789 1106 000956"));
Assert.Null(CmedTexto.NormalizarEan("1234"));
```

### 19.3 Importador completo

| Verificação | Esperado |
|---|---|
| `resultado.Produtos.Count` | `26694` |
| `resultado.TotalParesEan` | `27977` |
| `resultado.Aliquotas.Count` | `26` |
| `resultado.Publicacao` | `09/11/2026` |
| `resultado.Avisos` | vazio |
| produtos com PMVG | 26.694 (todos) |
| produtos sem PMC | `3982` |
| produtos com `Ean2` | `1222` |
| produtos com `Ean3` | `61` |
| EANs começando com `0` | `134` |
| ORENCIA PF 18% | `8224.28` |
| ORENCIA PMVG 18% | `6596.70` |

Consulta para conferir no banco:

```sql
-- produtos sem PMC
SELECT COUNT(*) FROM CmedProdutos WHERE PrecosJson NOT LIKE '%"PMC"%';   -- 3982
-- produtos com segundo EAN
SELECT COUNT(*) FROM CmedProdutos WHERE Ean2 IS NOT NULL;               -- 1222
-- EANs com zero a esquerda
SELECT COUNT(*) FROM CmedEans WHERE Ean LIKE '0%';                      -- 134 pares
```

### 19.4 Idempotência da importação

1. Importar.
2. Anotar as contagens e `Cmed.ImportadoEm`.
3. Importar os mesmos arquivos de novo, com a janela de consulta aberta em paralelo.
4. Resultado esperado: as contagens são **as mesmas** (não dobram), `Cmed.ImportadoEm` muda, a consulta aberta continua funcionando e passa a ler os dados novos.

Isso é garantido pelo `DELETE` + `COPY` na mesma transação. Não há tabela de “importações” acumulando versões, ao contrário de `PrecosImportacoes` — a CMED é uma publicação única, não um conjunto de tabelas.

### 19.5 Falha no meio da importação

Simulação: renomear um `.xlsx` de 1 KB qualquer como `lista_pmvg_x.xlsx`.

- `CmedCatalogoImportador.Ler` lança antes de qualquer `DELETE` (a leitura acontece inteira em `Task.Run`).
- A janela mostra `MessageBox` de erro e mantém o catálogo antigo.
- Nenhuma transação fica aberta.

### 19.6 Comparação com a NF

Com uma NF real cujo item não está em nenhuma tabela importada mas está na CMED:

- [ ] linha fica com a cor do PF, não cinza;
- [ ] texto mostra `PF R$ ... (18%)`;
- [ ] item com custo acima do PF × 1,10 fica vermelho e o texto contém `ACIMA DO TETO`;
- [ ] item de loja 29 (com ST) fica cinza com `NF com ST: PF nao comparavel`;
- [ ] item fora da CMED continua `Fora da planilha`.

---

## 20. Riscos, limites e manutenção

### 20.1 Riscos técnicos

| Risco | Probabilidade | Impacto | Mitigação |
|---|---|---|---|
| ANVISA muda o layout/nomes das colunas | média (já mudou antes) | alto | mapeamento por nome + exceção explícita quando `PF` não é encontrada |
| ANVISA acrescenta/renomeia alíquota | baixa | médio | `Cmed.Aliquotas` é lido do arquivo; a UI monta o combo dinamicamente |
| Novo marcador nas células (ex.: `#`) | baixa | médio | `CmedNumero` ignora tudo que não é dígito/separador; teste de regressão com os 6 produtos |
| ClosedXML consome muita memória | média | médio | importação em máquina administrativa; console separado se necessário |
| Planilha publicada com atraso | alta | baixo | catálogo anterior continua válido; a tela mostra a data da publicação |
| Duas máquinas importam ao mesmo tempo | baixa | baixo | transação + `DELETE/COPY` serializa; a última vence |
| Alíquota errada configurada | média | alto (preço deslocado) | a tela mostra a alíquota ao lado dos três preços; documentar por loja |

### 20.2 Limites de negócio (repetidos de propósito)

1. **PF é teto, não preço praticado.** A distribuidora pode cobrar menos. O valor real está em `itens_compra`. Nunca use PF como “preço esperado” em relatório de economia.
2. **PMC é teto legal de varejo.** Vender acima é infração; vender abaixo é decisão comercial.
3. **PMVG só serve para venda ao governo.** Não use como referência de compra.
4. **Perfumaria, dermocosméticos, suplementos e correlatos não estão na CMED.** A ausência de resultado não significa erro.
5. **Medicamento hospitalar costuma não ter PMC.** `3982` apresentações. A tela precisa mostrar `—`.
6. **A CMED não identifica o fabricante como campo próprio.** `LABORATÓRIO` é o detentor do registro (na prática, o fabricante/importador). PBM não existe na CMED.

### 20.3 Manutenção mensal

| Quando | O quê |
|---|---|
| toda publicação (semanal/mensal, conforme a ANVISA) | baixar os dois XLSX e usar “Importar planilhas” em **uma** máquina (o PostgreSQL é compartilhado) |
| ao abrir uma loja em outro estado | ajustar `AliquotaIcmsCmed` no `app-settings.json` daquela máquina |
| quando a ANVISA mudar o cabeçalho | rodar o teste do importador; se `Aliquotas.Count != 26`, revisar `CamposFixos`/prefixos |
| anualmente | conferir `COMERCIALIZAÇÃO 2025` → nova coluna; não é usada pelo app, mas o mapeamento ignora por prefixo |

### 20.4 O que **não** foi validado

- O endpoint JSON oficial da ANVISA (`api.anvisa.gov.br`) exige token; a documentação é uma SPA que não renderiza sem JavaScript. O XLSX é o caminho comprovado.
- PBM e fabricante no MySQL: o usuário `compras` tem `SELECT` apenas em `myouro.compras`, `itens_compra`, `pedido`, `pedidoitens`, `sugestoes`, `sugestaoitens`. `myfront` retorna `ERROR 1142`. Sem grant, não há como confirmar os nomes das colunas de PBM em produção.
- Preço real de venda no VSM (`itens_venda`): sem grant.
- Contratos de uso de dados de terceiros. A CMED é pública e de download livre; o risco contratual existe em APIs de parceiros (Farmácias APP e similares), não na CMED.

---
## 21. Apêndice A — colunas da planilha (74)

Publicação de 09/11/2026. Índice 0-based; no ClosedXML/`openpyxl` a coluna é índice + 1. Nomes já normalizados (sem acento, maiúsculas).

| # | Cabeçalho normalizado | Uso no app |
|---:|---|---|
| 0 | `SUBSTANCIA` | busca por texto, detalhe |
| 1 | `CNPJ` | detalhe |
| 2 | `LABORATORIO` | busca por texto, detalhe |
| 3 | `CODIGO GGREM` | detalhe, chave de unificação |
| 4 | `REGISTRO` | busca por texto, chave de unificação |
| 5 | `EAN 1` | índice EAN, chave de unificação |
| 6 | `EAN 2` | índice EAN |
| 7 | `EAN 3` | índice EAN |
| 8 | `PRODUTO` | nome exibido, busca, chave |
| 9 | `APRESENTACAO` | exibição, chave |
| 10 | `CLASSE TERAPEUTICA` | detalhe |
| 11 | `TIPO DE PRODUTO (STATUS DO PRODUTO)` | detalhe |
| 12 | `REGIME DE PRECO` | detalhe |
| 13 | `PF SEM IMPOSTOS` | preço |
| 14 | `PF 0 %` | preço |
| 15 | `PF 12 %` | preço |
| 16 | `PF 12 % ALC` | preço |
| 17 | `PF 17 %` | preço |
| 18 | `PF 17 % ALC` | preço |
| 19 | `PF 17,5 %` | preço |
| 20 | `PF 17,5 % ALC` | preço |
| 21 | `PF 18 %` | preço |
| 22 | `PF 18 % ALC` | preço |
| 23 | `PF 19 %` | preço |
| 24 | `PF 19 % ALC` | preço |
| 25 | `PF 19,5 %` | preço |
| 26 | `PF 19,5 % ALC` | preço |
| 27 | `PF 20 %` | preço |
| 28 | `PF 20 % ALC` | preço |
| 29 | `PF 20,5 %` | preço |
| 30 | `PF 20,5 % ALC` | preço |
| 31 | `PF 21 %` | preço |
| 32 | `PF 21 % ALC` | preço |
| 33 | `PF 22 %` | preço |
| 34 | `PF 22 % ALC` | preço |
| 35 | `PF 22,5 %` | preço |
| 36 | `PF 22,5 % ALC` | preço |
| 37 | `PF 23 %` | preço |
| 38 | `PF 23 % ALC` | preço |
| 39 | `PMC SEM IMPOSTOS` / `PMVG SEM IMPOSTOS` | preço |
| 40 | `PMC 0 %` / `PMVG 0 %` | preço |
| 41 | `PMC 12 %` / `PMVG 12 %` | preço |
| 42 | `PMC 12 % ALC` / `PMVG 12 % ALC` | preço |
| 43 | `PMC 17 %` / `PMVG 17 %` | preço |
| 44 | `PMC 17 % ALC` / `PMVG 17 % ALC` | preço |
| 45 | `PMC 17,5 %` / `PMVG 17,5 %` | preço |
| 46 | `PMC 17,5 % ALC` / `PMVG 17,5 % ALC` | preço |
| 47 | `PMC 18 %` / `PMVG 18 %` | preço |
| 48 | `PMC 18 % ALC` / `PMVG 18 % ALC` | preço |
| 49 | `PMC 19 %` / `PMVG 19 %` | preço |
| 50 | `PMC 19 % ALC` / `PMVG 19 % ALC` | preço |
| 51 | `PMC 19,5 %` / `PMVG 19,5 %` | preço |
| 52 | `PMC 19,5 % ALC` / `PMVG 19,5 % ALC` | preço |
| 53 | `PMC 20 %` / `PMVG 20 %` | preço |
| 54 | `PMC 20 % ALC` / `PMVG 20 % ALC` | preço |
| 55 | `PMC 20,5 %` / `PMVG 20,5 %` | preço |
| 56 | `PMC 20,5 % ALC` / `PMVG 20,5 % ALC` | preço |
| 57 | `PMC 21 %` / `PMVG 21 %` | preço |
| 58 | `PMC 21 % ALC` / `PMVG 21 % ALC` | preço |
| 59 | `PMC 22 %` / `PMVG 22 %` | preço |
| 60 | `PMC 22 % ALC` / `PMVG 22 % ALC` | preço |
| 61 | `PMC 22,5 %` / `PMVG 22,5 %` | preço |
| 62 | `PMC 22,5 % ALC` / `PMVG 22,5 % ALC` | preço |
| 63 | `PMC 23 %` / `PMVG 23 %` | preço |
| 64 | `PMC 23 % ALC` / `PMVG 23 % ALC` | preço |
| 65 | `RESTRICAO HOSPITALAR` | detalhe |
| 66 | `CAP` | detalhe |
| 67 | `CONFAZ 87` | detalhe |
| 68 | `ICMS 0%` | **não importado** |
| 69 | `ANALISE RECURSAL` | **não importado** |
| 70 | `LISTA DE CONCESSAO DE CREDITO TRIBUTARIO (PIS/COFINS)` | **não importado** |
| 71 | `COMERCIALIZACAO 2025` | **não importado** |
| 72 | `TARJA` | detalhe |
| 73 | `DESTINACAO COMERCIAL` | detalhe (note o espaço à direita no original) |

Confirmação de que a ordem é estável: as colunas de preço são `PF` 13–38, `PMC`/`PMVG` 39–64, sempre na mesma ordem de alíquotas. Mesmo assim, **leia por nome**: o custo é desprezível e o risco de posição é alto.

---

## 22. Apêndice B — PBM e fabricante (fora do escopo CMED)

### 22.1 Por que não está pronto

A CMED não traz PBM nem separa fabricante de detentor do registro. Esses dados existem no VSM:

```
PRODUTOS.CODPROD → PRODUTOSPBM.CODPROD
PRODUTOSPBM.IDPBM → PBMS.IDPBM (NOMEPBM, ATIVO = 'S')
PRODUTOS.CODLABOR → LABORATORIOS.CODLAB → NOMELAB
```

Relação **N:N**: um produto pode ter mais de um PBM (`PRODUTOSPBM` não tem PK em `CODPROD`). `PERMITE_VENDER` e `DESCONTO` ficam por vínculo.

O bloqueio atual:

| Servidor/base | Usuário | Situação |
|---|---|---|
| `myouro` (192.168.21.2:33021) | `compras` | `SELECT` só em `compras`, `itens_compra`, `pedido`, `pedidoitens`, `sugestoes`, `sugestaoitens` |
| `myfront` | `compras` | `ERROR 1142 (42000): SELECT command denied` |
| `myouro` (tabelas de produto) | `compras` | sem grant |

### 22.2 Caminho recomendado: uma view somente leitura

Em vez de liberar tabelas inteiras, criar no MySQL uma única view com exatamente o que o `ConferenciaNFs` precisa, e conceder `SELECT` nela:

```sql
CREATE OR REPLACE SQL SECURITY DEFINER VIEW myouro.vw_conferencia_produto AS
SELECT
    p.CODPROD                 AS CodProd,
    p.BARRAS_EAN              AS Ean,
    p.BARRAS_EANTRIB          AS EanTrib,
    p.DESCRICAO               AS NomeProd,
    p.CODLABOR                AS CodLabor,
    l.NOMELAB                 AS Fabricante,
    GROUP_CONCAT(DISTINCT b.NOMEPBM ORDER BY b.NOMEPBM SEPARATOR ' | ') AS Pbms,
    GROUP_CONCAT(DISTINCT pb.DESCONTO  ORDER BY pb.DESCONTO  SEPARATOR ' | ') AS PbmDescontos,
    MAX(CASE WHEN pb.PERMITE_VENDER = 'S' THEN 1 ELSE 0 END) AS PbmPermiteVender
FROM PRODUTOS p
LEFT JOIN LABORATORIOS l ON l.CODLAB = p.CODLABOR
LEFT JOIN PRODUTOSPBM pb ON pb.CODPROD = p.CODPROD
LEFT JOIN PBMS b         ON b.IDPBM = pb.IDPBM AND b.ATIVO = 'S'
GROUP BY p.CODPROD, p.BARRAS_EAN, p.BARRAS_EANTRIB, p.DESCRICAO, p.CODLABOR, l.NOMELAB;

GRANT SELECT ON myouro.vw_conferencia_produto TO 'conferencia_ro'@'%';
```

> Os nomes de coluna acima vieram da leitura de `itens_compra` (`BARRAS_EAN`, `BARRAS_EANTRIB`) e do mapeamento de PBM documentado nesta sessão. **Antes de executar**, rode `SHOW COLUMNS FROM PRODUTOS; SHOW COLUMNS FROM PRODUTOSPBM; SHOW COLUMNS FROM PBMS; SHOW COLUMNS FROM LABORATORIOS;` como administrador e ajuste `DESCRICAO`/`NOMEPROD` conforme o real. A view precisa ser criada por quem tem `SELECT` nas tabelas de origem; o `SQL SECURITY DEFINER` faz o consumidor ler com os privilégios do criador.

### 22.3 Consumo no `ConferenciaNFs`

Com a view, o caminho é o mesmo de `VsmComprasReader`:

```csharp
public async Task<IReadOnlyList<ProdutoVsm>> BuscarProdutoPorEanAsync(
    string ean,
    CancellationToken cancellationToken = default)
{
    var normalizado = NormalizarEan(ean);
    if (normalizado.Length < 8)
        return Array.Empty<ProdutoVsm>();

    await using var connection = new MySqlConnection(_connectionString);
    await connection.OpenAsync(cancellationToken);

    var linhas = await connection.QueryAsync<ProdutoVsm>(new CommandDefinition(
        """
        SELECT CodProd, Ean, EanTrib, NomeProd, CodLabor, Fabricante,
               Pbms, PbmDescontos, PbmPermiteVender
        FROM vw_conferencia_produto
        WHERE BARRAS_EAN = @Ean OR BARRAS_EANTRIB = @Ean
        LIMIT 50
        """,
        new { Ean = normalizado },
        cancellationToken: cancellationToken));

    return linhas.ToList();
}
```

Só implemente **depois** de a view existir e de `SELECT 1 FROM vw_conferencia_produto LIMIT 1` funcionar com o usuário de produção. Caso contrário, a tela de pesquisa de produto passa a mostrar erro em vez de resultado.

### 22.4 O que a CMED já resolve sem o VSM

| Pergunta | CMED resolve? | VSM resolve? |
|---|---|---|
| Qual o teto de compra deste EAN? | sim (PF) | não |
| Qual o teto de venda ao consumidor? | sim (PMC) | não |
| Qual o fabricante/detentor? | parcial (`LABORATORIO`) | sim (`LABORATORIOS`) |
| Este produto tem PBM? Qual desconto? | não | sim (bloqueado) |
| Quanto esta distribuidora cobrou? | não | sim (`itens_compra`) |
| Por quanto a farmácia vendeu? | não | sim (`itens_venda`, bloqueado) |

---

## Fechamento

### Estado entregue nesta sessão

- `consulta-cmed` funcional: GUI, CLI, importador, base SQLite de **26.694 produtos / 27.977 pares EAN / 27.815 EANs distintos**, 26 alíquotas, publicação 09/11/2026.
- **Bug do asterisco corrigido**: `numero()` remove `R$` e `*`; a base foi reconstruída em cima da que estava aberta (`ATTACH`/`DELETE`/`INSERT`), portanto a janela do usuário já lê os dados corrigidos, sem reiniciar. Ganho: +3.727 produtos com PMVG, +1.181 com PF, +446 com PMC.
- Este relatório, com todos os arquivos C#, DDL, pontos de enganche por linha e valores de ouro.
- Nenhuma escrita no ERP em nenhum momento.

### Arquivos do aplicativo de teste (para referência do Cursor)

```
C:\Users\User\Documents\Projeto Padrão\consulta-cmed\
  cmed_db.py         download, parser por cabeçalho, SQLite, consultas
  app.py             Tkinter + CLI
  importar.py        monta/atualiza cmed.db
  testar_api_anvisa.py  teste opcional do endpoint JSON
  README.md          uso, semântica de PF/PMC/PMVG e limitações
  cmed.db            base gerada (55 MB)
  cache\             XLSX baixados
  executar.bat / atualizar-base.bat
```

O port em C# **não precisa** desses arquivos em produção. Eles servem como oráculo: em qualquer dúvida de valor, `python app.py --ean <EAN> --aliquota 18%` mostra o que o C# deveria mostrar.

### Próximos passos fora deste relatório

1. Implementar o port no Cursor seguindo a ordem da seção 17.5.
2. Rodar a bateria da seção 19 na publicação vigente; se a ANVISA já publicou uma lista mais nova, os valores de ouro mudam — valide primeiro com a lista de 09/11/2026 e só depois atualize.
3. Pedir ao responsável pelo VSM a view `vw_conferencia_produto` (seção 22.2) para PBM/fabricante.
4. Só então avaliar o alerta de venda acima do PMC, que exige `itens_venda`.
